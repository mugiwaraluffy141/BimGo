using System.Numerics;

// The class belongs to the Physics namespace
namespace BimGo.Physics
{
    /// <summary>
    /// Ray intersection routines (after Ericson, Real-Time Collision Detection).
    /// All allocation-free.
    /// </summary>
    internal static class GeoMath
    {
        /// <summary>
        /// Two-sided Möller–Trumbore ray/triangle test.
        /// </summary>
        /// <param name="origin">Ray origin.</param>
        /// <param name="dir">Ray direction (not necessarily unit).</param>
        /// <param name="a">Vertex A.</param>
        /// <param name="b">Vertex B.</param>
        /// <param name="c">Vertex C.</param>
        /// <param name="tMax">Maximum parameter.</param>
        /// <param name="t">Hit parameter.</param>
        /// <returns>True on a hit in [0, tMax].</returns>
        public static bool RayTriangle(Vector3 origin, Vector3 dir, Vector3 a, Vector3 b, Vector3 c, float tMax, out float t)
        {
            t = 0f;
            Vector3 e1 = b - a, e2 = c - a;
            Vector3 pv = Vector3.Cross(dir, e2);
            float det = Vector3.Dot(e1, pv);
            if (MathF.Abs(det) < 1e-12f) { return false; }

            float inv = 1f / det;
            Vector3 tv = origin - a;
            float u = Vector3.Dot(tv, pv) * inv;
            if (u < 0f || u > 1f) { return false; }

            Vector3 qv = Vector3.Cross(tv, e1);
            float v = Vector3.Dot(dir, qv) * inv;
            if (v < 0f || u + v > 1f) { return false; }

            t = Vector3.Dot(e2, qv) * inv;
            return t >= 0f && t <= tMax;
        }

        /// <summary>
        /// Ray/AABB slab test.
        /// </summary>
        /// <param name="origin">Ray origin.</param>
        /// <param name="invDir">Component-wise reciprocal of the ray direction.</param>
        /// <param name="min">Box minimum.</param>
        /// <param name="max">Box maximum.</param>
        /// <param name="tMax">Maximum parameter.</param>
        /// <param name="tNear">Entry parameter.</param>
        /// <returns>True if the ray hits the box before tMax.</returns>
        public static bool RayAabb(Vector3 origin, Vector3 invDir, Vector3 min, Vector3 max, float tMax, out float tNear)
        {
            Vector3 t0 = (min - origin) * invDir;
            Vector3 t1 = (max - origin) * invDir;
            Vector3 tSmall = Vector3.Min(t0, t1);
            Vector3 tBig = Vector3.Max(t0, t1);
            tNear = MathF.Max(MathF.Max(tSmall.X, tSmall.Y), MathF.Max(tSmall.Z, 0f));
            float tFar = MathF.Min(MathF.Min(tBig.X, tBig.Y), MathF.Min(tBig.Z, tMax));
            return tNear <= tFar;
        }

        /// <summary>
        /// Safe reciprocal of a direction for slab tests.
        /// </summary>
        public static Vector3 Reciprocal(Vector3 d)
        {
            return new Vector3(
                MathF.Abs(d.X) > 1e-12f ? 1f / d.X : 1e12f * MathF.Sign(d.X == 0f ? 1f : d.X),
                MathF.Abs(d.Y) > 1e-12f ? 1f / d.Y : 1e12f * MathF.Sign(d.Y == 0f ? 1f : d.Y),
                MathF.Abs(d.Z) > 1e-12f ? 1f / d.Z : 1e12f * MathF.Sign(d.Z == 0f ? 1f : d.Z));
        }
    }
}
