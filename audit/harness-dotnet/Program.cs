using System.Diagnostics;
using System.Globalization;
using System.Text;
using SkiaSharp;
using Svg.Skia;
using VisionCortex;
using VTracer;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
if (args[0] == "startup") return;
string root = Path.GetFullPath(args[1]);
string build = Path.Combine(root, ".build");
string inputs = Path.Combine(build, "inputs");
Directory.CreateDirectory(inputs);

if (args[0] == "water-spline-breakdown")
{
    foreach (var f in File.ReadLines(Path.Combine(build, "jobs.tsv")).Skip(1)
        .Select(l => l.Split('\t')).Where(f => f[4] == "water"))
    {
        var image = ColorImage.FromRgbaBytes(int.Parse(f[2]), int.Parse(f[3]),
            File.ReadAllBytes(Path.Combine(inputs, f[1] + ".rgba")));
        var layers = new WatershedFrontend().Segment(image).Layers;
        for (int repetition = 0; repetition < 3; repetition++)
        {
            double holes = 0, boundary = 0, smooth = 0, fit = 0;
            foreach (var layer in layers) foreach (var component in layer.Mask.Image.ToClusters(false).Items)
            {
                var mask = component.ToBinaryImage();
                var watch = Stopwatch.StartNew();
                var outer = mask.Clone();
                var boundaries = new List<(BinaryImage Mask, bool Clockwise)> { (outer, true) };
                foreach (var hole in mask.Negative().ToClusters(false).Items)
                {
                    if (hole.Rect.Left == 0 || hole.Rect.Top == 0 || hole.Rect.Right == mask.Width || hole.Rect.Bottom == mask.Height) continue;
                    foreach (var point in hole.Points) outer.SetPixel(point.X, point.Y, true);
                    boundaries.Add((hole.ToBinaryImage(), false));
                }
                holes += watch.Elapsed.TotalMilliseconds;
                foreach (var (boundaryMask, clockwise) in boundaries)
                {
                    watch.Restart();
                    var path = PathI32.ImageToPath(boundaryMask, clockwise, PathSimplifyMode.Polygon);
                    boundary += watch.Elapsed.TotalMilliseconds;
                    watch.Restart();
                    var smoothed = path.Smooth(Math.PI / 3, 8.0, 4.0, 10);
                    smooth += watch.Elapsed.TotalMilliseconds;
                    watch.Restart();
                    _ = Spline.FromPathF64(smoothed, Math.PI / 4);
                    fit += watch.Elapsed.TotalMilliseconds;
                }
            }
            if (repetition > 0)
                Console.WriteLine($"{f[0]} rep={repetition} holes={holes:F2}ms boundary={boundary:F2}ms smooth={smooth:F2}ms fit={fit:F2}ms");
        }
    }
    return;
}

if (args[0] == "water-contour-stats")
{
    foreach (var f in File.ReadLines(Path.Combine(build, "jobs.tsv")).Skip(1)
        .Select(l => l.Split('\t')).Where(f => f[4] == "water"))
    {
        var image = ColorImage.FromRgbaBytes(int.Parse(f[2]), int.Parse(f[3]),
            File.ReadAllBytes(Path.Combine(inputs, f[1] + ".rgba")));
        var layers = new WatershedFrontend().Segment(image).Layers;
        var seen = new HashSet<(int W, int H, bool Clockwise, ulong Hash)>();
        int total = 0, repeated = 0; long pixels = 0, repeatedPixels = 0;
        void Record(BinaryImage mask, bool clockwise)
        {
            ulong hash = 14695981039346656037UL;
            for (int y = 0; y < mask.Height; y++) for (int x = 0; x < mask.Width; x++)
                hash = unchecked((hash ^ (mask.GetPixel(x, y) ? 1UL : 0UL)) * 1099511628211UL);
            int size = mask.Width * mask.Height;
            total++; pixels += size;
            if (!seen.Add((mask.Width, mask.Height, clockwise, hash))) { repeated++; repeatedPixels += size; }
        }
        foreach (var layer in layers) foreach (var component in layer.Mask.Image.ToClusters(false).Items)
        {
            var mask = component.ToBinaryImage();
            var outer = mask.Clone();
            foreach (var hole in mask.Negative().ToClusters(false).Items)
            {
                if (hole.Rect.Left == 0 || hole.Rect.Top == 0 || hole.Rect.Right == mask.Width || hole.Rect.Bottom == mask.Height) continue;
                foreach (var point in hole.Points) outer.SetPixel(point.X, point.Y, true);
                Record(hole.ToBinaryImage(), false);
            }
            Record(outer, true);
        }
        Console.WriteLine($"{f[0]} contours={total} repeated={repeated} pixels={pixels} repeatedPixels={repeatedPixels}");
    }
    return;
}

if (args[0] == "water-breakdown")
{
    foreach (var f in File.ReadLines(Path.Combine(build, "jobs.tsv")).Skip(1)
        .Select(l => l.Split('\t')).Where(f => f[4] == "water"))
    {
        var image = ColorImage.FromRgbaBytes(int.Parse(f[2]), int.Parse(f[3]),
            File.ReadAllBytes(Path.Combine(inputs, f[1] + ".rgba")));
        var layers = new WatershedFrontend().Segment(image).Layers;
        double clusters = 0, copies = 0, splines = 0;
        foreach (var layer in layers)
        {
            var watch = Stopwatch.StartNew();
            var components = layer.Mask.Image.ToClusters(false).Items;
            clusters += watch.Elapsed.TotalMilliseconds;
            foreach (var component in components)
            {
                watch.Restart();
                var mask = component.ToBinaryImage();
                copies += watch.Elapsed.TotalMilliseconds;
                watch.Restart();
                _ = Cluster.ImageToCompoundPath(new PointI32(component.Rect.Left, component.Rect.Top), mask,
                    PathSimplifyMode.Spline, Math.PI / 3, 4, 10, Math.PI / 4);
                splines += watch.Elapsed.TotalMilliseconds;
            }
        }
        Console.WriteLine($"{f[0]} clusters={clusters:F2}ms copies={copies:F2}ms splines={splines:F2}ms");
    }
    return;
}

if (args[0] == "water-profile")
{
    foreach (var f in File.ReadLines(Path.Combine(build, "jobs.tsv")).Skip(1)
        .Select(l => l.Split('\t')).Where(f => f[4] == "water"))
    {
        var image = ColorImage.FromRgbaBytes(int.Parse(f[2]), int.Parse(f[3]),
            File.ReadAllBytes(Path.Combine(inputs, f[1] + ".rgba")));
        var layers = new WatershedFrontend().Segment(image).Layers;
        var fitter = new VisionCortexCurveFitter(FitMode.Spline, FitParams.FromDegrees(60, 4, 10, 45));
        foreach (var layer in layers) _ = fitter.FitRegion(layer.Mask);
        var timings = new List<(int Index, int W, int H, double Ms, long Bytes)>();
        for (int i = 0; i < layers.Count; i++)
        {
            var mask = layers[i].Mask;
            long before = GC.GetAllocatedBytesForCurrentThread();
            var watch = Stopwatch.StartNew();
            _ = fitter.FitRegion(mask);
            timings.Add((i, mask.Image.Width, mask.Image.Height, watch.Elapsed.TotalMilliseconds,
                GC.GetAllocatedBytesForCurrentThread() - before));
        }
        Console.WriteLine($"{f[0]} total={timings.Sum(t => t.Ms):F2}ms");
        foreach (var t in timings.OrderByDescending(t => t.Ms).Take(5))
            Console.WriteLine($"  layer={t.Index} {t.W}x{t.H} {t.Ms:F2}ms {t.Bytes / 1024}KiB");
    }
    return;
}

if (args[0] == "gradient-bench")
{
    string output = Path.Combine(root, "results", "gradient-bench");
    Directory.CreateDirectory(output);
    using var table = new StreamWriter(Path.Combine(output, "metrics.tsv"));
    table.WriteLine("fixture\timplementation\tshapes\tmae\talpha_mae\tbytes");
    foreach (string name in new[] { "gradient", "radial" })
    {
        const int width = 160, height = 120;
        var image = ColorImage.FromRgbaBytes(width, height, File.ReadAllBytes(Path.Combine(inputs, name + ".rgba")));
        foreach (bool enabled in new[] { false, true })
        {
            var pipeline = new Config { FitGradients = enabled }.Build();
            var doc = pipeline.Run(image);
            string svg = pipeline.Writer.Write(doc), label = enabled ? "gradient-fit" : "default";
            File.WriteAllText(Path.Combine(output, name + "-" + label + ".svg"), svg);
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(svg));
            using var renderer = new SKSvg();
            using var bitmap = new SKBitmap(width, height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
            using var canvas = new SKCanvas(bitmap);
            canvas.Clear(SKColors.Transparent); canvas.DrawPicture(renderer.Load(stream)!); canvas.Flush();
            double error = 0, alpha = 0;
            for (int y = 0; y < height; y++) for (int x = 0; x < width; x++)
            {
                var a = image.GetPixel(x, y); var b = bitmap.GetPixel(x, y);
                error += (Math.Abs(a.R - b.Red) + Math.Abs(a.G - b.Green) + Math.Abs(a.B - b.Blue)) / 3.0;
                alpha += Math.Abs(a.A - b.Alpha);
            }
            table.WriteLine($"{name}\t{label}\t{doc.Shapes.Count}\t{error / (width * height):F4}\t{alpha / (width * height):F4}\t{Encoding.UTF8.GetByteCount(svg)}");
            using var png = bitmap.Encode(SKEncodedImageFormat.Png, 100);
            using var dest = File.Create(Path.Combine(output, name + "-" + label + ".png")); png.SaveTo(dest);
        }
    }
    return;
}

if (args[0] == "thin-bench")
{
    string output = Path.Combine(root, "results", "thin-bench");
    Directory.CreateDirectory(output);
    using var table = new StreamWriter(Path.Combine(output, "metrics.tsv"));
    table.WriteLine("fixture\timplementation\ttrue_positive\tfalse_negative\tfalse_positive\ttrue_negative\trecall\tfalse_positive_rate");
    const int size = 64;
    foreach (string fixture in new[] { "diagonal", "crossing", "ring" })
    {
        bool Foreground(int x, int y) => fixture switch
        {
            "diagonal" => x == y,
            "crossing" => x == y || x == size - 1 - y || x == size / 2 || y == size / 2,
            _ => x >= 12 && x <= 51 && y >= 12 && y <= 51 && (x == 12 || x == 51 || y == 12 || y == 51)
        };
        var image = new ColorImage(size, size);
        var bits = new byte[size * size / 8];
        for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
        {
            bool fg = Foreground(x, y);
            image.SetPixel(x, y, fg ? Color.Black : Color.White);
            if (fg) bits[y * size / 8 + x / 8] |= (byte)(128 >> (x % 8));
        }
        var svgs = new Dictionary<string, string>
        {
            ["dotnet-default"] = new Config { Clustering = Clustering.Binary }.Build().ToSvg(image),
            ["dotnet-preserve"] = new Config { Clustering = Clustering.Binary, PreserveThinLines = true }.Build().ToSvg(image)
        };
        if (args.Length > 2)
        {
            string pbm = Path.Combine(output, fixture + ".pbm"), svgPath = Path.Combine(output, fixture + "-potrace.svg");
            File.WriteAllBytes(pbm, [.. Encoding.ASCII.GetBytes($"P4\n{size} {size}\n"), .. bits]);
            var start = new ProcessStartInfo(Path.GetFullPath(args[2])) { UseShellExecute = false };
            foreach (string arg in new[] { "-s", "-t", "0", "--flat", "--resolution", "72", "-o", svgPath, pbm })
                start.ArgumentList.Add(arg);
            using var process = Process.Start(start)!; process.WaitForExit();
            if (process.ExitCode != 0) throw new InvalidOperationException("Potrace failed");
            string svg = File.ReadAllText(svgPath).Replace("64.000000pt", "64");
            svg = System.Text.RegularExpressions.Regex.Replace(svg, @"<!DOCTYPE[^>]*>", "", System.Text.RegularExpressions.RegexOptions.Singleline);
            svgs["potrace"] = svg;
        }
        foreach (var (implementation, svg) in svgs)
        {
            File.WriteAllText(Path.Combine(output, fixture + "-" + implementation + ".svg"), svg);
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(svg));
            using var renderer = new SKSvg();
            using var bitmap = new SKBitmap(size, size, SKColorType.Rgba8888, SKAlphaType.Unpremul);
            using var canvas = new SKCanvas(bitmap);
            canvas.Clear(SKColors.Transparent); canvas.DrawPicture(renderer.Load(stream)!); canvas.Flush();
            int tp = 0, fn = 0, fp = 0, tn = 0;
            for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
            {
                bool actual = bitmap.GetPixel(x, y).Alpha >= 128;
                if (Foreground(x, y)) { if (actual) tp++; else fn++; }
                else { if (actual) fp++; else tn++; }
            }
            table.WriteLine($"{fixture}\t{implementation}\t{tp}\t{fn}\t{fp}\t{tn}\t{(double)tp / (tp + fn):F6}\t{(double)fp / (fp + tn):F6}");
            using var png = bitmap.Encode(SKEncodedImageFormat.Png, 100);
            using var dest = File.Create(Path.Combine(output, fixture + "-" + implementation + ".png"));
            png.SaveTo(dest);
        }
    }
    return;
}

if (args[0] == "water-stats")
{
    foreach (var f in File.ReadLines(Path.Combine(build, "jobs.tsv")).Skip(1)
        .Select(l => l.Split('\t')).Where(f => f[4] == "water"))
    {
        var image = ColorImage.FromRgbaBytes(int.Parse(f[2]), int.Parse(f[3]),
            File.ReadAllBytes(Path.Combine(inputs, f[1] + ".rgba")));
        var layers = new WatershedFrontend().Segment(image).Layers;
        var keys = new HashSet<(int Width, int Height, ulong Bits)>();
        int small = 0;
        foreach (var layer in layers)
        {
            var mask = layer.Mask.Image;
            if ((long)mask.Width * mask.Height > 64) continue;
            ulong bits = 0;
            for (int y = 0; y < mask.Height; y++) for (int x = 0; x < mask.Width; x++)
                if (mask.GetPixel(x, y)) bits |= 1UL << (y * mask.Width + x);
            keys.Add((mask.Width, mask.Height, bits)); small++;
        }
        Console.WriteLine($"{f[0]} layers={layers.Count} small={small} unique-small={keys.Count}");
    }
    return;
}

if (args[0] == "prepare-extended")
{
    string fixtures = Path.GetFullPath(args[2]);
    Directory.CreateDirectory(inputs);
    string resultDir = Path.Combine(root, "results");
    Directory.CreateDirectory(resultDir);
    using var jobs = new StreamWriter(Path.Combine(build, "jobs.tsv"));
    using var timings = new StreamWriter(Path.Combine(resultDir, "decode-images.tsv"));
    jobs.WriteLine("id\tname\twidth\theight\tcluster\thierarchy\tmode\tprofile");
    timings.WriteLine("image\trep\tdecode_ms\twidth\theight");
    foreach (var (name, file) in new[] {
        ("manuscript", "cc0-manuscript.jpg"), ("earth", "blue-marble.jpg"),
        ("voynich", "voynich-page.jpg"), ("luciano-full", "unsplash-luciano-full.jpg") })
    {
        string source = Path.Combine(fixtures, file);
        for (int rep = -1; rep < 5; rep++)
        {
            var watch = Stopwatch.StartNew();
            using var decoded = SKBitmap.Decode(source) ?? throw new InvalidDataException(source);
            double elapsed = watch.Elapsed.TotalMilliseconds;
            if (rep >= 0) timings.WriteLine($"{name}\t{rep}\t{elapsed:F4}\t{decoded.Width}\t{decoded.Height}");
        }
        using var original = SKBitmap.Decode(source) ?? throw new InvalidDataException(source);
        foreach (int longest in new[] { 512, 1024 })
        {
            double scale = (double)longest / Math.Max(original.Width, original.Height);
            int w = Math.Max(1, (int)Math.Round(original.Width * scale));
            int h = Math.Max(1, (int)Math.Round(original.Height * scale));
            using var resized = new SKBitmap(w, h, SKColorType.Rgba8888, SKAlphaType.Unpremul);
            using (var canvas = new SKCanvas(resized))
            {
                canvas.DrawBitmap(original, new SKRect(0, 0, w, h));
                canvas.Flush();
            }
            string input = name + "-" + longest;
            var bytes = new byte[checked(w * h * 4)];
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                var c = resized.GetPixel(x, y); int p = (y * w + x) * 4;
                bytes[p] = c.Red; bytes[p + 1] = c.Green; bytes[p + 2] = c.Blue; bytes[p + 3] = c.Alpha;
            }
            File.WriteAllBytes(Path.Combine(inputs, input + ".rgba"), bytes);
            jobs.WriteLine($"{input}-color-stacked-spline\t{input}\t{w}\t{h}\tcolor\tstacked\tspline\tphoto");
            jobs.WriteLine($"{input}-color-cutout-polygon\t{input}\t{w}\t{h}\tcolor\tcutout\tpolygon\tphoto");
        }
    }
    return;
}

if (args[0] == "decode-bench")
{
    string output=Path.Combine(root,"results"); Directory.CreateDirectory(output);
    using var log=new StreamWriter(Path.Combine(output,"decode-images.tsv"));
    log.WriteLine("image\trep\tdecode_ms\tresize_ms\twidth\theight");
    var names=File.ReadLines(Path.Combine(build,"jobs.tsv")).Skip(1)
        .Select(l=>l.Split('\t')[1]).Distinct();
    foreach (string name in names)
    {
        string filename=name switch { "forest"=>"generated-forest.png", "luciano"=>"unsplash-luciano.jpg", _=>name+".png" };
        for (int rep=-1; rep<5; rep++)
        {
            var sw=Stopwatch.StartNew();
            using var decoded=SKBitmap.Decode(Path.Combine(root,"fixtures",filename));
            double decode=sw.Elapsed.TotalMilliseconds;
            sw.Restart();
            if (name is "forest" or "luciano")
            {
                using var resized=new SKBitmap(256,name=="forest"?171:170,SKColorType.Rgba8888,SKAlphaType.Unpremul);
                using var canvas=new SKCanvas(resized);
                canvas.DrawBitmap(decoded,new SKRect(0,0,resized.Width,resized.Height));
                canvas.Flush();
            }
            double resize=sw.Elapsed.TotalMilliseconds;
            if (rep>=0) log.WriteLine($"{name}\t{rep}\t{decode:F4}\t{resize:F4}\t{decoded.Width}\t{decoded.Height}");
        }
    }
    return;
}
if (args[0] == "prepare")
{
    foreach (var (name, file, width, height) in new[] {
        ("forest", "generated-forest.png", 256, 171),
        ("luciano", "unsplash-luciano.jpg", 256, 170) })
    {
        using var original = SKBitmap.Decode(Path.Combine(root, "fixtures", file));
        using var bitmap = new SKBitmap(width, height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using (var canvas = new SKCanvas(bitmap))
            canvas.DrawBitmap(original, new SKRect(0, 0, width, height));
        WriteRaw(name, bitmap);
    }
    return;
}
if (args[0] == "run")
{
    string output = Path.Combine(root, "results", "dotnet");
    Directory.CreateDirectory(output);
    using var log = new StreamWriter(Path.Combine(output, "timings.tsv"), false, Encoding.UTF8);
      log.WriteLine("id\trep\tdecode_ms\tbuild_ms\ttrace_ms\twrite_ms\tsegment_ms\tfinish_ms\tstatus\ttrace_allocated_bytes");
    int warm = int.Parse(args[2]), repeat = int.Parse(args[3]);
    foreach (string line in File.ReadLines(Path.Combine(build, "jobs.tsv")).Skip(1))
    {
        string[] f = line.Split('\t');
        string id = f[0];
        if (Environment.GetEnvironmentVariable("VTRACER_AUDIT_FILTER") is string filter &&
            !System.Text.RegularExpressions.Regex.IsMatch(id, filter)) continue;
        try
        {
            var sw = Stopwatch.StartNew();
            byte[] raw = File.ReadAllBytes(Path.Combine(inputs, f[1] + ".rgba"));
            var image = ColorImage.FromRgbaBytes(int.Parse(f[2]), int.Parse(f[3]), raw);
            double decode = sw.Elapsed.TotalMilliseconds;
            sw.Restart();
            var config = new Config {
                Clustering = f[4] switch { "bw" => Clustering.Binary, "water" => Clustering.Watershed, _ => Clustering.ColorCluster },
                Hierarchical = f[5] == "cutout" ? Hierarchical.Cutout : Hierarchical.Stacked,
                Mode = f[6] switch { "pixel" => FitMode.Pixel, "polygon" => FitMode.Polygon, _ => FitMode.Spline }
            };
            if (f[7] == "photo") config = Photo(config);
            if (f[7] == "detail") { config.FilterSpeckle = 0; config.ColorPrecision = 8; config.LayerDifference = 0; }
            if (f[7] == "adaptive") config.BinaryAdaptive = true;
            if (f[7] == "quant8") config.MaxColors = 8;
            if (f[7] == "fine") { config.ColorPrecision = 8; config.LayerDifference = 4; }
            if (f[7] == "keep") config.FilterSpeckle = 0;
            var pipeline = config.Build();
            double buildMs = sw.Elapsed.TotalMilliseconds;
            for (int i = -warm; i < repeat; i++)
            {
                  long allocatedBefore = GC.GetTotalAllocatedBytes(precise: false);
                  sw.Restart();
                var doc = pipeline.Run(image);
                double trace = sw.Elapsed.TotalMilliseconds;
                  long allocated = GC.GetTotalAllocatedBytes(precise: false) - allocatedBefore;
                sw.Restart();
                string svg = pipeline.Writer.Write(doc);
                double write = sw.Elapsed.TotalMilliseconds;
                sw.Restart();
                var seg = pipeline.Segment(image);
                double segment = sw.Elapsed.TotalMilliseconds;
                sw.Restart();
                _ = pipeline.Finish(seg);
                double finish = sw.Elapsed.TotalMilliseconds;
                if (i >= 0)
                {
                    if (i == 0) File.WriteAllText(Path.Combine(output, id + ".svg"), svg, new UTF8Encoding(false));
                      log.WriteLine($"{id}\t{i}\t{decode:F4}\t{buildMs:F4}\t{trace:F4}\t{write:F4}\t{segment:F4}\t{finish:F4}\tok\t{allocated}");
                }
            }
        }
        catch (Exception e) { log.WriteLine($"{id}\t-1\t0\t0\t0\t0\t0\t0\t{e.GetType().Name}: {e.Message.Replace('\n', ' ')}"); }
        log.Flush();
    }
    return;
}

if (args[0] == "focus")
{
    string dir=Path.Combine(root,"results","focus"); Directory.CreateDirectory(dir);
    foreach (string id in new[] {
        "tiny-bw-stacked-spline","tiny-color-cutout-spline","ring-bw-stacked-spline",
        "thin-color-cutout-polygon","scan-color-cutout-polygon","forest-color-cutout-polygon",
        "luciano-color-cutout-polygon","noise-color-cutout-polygon","gradient-photo-color",
        "gradient-quant8-color","scan-bw-stacked-spline","thin-bw-stacked-spline" })
    {
        string name=id.Split('-')[0];
        string[] paths=[Path.Combine(root,"results","sources",name+".png"),
            Path.Combine(root,"results","rendered",id+"-dotnet.png"),
            Path.Combine(root,"results","rendered",id+"-rust.png"),
            Path.Combine(root,"results","rendered",id+"-potrace.png")];
        int cols=File.Exists(paths[3])?4:3;
        using var bmp=new SKBitmap(cols*256,280);
        using var canvas=new SKCanvas(bmp); canvas.Clear(SKColors.White);
        using var font=new SKFont(SKTypeface.Default,15);
        using var paint=new SKPaint { Color=SKColors.Black, IsAntialias=true };
        canvas.DrawText(id,8,17,font,paint);
        for (int col=0; col<cols; col++)
        {
            using var src=SKBitmap.Decode(paths[col]);
            int cw=Math.Min(96,src.Width), ch=Math.Min(96,src.Height);
            int x=(src.Width-cw)/2, y=(src.Height-ch)/2;
            canvas.DrawText(new[]{"Source",".NET","Rust","Potrace"}[col],col*256+8,37,font,paint);
            canvas.DrawBitmap(src,new SKRect(x,y,x+cw,y+ch),new SKRect(col*256,42,col*256+256,278));
        }
        Save(bmp,Path.Combine(dir,id+".png"));
    }
    return;
}
if (args[0] == "sheets")
{
    var rows = File.ReadAllLines(Path.Combine(build, "jobs.tsv")).Skip(1)
        .Select(l => l.Split('\t')).ToArray();
    string sheets = Path.Combine(root, "results", "sheets");
    Directory.CreateDirectory(sheets);
    string sources = Path.Combine(root, "results", "sources");
    Directory.CreateDirectory(sources);
    var names = rows.Select(f => f[1]).Distinct().ToArray();
    foreach (var name in names)
    {
        string normalized = Path.Combine(inputs, name + ".png");
        if (File.Exists(normalized)) File.Copy(normalized, Path.Combine(sources, name + ".png"), true);
        else File.Copy(Path.Combine(root, "fixtures", name + ".png"), Path.Combine(sources, name + ".png"), true);
    }
    foreach (string selection in new[] {
        "color-stacked-pixel", "color-stacked-polygon", "color-stacked-spline",
        "color-cutout-pixel", "color-cutout-polygon", "color-cutout-spline",
        "bw-stacked-pixel", "bw-stacked-polygon", "bw-stacked-spline",
        "bw-cutout-pixel", "bw-cutout-polygon", "bw-cutout-spline",
        "photo-color", "quant8-color", "default-water", "adaptive", "fine-color", "keep-bw-polygon", "keep-bw-spline" })
    {
        var selected = rows.Where(f => f[0].EndsWith(selection)).ToArray();
        for (int start = 0; start < selected.Length; start += 4)
        {
            var group = selected.Skip(start).Take(4).ToArray();
            using var bmp = new SKBitmap(816, group.Length * 220 + 30);
            using var canvas = new SKCanvas(bmp);
            canvas.Clear(new SKColor(238, 238, 238));
            using var text = new SKPaint { Color = SKColors.Black, IsAntialias = true };
            using var font = new SKFont(SKTypeface.Default, 15);
            canvas.DrawText("Source", 8, 19, font, text);
            canvas.DrawText(".NET", 278, 19, font, text);
            canvas.DrawText("Rust", 548, 19, font, text);
            for (int r = 0; r < group.Length; r++)
            {
                var f = group[r]; int top = 30 + r * 220;
                canvas.DrawText(f[0], 8, top + 16, font, text);
                string[] paths = [Path.Combine(sources, f[1] + ".png"),
                    Path.Combine(root, "results", "rendered", f[0] + "-dotnet.png"),
                    Path.Combine(root, "results", "rendered", f[0] + "-rust.png")];
                for (int col = 0; col < 3; col++)
                {
                    if (!File.Exists(paths[col])) continue;
                    using var src = SKBitmap.Decode(paths[col]);
                    float scale = Math.Min(256f / src.Width, 192f / src.Height);
                    float left = 8 + col * 270, y = top + 23;
                    var rect = new SKRect(left, y, left + src.Width * scale, y + src.Height * scale);
                    canvas.DrawRect(rect, new SKPaint { Color = SKColors.White });
                    canvas.DrawBitmap(src, rect);
                }
            }
            Save(bmp, Path.Combine(sheets, selection + "-" + (start / 4 + 1) + ".png"));
        }
    }
    foreach (string name in new[] { "alpha", "holes", "thin", "scan", "ring", "curves" })
    {
        string id = name + "-color-cutout-spline";
        using var bmp = new SKBitmap(768, 276);
        using var canvas = new SKCanvas(bmp);
        canvas.Clear(SKColors.White);
        using var label = new SKPaint { Color = SKColors.Black, IsAntialias = true };
        using var font = new SKFont(SKTypeface.Default, 16);
        canvas.DrawText(id + "  |  source                         .NET                           Rust", 8, 18, font, label);
        string[] paths = [Path.Combine(sources, name + ".png"),
            Path.Combine(root, "results", "rendered", id + "-dotnet.png"),
            Path.Combine(root, "results", "rendered", id + "-rust.png")];
        for (int col = 0; col < 3; col++)
        {
            using var src = SKBitmap.Decode(paths[col]);
            // Identical central crop at 2x, nearest-neighbor enlargement.
            int x = Math.Max(0, (src.Width - 128) / 2), y = Math.Max(0, (src.Height - 112) / 2);
            canvas.DrawBitmap(src, new SKRect(x,y,x+128,y+112), new SKRect(col*256,26,col*256+256,250));
        }
        Save(bmp, Path.Combine(sheets, "crop-" + name + ".png"));
    }
    var mono = rows.Where(f => f[4]=="bw" && f[5]=="stacked" && f[6]=="spline" && f[7]=="default").ToArray();
    for (int start=0; start<mono.Length; start+=4)
    {
        var group=mono.Skip(start).Take(4).ToArray();
        using var bmp=new SKBitmap(1080,group.Length*220+30);
        using var canvas=new SKCanvas(bmp); canvas.Clear(new SKColor(238,238,238));
        using var font=new SKFont(SKTypeface.Default,15);
        using var paint=new SKPaint { Color=SKColors.Black, IsAntialias=true };
        for (int col=0; col<4; col++) canvas.DrawText(new[]{"Source",".NET","Rust","Potrace"}[col],col*270+8,19,font,paint);
        for (int r=0; r<group.Length; r++)
        {
            var f=group[r]; int top=30+r*220;
            canvas.DrawText(f[0],8,top+16,font,paint);
            string[] paths=[Path.Combine(sources,f[1]+".png"),
                .. new[]{"dotnet","rust","potrace"}.Select(i=>Path.Combine(root,"results","rendered",f[0]+"-"+i+".png"))];
            for (int col=0; col<4; col++)
            {
                if (!File.Exists(paths[col])) continue;
                using var src=SKBitmap.Decode(paths[col]);
                float scale=Math.Min(256f/src.Width,192f/src.Height), x=col*270+8, y=top+23;
                var rect=new SKRect(x,y,x+src.Width*scale,y+src.Height*scale);
                using var white=new SKPaint { Color=SKColors.White };
                canvas.DrawRect(rect,white); canvas.DrawBitmap(src,rect);
            }
        }
        Save(bmp,Path.Combine(sheets,"potrace-"+(start/4+1)+".png"));
    }
    return;
}
if (args[0] == "extended-sheet")
{
    string mode = args[2], output = Path.Combine(root, "results");
    var jobs = File.ReadLines(Path.Combine(build, "jobs.tsv")).Skip(1).Select(l => l.Split('\t'))
        .Where(f => f[0].Contains("-512-") && f[0].EndsWith(mode, StringComparison.Ordinal)).ToArray();
    const int cellW = 320, cellH = 265;
    using var sheet = new SKBitmap(cellW * 3, cellH * jobs.Length);
    using var canvas = new SKCanvas(sheet);
    canvas.Clear(SKColors.White);
    using var font = new SKFont(SKTypeface.Default, 15);
    using var ink = new SKPaint { Color = SKColors.Black, IsAntialias = true };
    for (int row = 0; row < jobs.Length; row++)
    {
        var f = jobs[row]; int w = int.Parse(f[2]), h = int.Parse(f[3]);
        byte[] raw = File.ReadAllBytes(Path.Combine(inputs, f[1] + ".rgba"));
        using var source = new SKBitmap(w, h, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
        {
            int p = (y * w + x) * 4;
            source.SetPixel(x, y, new SKColor(raw[p], raw[p + 1], raw[p + 2], raw[p + 3]));
        }
        using var net = SKBitmap.Decode(Path.Combine(output, "rendered", f[0] + "-dotnet.png"));
        using var rust = SKBitmap.Decode(Path.Combine(output, "rendered", f[0] + "-rust.png"));
        foreach (var (bitmap, col) in new[] { (source, 0), (net, 1), (rust, 2) })
        {
            int x = col * cellW, y = row * cellH;
            canvas.DrawText(f[1] + " " + new[] { "source", ".NET", "Rust" }[col], x + 8, y + 17, font, ink);
            float scale = Math.Min((cellW - 16f) / w, (cellH - 30f) / h);
            canvas.DrawBitmap(bitmap, new SKRect(x + 8, y + 24, x + 8 + w * scale, y + 24 + h * scale));
        }
    }
    using var image = SKImage.FromBitmap(sheet);
    using var data = image.Encode(SKEncodedImageFormat.Png, 100);
    using var file = File.Create(Path.Combine(output, "sheet-" + mode + ".png"));
    data.SaveTo(file);
    return;
}

if (args[0] == "scaled-coverage")
{
    string output = Path.Combine(root, "results");
    using var log = new StreamWriter(Path.Combine(output, "scaled-coverage.tsv"));
    log.WriteLine("id\timplementation\ttransparent_fraction\tpartial_alpha_fraction\ttransparent_pixels\ttransparent_bounds");
    foreach (var file in Directory.GetFiles(Path.Combine(output, "resvg4"), "*.png").Order())
    {
        using var bitmap = SKBitmap.Decode(file);
        int transparent = 0, partial = 0, left = bitmap.Width, top = bitmap.Height, right = -1, bottom = -1;
        for (int y = 0; y < bitmap.Height; y++) for (int x = 0; x < bitmap.Width; x++)
        {
            byte a = bitmap.GetPixel(x, y).Alpha;
            if (a == 0)
            {
                transparent++; left = Math.Min(left, x); top = Math.Min(top, y);
                right = Math.Max(right, x); bottom = Math.Max(bottom, y);
            }
            else if (a < 255) partial++;
        }
        string name = Path.GetFileNameWithoutExtension(file);
        int split = name.LastIndexOf('-');
        double n = (double)bitmap.Width * bitmap.Height;
        string bounds = transparent == 0 ? "" : $"{left},{top},{right},{bottom}";
        log.WriteLine($"{name[..split]}\t{name[(split + 1)..]}\t{transparent / n:F6}\t{partial / n:F6}\t{transparent}\t{bounds}");
    }
    return;
}

if (args[0] == "compare-renderers")
{
    string output = Path.Combine(root, "results");
    using var log = new StreamWriter(Path.Combine(output, "renderer-comparison.tsv"));
    log.WriteLine("id\timplementation\tpremultiplied_rgb_mae\talpha_mae\tresvg_transparent_fraction\tskia_transparent_fraction");
    foreach (var fields in File.ReadLines(Path.Combine(build, "jobs.tsv")).Skip(1).Select(l => l.Split('\t')))
    foreach (string implementation in new[] { "dotnet", "rust" })
    {
        string id = fields[0];
        string independent = Path.Combine(output, "resvg", id + "-" + implementation + ".png");
        if (!File.Exists(independent)) continue;
        using var a = SKBitmap.Decode(Path.Combine(output, "rendered", id + "-" + implementation + ".png"));
        using var b = SKBitmap.Decode(independent);
        if (a.Width != b.Width || a.Height != b.Height) throw new InvalidDataException("Renderer dimensions differ: " + id);
        double rgb = 0, alpha = 0; int ta = 0, tb = 0, n = checked(a.Width * a.Height);
        for (int y = 0; y < a.Height; y++) for (int x = 0; x < a.Width; x++)
        {
            var p = a.GetPixel(x, y); var q = b.GetPixel(x, y);
            double pa = p.Alpha / 255.0, qa = q.Alpha / 255.0;
            rgb += (Math.Abs(p.Red * pa - q.Red * qa) + Math.Abs(p.Green * pa - q.Green * qa) +
                Math.Abs(p.Blue * pa - q.Blue * qa)) / 3;
            alpha += Math.Abs(p.Alpha - q.Alpha);
            if (p.Alpha == 0) ta++;
            if (q.Alpha == 0) tb++;
        }
        log.WriteLine($"{id}\t{implementation}\t{rgb / n:F4}\t{alpha / n:F4}\t{(double)tb / n:F6}\t{(double)ta / n:F6}");
    }
    return;
}

if (args[0] == "render")
{
    string rendered = Path.Combine(root, "results", "rendered");
    Directory.CreateDirectory(rendered);
    using var metrics = new StreamWriter(Path.Combine(root, "results", "raster-metrics.tsv"));
    metrics.WriteLine("id\timpl\tmae\talpha_mae\tedge_mae\ttransparent_fraction");
    using var pairs = new StreamWriter(Path.Combine(root, "results", "pair-metrics.tsv"));
    pairs.WriteLine("id\tmean_abs_premul\tfraction_gt40");
    var jobs = File.ReadAllLines(Path.Combine(build, "jobs.tsv")).Skip(1).Select(l => l.Split('\t')).ToArray();
    foreach (var f in jobs)
    {
        if (Environment.GetEnvironmentVariable("VTRACER_AUDIT_FILTER") is string filter &&
            !System.Text.RegularExpressions.Regex.IsMatch(f[0], filter)) continue;
        int w = int.Parse(f[2]), h = int.Parse(f[3]);
        byte[] raw = File.ReadAllBytes(Path.Combine(inputs, f[1] + ".rgba"));
        byte[] target = f[4] == "bw" ? BinaryTarget(raw, w, h, f[7] == "adaptive") : raw;
        foreach (string impl in new[] { "dotnet", "rust", "potrace" })
        {
            string file = Path.Combine(root, "results", impl, f[0] + ".svg");
            if (!File.Exists(file)) continue;
            using var svg = new SKSvg();
            using var stream = File.OpenRead(file);
            var picture = svg.Load(stream) ?? throw new InvalidDataException(file);
            using var bmp = new SKBitmap(w, h, SKColorType.Rgba8888, SKAlphaType.Unpremul);
            using (var canvas = new SKCanvas(bmp)) { canvas.Clear(SKColors.Transparent); canvas.DrawPicture(picture); canvas.Flush(); }
            using (var data = bmp.Encode(SKEncodedImageFormat.Png, 100))
            using (var dest = File.Create(Path.Combine(rendered, f[0] + "-" + impl + ".png"))) data.SaveTo(dest);
            double err = 0, alpha = 0, edge = 0, edgeCount = 0, transparent = 0;
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                int i = (y * w + x) * 4;
                var c = bmp.GetPixel(x, y);
                double a = target[i+3] / 255.0, b = c.Alpha / 255.0;
                // Compare premultiplied RGB to ignore invisible RGB values.
                double d;
                if (f[4] == "bw")
                    d = (Math.Abs(target[i]-(c.Red*b+255*(1-b))) +
                         Math.Abs(target[i+1]-(c.Green*b+255*(1-b))) +
                         Math.Abs(target[i+2]-(c.Blue*b+255*(1-b))))/3;
                else d = (Math.Abs(target[i]*a-c.Red*b)+Math.Abs(target[i+1]*a-c.Green*b)+Math.Abs(target[i+2]*a-c.Blue*b))/3;
                err += d; alpha += Math.Abs((f[4] == "bw" ? 255-target[i] : target[i+3])-c.Alpha);
                if (c.Alpha == 0) transparent++;
                if (x > 0 && (Math.Abs(target[i]-target[i-4])+Math.Abs(target[i+1]-target[i-3])+Math.Abs(target[i+2]-target[i-2])) > 90)
                { edge += d; edgeCount++; }
            }
            metrics.WriteLine($"{f[0]}\t{impl}\t{err/(w*h):F4}\t{alpha/(w*h):F4}\t{edge/Math.Max(1,edgeCount):F4}\t{transparent/(w*h):F4}");
        }
        string netPng = Path.Combine(rendered, f[0] + "-dotnet.png");
        string rustPng = Path.Combine(rendered, f[0] + "-rust.png");
        if (File.Exists(netPng) && File.Exists(rustPng))
        {
            using var net = SKBitmap.Decode(netPng);
            using var rust = SKBitmap.Decode(rustPng);
            double sum = 0; int different = 0;
            for (int y=0; y<h; y++) for (int x=0; x<w; x++)
            {
                var a=net.GetPixel(x,y); var b=rust.GetPixel(x,y);
                double aa=a.Alpha/255.0, ba=b.Alpha/255.0;
                double r=Math.Abs(a.Red*aa-b.Red*ba), g=Math.Abs(a.Green*aa-b.Green*ba), z=Math.Abs(a.Blue*aa-b.Blue*ba);
                sum+=(r+g+z)/3;
                if (Math.Max(r,Math.Max(g,z))>40 || Math.Abs(a.Alpha-b.Alpha)>40) different++;
            }
            pairs.WriteLine($"{f[0]}\t{sum/(w*h):F4}\t{(double)different/(w*h):F6}");
        }
    }
    return;
}
throw new ArgumentException("Unknown command");

void WriteRaw(string name, SKBitmap bmp)
{
    using var file = File.Create(Path.Combine(inputs, name + ".rgba"));
    for (int y = 0; y < bmp.Height; y++) for (int x = 0; x < bmp.Width; x++)
    { var c = bmp.GetPixel(x,y); file.WriteByte(c.Red); file.WriteByte(c.Green); file.WriteByte(c.Blue); file.WriteByte(c.Alpha); }
    using var png = bmp.Encode(SKEncodedImageFormat.Png, 100);
    using var dest = File.Create(Path.Combine(inputs, name + ".png")); png.SaveTo(dest);
}
static Config Photo(Config c)
{
    c.FilterSpeckle = 10; c.ColorPrecision = 8; c.LayerDifference = 48; c.CornerThreshold = 180;
    return c;
}
static void Save(SKBitmap bitmap, string path)
{
    using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
    using var dest = File.Create(path); data.SaveTo(dest);
}
static byte[] BinaryTarget(byte[] raw, int w, int h, bool adaptive)
{
    var target = new byte[raw.Length];
    var integral = new long[(w+1)*(h+1)];
    for (int y=0; y<h; y++) for (int x=0; x<w; x++)
    {
        int i=(y*w+x)*4, v=(raw[i]+raw[i+1]+raw[i+2])/3, k=(y+1)*(w+1)+x+1;
        integral[k]=v+integral[k-1]+integral[k-w-1]-integral[k-w-2];
    }
    int half=Math.Max(1,Math.Min(w,h)/8)/2;
    for (int y=0; y<h; y++) for (int x=0; x<w; x++)
    {
        int i=(y*w+x)*4, v=(raw[i]+raw[i+1]+raw[i+2])/3;
        bool ink=v<128;
        if (adaptive)
        {
            int x0=Math.Max(0,x-half), x1=Math.Min(w,x+half+1), y0=Math.Max(0,y-half), y1=Math.Min(h,y+half+1);
            long sum=integral[y1*(w+1)+x1]-integral[y0*(w+1)+x1]-integral[y1*(w+1)+x0]+integral[y0*(w+1)+x0];
            ink=v*(x1-x0)*(y1-y0)<=sum*0.85;
        }
        byte c=ink ? (byte)0 : (byte)255;
        target[i]=target[i+1]=target[i+2]=c; target[i+3]=255;
    }
    return target;
}
