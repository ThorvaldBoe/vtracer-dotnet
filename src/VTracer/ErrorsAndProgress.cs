namespace VTracer;

public enum ErrorKind { EmptyImage, NoKeyColor, Unsupported, Cancelled, Other }

/// <summary>Failure produced by the converter or one of its stages.</summary>
public sealed class VTracerException : Exception
{
    public ErrorKind Kind { get; }
    public VTracerException(ErrorKind kind, string message) : base(message) => Kind = kind;

    public static VTracerException EmptyImage() => new(ErrorKind.EmptyImage, "input image is empty");
    public static VTracerException NoKeyColor() => new(ErrorKind.NoKeyColor, "unable to find an unused color in image to use as key");
    public static VTracerException Unsupported(string what) => new(ErrorKind.Unsupported, $"unsupported: {what}");
    public static VTracerException Cancelled() => new(ErrorKind.Cancelled, "conversion cancelled");
    public static VTracerException Other(string message) => new(ErrorKind.Other, message);
}

/// <summary>A thread-safe cancellation request shared by token copies.</summary>
public sealed class CancelToken
{
    private sealed class State { public int Cancelled; }
    private readonly State _state;
    public CancelToken() : this(new State()) { }
    private CancelToken(State state) => _state = state;
    public CancelToken Clone() => new(_state);
    public void Cancel() => Interlocked.Exchange(ref _state.Cancelled, 1);
    public bool IsCancelled => Volatile.Read(ref _state.Cancelled) != 0;
}

public enum Phase { Segment, Compose, Optimize }
public readonly record struct Progress(Phase Phase, float Fraction);

/// <summary>Cancellation and progress hooks passed through pipeline stages.</summary>
public sealed class PipelineContext(CancelToken cancel, Action<Progress>? onProgress = null)
{
    public CancelToken Cancel { get; } = cancel ?? throw new ArgumentNullException(nameof(cancel));
    public void Check()
    {
        if (Cancel.IsCancelled) throw VTracerException.Cancelled();
    }
    public void Report(Phase phase, float fraction) => onProgress?.Invoke(new(phase, Math.Clamp(fraction, 0f, 1f)));
}
