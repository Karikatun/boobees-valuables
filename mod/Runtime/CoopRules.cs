using System;

namespace BoobeesValuables
{
    // Pure state rules: shared by gameplay and executable offline regression checks.
    internal sealed class BooBoxGate
    {
        internal bool Opened { get; private set; }
        internal bool TryOpen(float current, float original)
        {
            if (Opened || original <= 0 || float.IsNaN(current) || current >= original * .60f) return false;
            Opened = true;
            return true;
        }
    }

    internal sealed class DamageVoiceGate
    {
        private double next;
        internal bool TryPlay(float before, float after, double now, double cooldown)
        {
            if (!(after < before) || now < next) return false;
            next = now + cooldown;
            return true;
        }
    }

    internal sealed class PhotoBudget
    {
        internal const int Price = 600;
        private bool busy;
        private double next;
        internal bool TryPrint(float current, double now, Func<bool> createPhoto, out float remaining)
        {
            remaining = current;
            if (busy || now < next || float.IsNaN(current) || float.IsInfinity(current) || current < Price) return false;
            busy = true;
            try
            {
                if (!createPhoto()) return false;
                remaining = current - Price;
                next = now + 2.5;
                return true;
            }
            finally { busy = false; }
        }
    }

    internal static class CupMath
    {
        internal const float InitialFill = .82f;
        private const int Rings = 8, Segments = 24;
        private static float Clamp01(float x) => Math.Max(0f, Math.Min(1f, x));

        // Equal-area disk quadrature of a plane clipped against a vertical cylinder.
        // Cups are local Y-up with bottom at Y=0. n is world-up expressed in cup coordinates.
        internal static float VolumeBelow(float nx, float ny, float nz, float plane, float radius, float height)
        {
            double sum = 0;
            for (int ring = 0; ring < Rings; ring++)
            {
                double r = radius * Math.Sqrt((ring + .5) / Rings);
                for (int segment = 0; segment < Segments; segment++)
                {
                    double angle = (segment + .5) * Math.PI * 2 / Segments;
                    double radial = nx * r * Math.Cos(angle) + nz * r * Math.Sin(angle);
                    if (Math.Abs(ny) < .00001f) sum += radial <= plane ? 1 : 0;
                    else
                    {
                        float depth = Clamp01((float)((plane - radial) / (ny * height)));
                        sum += ny > 0 ? depth : 1f - depth;
                    }
                }
            }
            return (float)(sum / (Rings * Segments));
        }

        internal static float MaximumRetained(float nx, float ny, float nz, float radius, float height)
        {
            float rimLow = ny * height - radius * (float)Math.Sqrt(nx * nx + nz * nz);
            return Clamp01(VolumeBelow(nx, ny, nz, rimLow, radius, height) / InitialFill);
        }

        internal static float SurfacePlane(float nx, float ny, float nz, float radius, float height, float remaining)
        {
            float radial = radius * (float)Math.Sqrt(nx * nx + nz * nz);
            float low = Math.Min(0, ny * height) - radial;
            float high = Math.Max(0, ny * height) + radial;
            float target = Clamp01(remaining) * InitialFill;
            for (int i = 0; i < 18; i++)
            {
                float middle = (low + high) * .5f;
                if (VolumeBelow(nx, ny, nz, middle, radius, height) < target) low = middle;
                else high = middle;
            }
            return (low + high) * .5f;
        }

        internal static float Spill(ref float remaining, float safe, float step)
        {
            float excess = Math.Max(0, remaining - Clamp01(safe));
            float loss = Math.Min(excess, Math.Max(0, step) * (.12f + excess * 1.8f));
            remaining = Clamp01(remaining - loss);
            return loss;
        }
    }
}
