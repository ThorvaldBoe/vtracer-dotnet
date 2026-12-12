using VisionCortex;

namespace VTracer;

internal readonly record struct OkLab(double L, double A, double B)
{
    public static OkLab FromColor(Color color)
    {
        static double Linear(byte channel)
        {
            var value = channel / 255.0;
            return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
        }

        var r = Linear(color.R);
        var g = Linear(color.G);
        var b = Linear(color.B);
        var l = 0.4122214708 * r + 0.5363325363 * g + 0.0514459929 * b;
        var m = 0.2119034982 * r + 0.6806995451 * g + 0.1073969566 * b;
        var s = 0.0883024619 * r + 0.2817188376 * g + 0.6299787005 * b;
        var lRoot = Math.Cbrt(l);
        var mRoot = Math.Cbrt(m);
        var sRoot = Math.Cbrt(s);
        return new(
            0.2104542553 * lRoot + 0.7936177850 * mRoot - 0.0040720468 * sRoot,
            1.9779984951 * lRoot - 2.4285922050 * mRoot + 0.4505937099 * sRoot,
            0.0259040371 * lRoot + 0.7827717662 * mRoot - 0.8086757660 * sRoot);
    }

    public double DistanceSquared(OkLab other)
    {
        var dl = L - other.L;
        var da = A - other.A;
        var db = B - other.B;
        return dl * dl + da * da + db * db;
    }
}
