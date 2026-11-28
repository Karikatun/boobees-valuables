using UnityEngine;

namespace BoobeesValuables
{
    internal static class ValuableNoise
    {
        // Base investigation radii before the game's per-enemy hearing multiplier.
        internal const float CameraRadius = 6f;
        internal const float ThroneBounceRadius = 5f;
        internal const float RadioRadius = 8f;
        internal const float BoxRadius = 9f;
        internal const float PillowRadius = 10f;
        internal const float StatueRadius = 12f;

        internal static float PourRadius(float volumeFraction) => Mathf.Lerp(2f, 4f, volumeFraction);

        internal static bool Report(Vector3 position, float radius)
        {
            if (!SemiFunc.IsMasterClientOrSingleplayer() || !EnemyDirector.instance) return false;
            SemiFunc.EnemyInvestigate(position, radius, false);
            return true;
        }

        internal static void ReportPeriodically(Vector3 position, float radius, ref double nextReportAt)
        {
            double now = Time.timeAsDouble;
            if (now >= nextReportAt && Report(position, radius))
                nextReportAt = now + 1.0;
        }
    }
}
