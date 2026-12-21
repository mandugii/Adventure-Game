using UnityEngine;

// Local XZ outline, counterclockwise as seen from above. The mesh and hit test
// share this silhouette so the notches beside the stem are not solid.
public static class CursorShape
{
    public static readonly Vector2[] Outline =
    {
        new(0, 1.18f), new(-.79f, -.46f), new(-.235f, -.24f),
        new(-.235f, -.96f), new(.235f, -.96f), new(.235f, -.24f), new(.79f, -.46f)
    };

    static readonly int[][] Pieces = { new[] { 0, 1, 2 }, new[] { 0, 2, 3, 4, 5 }, new[] { 0, 5, 6 } };

    public static Vector2[] Offsets(Transform cursor)
    {
        var points = new Vector2[Outline.Length];
        for (int i = 0; i < points.Length; i++)
        {
            Vector3 v = cursor.TransformVector(new Vector3(Outline[i].x, 0, Outline[i].y));
            points[i] = new Vector2(v.x, v.z);
        }
        return points;
    }

    public static bool Sweep(Vector2[] a, Vector2[] b, Vector2 relativeStart, Vector2 motion, out float first)
    {
        first = float.PositiveInfinity;
        foreach (var pa in Pieces)
        foreach (var pb in Pieces)
        {
            float enter = 0, leave = 1;
            if (Axes(a, pa, b, pb, relativeStart, motion, ref enter, ref leave) &&
                Axes(b, pb, a, pa, -relativeStart, -motion, ref enter, ref leave))
                first = Mathf.Min(first, enter);
        }
        return first <= 1;
    }

    // Intersect the time intervals in which both projections overlap on every edge normal.
    static bool Axes(Vector2[] a, int[] pa, Vector2[] b, int[] pb, Vector2 start, Vector2 motion,
        ref float enter, ref float leave)
    {
        int previous = pa[pa.Length - 1];
        foreach (int i in pa)
        {
            Vector2 axis = Vector2.Perpendicular(a[i] - a[previous]);
            previous = i;
            Project(a, pa, axis, out float loA, out float hiA);
            Project(b, pb, axis, out float loB, out float hiB);
            float offset = Vector2.Dot(axis, start);
            float speed = Vector2.Dot(axis, motion);
            float near = loB - hiA - offset, far = hiB - loA - offset;
            if (Mathf.Abs(speed) < .000001f)
            {
                if (near > 0 || far < 0) return false;
                continue;
            }
            float t0 = near / speed, t1 = far / speed;
            enter = Mathf.Max(enter, Mathf.Min(t0, t1));
            leave = Mathf.Min(leave, Mathf.Max(t0, t1));
            if (enter > leave) return false;
        }
        return true;
    }

    static void Project(Vector2[] points, int[] piece, Vector2 axis, out float min, out float max)
    {
        min = max = Vector2.Dot(points[piece[0]], axis);
        for (int i = 1; i < piece.Length; i++)
        {
            float d = Vector2.Dot(points[piece[i]], axis);
            min = Mathf.Min(min, d);
            max = Mathf.Max(max, d);
        }
    }

    public static Vector2 Contact(Vector2[] a, Vector2[] b, Vector2 centerA, Vector2 centerB)
    {
        float best = float.PositiveInfinity;
        Vector2 point = centerB;
        FindClosest(a, centerA, b, centerB, ref best, ref point);
        FindClosest(b, centerB, a, centerA, ref best, ref point);
        return point;
    }

    static void FindClosest(Vector2[] vertices, Vector2 origin, Vector2[] edges, Vector2 other,
        ref float best, ref Vector2 point)
    {
        foreach (var vertex in vertices)
        {
            var p = vertex + origin;
            for (int j = 0; j < edges.Length; j++)
            {
                var edge = edges[(j + 1) % edges.Length] - edges[j];
                var d = p - (other + edges[j]);
                float u = Mathf.Clamp01(Vector2.Dot(d, edge) / edge.sqrMagnitude);
                float distance = (d - edge * u).sqrMagnitude;
                if (distance >= best) continue;
                point = p;
                best = distance;
            }
        }
    }
}
