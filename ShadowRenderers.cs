using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace EndlessDesktop;

public interface IShadowRenderer : IDisposable
{
    void DrawShadow(Graphics g, Rectangle r, int radius, int spread, int alpha);
    void DrawPanel(Graphics g, Rectangle r, int radius, Color fill, Color border);
}

/// Простой путь: концентрические скруглённые обводки.
public sealed class GdiShadowRenderer : IShadowRenderer
{
    private readonly GraphicsPath _path = new();

    public void DrawShadow(Graphics g, Rectangle r, int radius, int spread, int alpha)
    {
        if (r.Width <= 0 || r.Height <= 0 || spread <= 0 || alpha <= 0) return;
        var old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        for (int i = spread; i >= 1; i--)
        {
            int a = Falloff(alpha, i, spread);
            if (a <= 0) continue;
            var rr = new Rectangle(r.X - i, r.Y - i + 2, r.Width + i * 2, r.Height + i * 2);
            DrawHelper.RoundRectInto(_path, rr, radius + i);
            using var pen = new Pen(Color.FromArgb(a, 0, 0, 0), 1.6f);
            g.DrawPath(pen, _path);
        }
        g.SmoothingMode = old;
    }

    public void DrawPanel(Graphics g, Rectangle r, int radius, Color fill, Color border)
    {
        if (r.Width <= 0 || r.Height <= 0) return;
        var old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        DrawHelper.RoundRectInto(_path, r, radius);
        if (fill.A > 0) { using var b = new SolidBrush(fill); g.FillPath(b, _path); }
        if (border.A > 0) { using var p = new Pen(border, 1f); g.DrawPath(p, _path); }
        g.SmoothingMode = old;
    }

    internal static int Falloff(int alpha, int i, int spread)
        => (int)(alpha * (1f - i / (float)(spread + 1)) * 0.55f);

    public void Dispose() => _path.Dispose();
}

/// Кэш: тень рисуется один раз в тайл, дальше тянется девятью сегментами. LRU 48.
public sealed class CachedShadowRenderer : IShadowRenderer
{
    private readonly record struct Key(int Radius, int Spread, int Alpha);

    private sealed class Node
    {
        public Key Key;
        public Bitmap Tile = null!;
        public int Corner;
    }

    private const int Capacity = 96;
    private readonly Dictionary<Key, LinkedListNode<Node>> _map = new();
    private readonly LinkedList<Node> _lru = new();
    private readonly GraphicsPath _path = new();

    public void DrawShadow(Graphics g, Rectangle r, int radius, int spread, int alpha)
    {
        if (r.Width <= 0 || r.Height <= 0 || spread <= 0 || alpha <= 0) return;

        // Верхние пределы подняты: при сильном зуме тень больше не «упирается» в 32 px и масштабируется дальше.
        radius = Math.Clamp(radius, 0, 200);
        spread = Math.Clamp(spread, 1, 96);
        alpha = Math.Clamp(alpha, 1, 255);

        // Квантование: при наведении alpha/spread меняются КАЖДЫЙ кадр анимации, и кэш не попадал
        // ни разу — тень пересобиралась целиком 60 раз в секунду. Шаг незаметен глазу, попадания — есть.
        radius = (radius / 2) * 2;
        spread = (spread / 2) * 2;
        alpha = (alpha / 8) * 8;

        var node = Get(radius, spread, alpha);
        int c = node.Value.Corner;
        var dest = new Rectangle(r.X - spread, r.Y - spread + 2, r.Width + spread * 2, r.Height + spread * 2);

        var oldInterp = g.InterpolationMode;
        var oldPixel = g.PixelOffsetMode;
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        NineSlice(g, node.Value.Tile, dest, c);
        g.InterpolationMode = oldInterp;
        g.PixelOffsetMode = oldPixel;
    }

    public void DrawPanel(Graphics g, Rectangle r, int radius, Color fill, Color border)
    {
        if (r.Width <= 0 || r.Height <= 0) return;
        var old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        DrawHelper.RoundRectInto(_path, r, radius);
        if (fill.A > 0) { using var b = new SolidBrush(fill); g.FillPath(b, _path); }
        if (border.A > 0) { using var p = new Pen(border, 1f); g.DrawPath(p, _path); }
        g.SmoothingMode = old;
    }

    private LinkedListNode<Node> Get(int radius, int spread, int alpha)
    {
        var key = new Key(radius, spread, alpha);
        if (_map.TryGetValue(key, out var found))
        {
            _lru.Remove(found);
            _lru.AddFirst(found);
            return found;
        }

        var node = new Node { Key = key, Tile = BuildTile(radius, spread, alpha), Corner = radius + spread };
        var added = _lru.AddFirst(node);
        _map[key] = added;

        while (_map.Count > Capacity)
        {
            var last = _lru.Last!;
            _lru.RemoveLast();
            _map.Remove(last.Value.Key);
            last.Value.Tile.Dispose();
        }
        return added;
    }

    private static Bitmap BuildTile(int radius, int spread, int alpha)
    {
        int core = radius * 2 + 2;
        int side = core + spread * 2;
        var bmp = new Bitmap(side, side, PixelFormat.Format32bppPArgb);

        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        using var path = new GraphicsPath();
        for (int i = spread; i >= 1; i--)
        {
            int a = GdiShadowRenderer.Falloff(alpha, i, spread);
            if (a <= 0) continue;
            var rr = new Rectangle(spread - i, spread - i, core + i * 2, core + i * 2);
            DrawHelper.RoundRectInto(path, rr, radius + i);
            using var pen = new Pen(Color.FromArgb(a, 0, 0, 0), 1.6f);
            g.DrawPath(pen, path);
        }
        return bmp;
    }

    private static void NineSlice(Graphics g, Bitmap t, Rectangle d, int c)
    {
        int s = t.Width;
        if (c <= 0 || d.Width < c * 2 || d.Height < c * 2) { g.DrawImage(t, d); return; }

        int midW = d.Width - c * 2, midH = d.Height - c * 2, srcMid = s - c * 2;

        g.DrawImage(t, new Rectangle(d.X, d.Y, c, c), new Rectangle(0, 0, c, c), GraphicsUnit.Pixel);
        g.DrawImage(t, new Rectangle(d.Right - c, d.Y, c, c), new Rectangle(s - c, 0, c, c), GraphicsUnit.Pixel);
        g.DrawImage(t, new Rectangle(d.X, d.Bottom - c, c, c), new Rectangle(0, s - c, c, c), GraphicsUnit.Pixel);
        g.DrawImage(t, new Rectangle(d.Right - c, d.Bottom - c, c, c), new Rectangle(s - c, s - c, c, c), GraphicsUnit.Pixel);

        g.DrawImage(t, new Rectangle(d.X + c, d.Y, midW, c), new Rectangle(c, 0, srcMid, c), GraphicsUnit.Pixel);
        g.DrawImage(t, new Rectangle(d.X + c, d.Bottom - c, midW, c), new Rectangle(c, s - c, srcMid, c), GraphicsUnit.Pixel);
        g.DrawImage(t, new Rectangle(d.X, d.Y + c, c, midH), new Rectangle(0, c, c, srcMid), GraphicsUnit.Pixel);
        g.DrawImage(t, new Rectangle(d.Right - c, d.Y + c, c, midH), new Rectangle(s - c, c, c, srcMid), GraphicsUnit.Pixel);
    }

    public void Dispose()
    {
        foreach (var n in _lru) n.Tile.Dispose();
        _lru.Clear();
        _map.Clear();
        _path.Dispose();
    }
}

public static class ShadowRendererFactory
{
    public static IShadowRenderer Create(bool cached)
    {
        try { return cached ? new CachedShadowRenderer() : new GdiShadowRenderer(); }
        catch (Exception ex) { Logger.Error("ShadowRendererFactory", ex); return new GdiShadowRenderer(); }
    }
}
