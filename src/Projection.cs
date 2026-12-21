using System.Numerics;

namespace CS2ExternalBoxEsp;

internal static class Projection
{
    public static bool Screen(Matrix4x4 m, Vector3 p, Size size, out PointF result)
    {
        float w = m.M41 * p.X + m.M42 * p.Y + m.M43 * p.Z + m.M44;
        result = default;
        if (!float.IsFinite(w) || w < 0.01f) return false;
        float x = (m.M11 * p.X + m.M12 * p.Y + m.M13 * p.Z + m.M14) / w;
        float y = (m.M21 * p.X + m.M22 * p.Y + m.M23 * p.Z + m.M24) / w;
        if (!float.IsFinite(x) || !float.IsFinite(y)) return false;
        result = new((x + 1) * size.Width / 2, (1 - y) * size.Height / 2);
        return true;
    }

    public static bool Box(Matrix4x4 matrix, Player player, Size size, out Rectangle box)
    {
        box = default;
        if (!Screen(matrix, player.Head, size, out var head) || !Screen(matrix, player.Feet, size, out var feet)) return false;
        float height = feet.Y - head.Y, width = height * 0.45f;
        if (height < 3 || height > size.Height * 3) return false;
        var bounds = new RectangleF(head.X - width / 2, head.Y, width, height);
        if (!bounds.IntersectsWith(new RectangleF(PointF.Empty, size))) return false;
        box = Rectangle.Round(bounds);
        return true;
    }
}
