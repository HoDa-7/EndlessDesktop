using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace EndlessDesktop;

public static class DrawHelper
{
    public static void RoundRectInto(GraphicsPath p, Rectangle r, int radius)
    {
        p.Reset();
        if (r.Width <= 0 || r.Height <= 0) return;
        int d = Math.Max(0, Math.Min(radius * 2, Math.Min(r.Width, r.Height)));
        if (d <= 0) { p.AddRectangle(r); return; }
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
    }
    public static GraphicsPath RoundRect(Rectangle r, int radius) { var p = new GraphicsPath(); RoundRectInto(p, r, radius); return p; }
}

public interface ICanvasRenderer : IDisposable
{
    void DrawShadow(Graphics g, Rectangle r, int radius, int spread, int alpha);
}

public sealed class GdiRenderer : ICanvasRenderer
{
    public void DrawShadow(Graphics g, Rectangle r, int radius, int spread, int alpha)
    {
        if (r.Width <= 0 || r.Height <= 0 || alpha <= 0 || spread <= 0) return;
        var sm = g.SmoothingMode; g.SmoothingMode = SmoothingMode.AntiAlias;
        for (int i = spread; i >= 1; i--)
        {
            int a = (int)(alpha * (1f - i / (float)(spread + 1)) * 0.55f);
            if (a <= 0) continue;
            using var path = DrawHelper.RoundRect(new Rectangle(r.X - i, r.Y - i + 2, r.Width + i * 2, r.Height + i * 2), radius + i);
            using var pen = new Pen(Color.FromArgb(a, 0, 0, 0), 1.6f);
            g.DrawPath(pen, path);
        }
        g.SmoothingMode = sm;
    }
    public void Dispose() { }
}

public sealed class GpuRenderer : ICanvasRenderer
{
    private readonly Dictionary<(int R, int S, int A), LinkedListNode<((int, int, int) K, Bitmap B)>> _map = new();
    private readonly LinkedList<((int, int, int) K, Bitmap B)> _lru = new();
    private const int Cap = 48;

    public void DrawShadow(Graphics g, Rectangle r, int radius, int spread, int alpha)
    {
        if (r.Width <= 0 || r.Height <= 0 || alpha <= 0 || spread <= 0) return;
        radius = Math.Clamp(radius, 0, 64); spread = Math.Clamp(spread, 1, 32); alpha = Math.Clamp(alpha, 1, 255);
        var tile = GetTile(radius, spread, alpha);
        int c = tile.Width / 2;
        var d = new Rectangle(r.X - spread, r.Y - spread + 2, r.Width + spread * 2, r.Height + spread * 2);
        var old = g.InterpolationMode; g.InterpolationMode = InterpolationMode.NearestNeighbor;
        NineSlice(g, tile, d, c);
        g.InterpolationMode = old;
    }

    private Bitmap GetTile(int radius, int spread, int alpha)
    {
        var key = (radius, spread, alpha);
        if (_map.TryGetValue(key, out var node)) { _lru.Remove(node); _lru.AddFirst(node); return node.Value.B; }
        int corner = radius + spread, side = corner * 2 + 2;
        var bmp = new Bitmap(side, side, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var core = new Rectangle(spread, spread, 2, 2);
            for (int i = spread; i >= 1; i--)
            {
                int a = (int)(alpha * (1f - i / (float)(spread + 1)) * 0.55f);
                if (a <= 0) continue;
                using var path = DrawHelper.RoundRect(new Rectangle(core.X - i, core.Y - i, core.Width + i * 2, core.Height + i * 2), radius + i);
                using var pen = new Pen(Color.FromArgb(a, 0, 0, 0), 1.6f);
                g.DrawPath(pen, path);
            }
        }
        var n = _lru.AddFirst((key, bmp)); _map[key] = n;
        while (_map.Count > Cap) { var last = _lru.Last!; _lru.RemoveLast(); _map.Remove(last.Value.K); last.Value.B.Dispose(); }
        return bmp;
    }

    private static void NineSlice(Graphics g, Bitmap t, Rectangle d, int c)
    {
        if (d.Width < c * 2 || d.Height < c * 2) { g.DrawImage(t, d); return; }
        int s = t.Width;
        g.DrawImage(t, new Rectangle(d.X, d.Y, c, c), new Rectangle(0, 0, c, c), GraphicsUnit.Pixel);
        g.DrawImage(t, new Rectangle(d.Right - c, d.Y, c, c), new Rectangle(s - c, 0, c, c), GraphicsUnit.Pixel);
        g.DrawImage(t, new Rectangle(d.X, d.Bottom - c, c, c), new Rectangle(0, s - c, c, c), GraphicsUnit.Pixel);
        g.DrawImage(t, new Rectangle(d.Right - c, d.Bottom - c, c, c), new Rectangle(s - c, s - c, c, c), GraphicsUnit.Pixel);
        g.DrawImage(t, new Rectangle(d.X + c, d.Y, d.Width - c * 2, c), new Rectangle(c, 0, s - c * 2, c), GraphicsUnit.Pixel);
        g.DrawImage(t, new Rectangle(d.X + c, d.Bottom - c, d.Width - c * 2, c), new Rectangle(c, s - c, s - c * 2, c), GraphicsUnit.Pixel);
        g.DrawImage(t, new Rectangle(d.X, d.Y + c, c, d.Height - c * 2), new Rectangle(0, c, c, s - c * 2), GraphicsUnit.Pixel);
        g.DrawImage(t, new Rectangle(d.Right - c, d.Y + c, c, d.Height - c * 2), new Rectangle(s - c, c, c, s - c * 2), GraphicsUnit.Pixel);
        g.DrawImage(t, new Rectangle(d.X + c, d.Y + c, d.Width - c * 2, d.Height - c * 2), new Rectangle(c, c, s - c * 2, s - c * 2), GraphicsUnit.Pixel);
    }

    public void Dispose()
    {
        foreach (var n in _lru) n.B.Dispose();
        _lru.Clear(); _map.Clear();
    }
}