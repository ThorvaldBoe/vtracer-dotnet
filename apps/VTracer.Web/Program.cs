using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Caching.Memory;
using VTracer;
using VisionCortex;
using Microsoft.AspNetCore.Http.Features;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 70_000_000);
builder.Services.Configure<FormOptions>(options => options.MultipartBodyLengthLimit = 70_000_000);
builder.Services.AddMemoryCache();
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

var app = builder.Build();
var conversionGate = new SemaphoreSlim(1, 1);
app.UseDefaultFiles();
app.UseStaticFiles();

app.MapGet("/api/health", () => Results.Ok(new { status = "ready" }));
app.MapGet("/api/trace/{id:guid}/progress", (Guid id, IMemoryCache cache) =>
    cache.TryGetValue<TraceProgress>(id.ToString("N"), out var progress)
        ? Results.Ok(progress)
        : Results.NotFound());
app.MapPost("/api/trace", async (HttpRequest httpRequest, IMemoryCache cache) =>
{
    const int maxPixels = 16_000_000;
    if (!httpRequest.HasFormContentType)
        return Results.BadRequest(new { error = "Send the image as RGBA pixels in a multipart form." });
    var form = await httpRequest.ReadFormAsync();
    if (!int.TryParse(form["width"], out var width) || !int.TryParse(form["height"], out var height)
        || width < 1 || height < 1 || (long)width * height > maxPixels
        || !int.TryParse(form["originalWidth"], out var originalWidth)
        || !int.TryParse(form["originalHeight"], out var originalHeight)
        || originalWidth < 1 || originalHeight < 1 || (long)originalWidth * originalHeight > maxPixels)
        return Results.BadRequest(new { error = "Image dimensions must be positive and no larger than 16 megapixels." });
    if (!Guid.TryParse(form["requestId"], out var requestId))
        return Results.BadRequest(new { error = "A conversion request ID is required." });
    var rgbaFile = form.Files.GetFile("rgba");
    if (rgbaFile is null || rgbaFile.Length != (long)width * height * 4)
        return Results.BadRequest(new { error = "The RGBA pixel data does not match the image dimensions." });

    var cacheKey = requestId.ToString("N");
    void Report(TraceProgress progress) => cache.Set(cacheKey, progress,
        new MemoryCacheEntryOptions { SlidingExpiration = TimeSpan.FromHours(1), AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(8) });
    var jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);
    jsonOptions.Converters.Add(new JsonStringEnumConverter());

    try
    {
        var optionsJson = form["options"].ToString();
        var options = JsonSerializer.Deserialize<TraceOptions>(optionsJson, jsonOptions)
            ?? throw new ArgumentException("Conversion options are missing.");
        var config = options.ToConfig();
        Report(new TraceProgress("queued", "Waiting for the converter", 0));
        await conversionGate.WaitAsync(httpRequest.HttpContext.RequestAborted);
        try
        {
            var cancel = new CancelToken();
            using var cancellationRegistration = httpRequest.HttpContext.RequestAborted.Register(cancel.Cancel);
            Report(new TraceProgress("running", "Preparing pixels", 0));
            var rgba = new byte[checked(width * height * 4)];
            await using (var stream = rgbaFile.OpenReadStream())
                await stream.ReadExactlyAsync(rgba, httpRequest.HttpContext.RequestAborted);
            var image = ColorImage.FromRgbaBytes(width, height, rgba);
            var pipeline = config.Build();
            var lastReportedPhase = "";
            var lastReportedPercent = -1;
            var doc = pipeline.RunWithProgress(image, cancel, progress =>
            {
                var (phase, percent) = progress.Phase switch
                {
                    Phase.Segment => ("Segmenting color regions", (int)(progress.Fraction * 75)),
                    Phase.Compose => ("Fitting paths", 75 + (int)(progress.Fraction * 12)),
                    Phase.Optimize => ("Optimizing SVG", 87 + (int)(progress.Fraction * 12)),
                    _ => ("Tracing image", 0),
                };
                percent = Math.Clamp(percent, 0, 99);
                if (phase == lastReportedPhase && percent == lastReportedPercent) return;
                lastReportedPhase = phase;
                lastReportedPercent = percent;
                Report(new TraceProgress("running", phase, percent));
            });
            Report(new TraceProgress("running", "Writing SVG", 99));
            var svg = pipeline.Writer.Write(doc);
            svg = PreserveOriginalViewport(svg, width, height, originalWidth, originalHeight);
            Report(new TraceProgress("complete", "Conversion complete", 100));
            return Results.Ok(new TraceResponse(svg, width, height, originalWidth, originalHeight, svg.Length));
        }
        finally
        {
            conversionGate.Release();
        }
    }
    catch (OperationCanceledException)
    {
        Report(new TraceProgress("cancelled", "Conversion cancelled", 0));
        return Results.StatusCode(499);
    }
    catch (ArgumentException exception)
    {
        return Results.BadRequest(new { error = exception.Message });
    }
    catch (JsonException)
    {
        return Results.BadRequest(new { error = "Conversion options could not be read." });
    }
    catch (VTracerException exception)
    {
        if (exception.Kind == ErrorKind.Cancelled)
        {
            Report(new TraceProgress("cancelled", "Conversion cancelled", 0));
            return Results.StatusCode(499);
        }
        return Results.BadRequest(new { error = exception.Message });
    }
    catch (OverflowException exception)
    {
        return Results.BadRequest(new { error = $"One of the selected options is out of range: {exception.Message}" });
    }
}
);

static string PreserveOriginalViewport(string svg, int traceWidth, int traceHeight, int outputWidth, int outputHeight)
{
    if (traceWidth == outputWidth && traceHeight == outputHeight) return svg;
    var tracedSize = $"width=\"{traceWidth}\" height=\"{traceHeight}\"";
    var outputSize = $"width=\"{outputWidth}\" height=\"{outputHeight}\" viewBox=\"0 0 {traceWidth} {traceHeight}\"";
    return svg.Replace(tracedSize, outputSize, StringComparison.Ordinal);
}

app.Run();

sealed record TraceProgress(string Status, string Phase, int Percent);
sealed record TraceResponse(string Svg, int Width, int Height, int OriginalWidth, int OriginalHeight, int SvgCharacters);

sealed class TraceOptions
{
    public Clustering Clustering { get; init; } = Clustering.ColorCluster;
    public Hierarchical Hierarchical { get; init; } = Hierarchical.Stacked;
    public FitMode Mode { get; init; } = FitMode.Spline;
    public ulong FilterSpeckle { get; init; } = 4;
    public int ColorPrecision { get; init; } = 6;
    public int LayerDifference { get; init; } = 16;
    public int CornerThreshold { get; init; } = 60;
    public double LengthThreshold { get; init; } = 4;
    public ulong MaxIterations { get; init; } = 10;
    public int SpliceThreshold { get; init; } = 45;
    public double? Simplify { get; init; }
    public uint? PathPrecision { get; init; } = 2;
    public ulong? MaxColors { get; init; }
    public byte Optimize { get; init; } = 1;
    public byte BinaryThreshold { get; init; } = 128;
    public bool BinaryAdaptive { get; init; }
    public uint BinaryAdaptiveWindow { get; init; } = 15;
    public double BinaryAdaptiveT { get; init; } = 15;
    public uint WatershedDetail { get; init; } = 128;
    public string[] Palette { get; init; } = [];

    public Config ToConfig()
    {
        if (!Enum.IsDefined(Clustering) || !Enum.IsDefined(Hierarchical) || !Enum.IsDefined(Mode))
            throw new ArgumentException("Choose a supported segmentation, layer, and curve mode.");
        if (ColorPrecision is < 1 or > 8 || LayerDifference is < 0 or > 255 || CornerThreshold is < 0 or > 180
            || SpliceThreshold is < 0 or > 180 || LengthThreshold < 0 || !double.IsFinite(LengthThreshold)
            || MaxIterations > int.MaxValue || Optimize > 2 || PathPrecision is > 12
            || Simplify is < 0 || Simplify is { } simplify && !double.IsFinite(simplify)
            || BinaryAdaptiveT < 0 || !double.IsFinite(BinaryAdaptiveT) || WatershedDetail > 255
            || MaxColors is 0 || Palette.Length > 256)
            throw new ArgumentException("One or more option values are outside the supported range.");
        if (BinaryAdaptive && (BinaryAdaptiveWindow < 3 || BinaryAdaptiveWindow % 2 == 0))
            throw new ArgumentException("Adaptive threshold window must be an odd number of at least 3.");

        var palette = new List<Color>(Palette.Length);
        foreach (var color in Palette)
        {
            var value = color.StartsWith('#') ? color[1..] : color;
            if (value.Length != 6 || !byte.TryParse(value[..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var r)
                || !byte.TryParse(value.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var g)
                || !byte.TryParse(value.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var b))
                throw new ArgumentException($"'{color}' is not a valid six-digit hex palette color.");
            palette.Add(new Color(r, g, b));
        }

        return new Config
        {
            Clustering = Clustering, Hierarchical = Hierarchical, Mode = Mode,
            FilterSpeckle = FilterSpeckle, ColorPrecision = ColorPrecision, LayerDifference = LayerDifference,
            CornerThreshold = CornerThreshold, LengthThreshold = LengthThreshold, MaxIterations = MaxIterations,
            SpliceThreshold = SpliceThreshold, Simplify = Simplify, PathPrecision = PathPrecision,
            MaxColors = MaxColors, Optimize = Optimize, BinaryThreshold = BinaryThreshold,
            BinaryAdaptive = BinaryAdaptive, BinaryAdaptiveWindow = BinaryAdaptiveWindow,
            BinaryAdaptiveT = BinaryAdaptiveT, WatershedDetail = WatershedDetail, Palette = palette,
        };
    }
}
