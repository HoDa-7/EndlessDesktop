using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace EndlessDesktop;

public partial class Form1
{
    // ═══════════════════════════════════════════════════════════
    //  GDI-ресурсы
    // ═══════════════════════════════════════════════════════════

    private Pen _gridPen = null!, _axisPen = null!, _focusPen = null!, _glowPen = null!, _zonePen = null!, _guidePen = null!;
    private SolidBrush _dotBrush = null!, _selectionBrush = null!, _minimapWinBrush = null!,
                       _hudBg = null!, _hudFg = null!, _minimapBg = null!, _zoneTitle = null!, _widgetBg = null!;
    private readonly GraphicsPath _path = new();
    private IShadowRenderer _shadows = null!;
    private readonly Dictionary<(int, FontStyle), Font> _fontCache = new();
    private List<Font> _retiredFonts = new();

    private static readonly StringFormat FmtLeft = new()
    { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
    private static readonly StringFormat FmtCenter = new()
    { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };

    private void RebuildThemeResources()
    {
        _gridPen?.Dispose(); _axisPen?.Dispose(); _focusPen?.Dispose(); _glowPen?.Dispose();
        _zonePen?.Dispose(); _guidePen?.Dispose();
        _dotBrush?.Dispose(); _selectionBrush?.Dispose(); _minimapWinBrush?.Dispose();
        _hudBg?.Dispose(); _hudFg?.Dispose(); _minimapBg?.Dispose(); _zoneTitle?.Dispose(); _widgetBg?.Dispose();

        _shadows?.Dispose();
        _shadows = ShadowRendererFactory.Create(_settings.UseGpuRenderer);

        // Сетка, оси, наведение и панели холста берут цвета/толщины из CSS-темы,
        // а не из JSON-настроек: иначе тема не могла менять фон и сетку.
        string canvas = Css.CssDom.Canvas;
        Color gridColor = Css.CssSkin.Color(Css.CssDom.CanvasGrid, "color",
            ThemeColor("grid-color", _settings.GridColor), tag: "canvas");
        Color axisColor = Css.CssSkin.Color(Css.CssDom.CanvasAxes, "color",
            ThemeColor("axis-color", _settings.AxisColor), tag: "canvas");
        float gridWidth = (float)Css.CssSkin.Number(Css.CssDom.CanvasGrid, "border-width", ThemeNumber("grid-width", 1.0), tag: "canvas");
        float axisWidth = (float)Css.CssSkin.Number(Css.CssDom.CanvasAxes, "border-width", ThemeNumber("axis-width", 1.5), tag: "canvas");

        _gridPen = new Pen(gridColor, gridWidth);
        _axisPen = new Pen(axisColor, axisWidth);
        _focusPen = new Pen(Css.CssSkin.Color(Css.CssDom.Window, "outline-color", Sx.Accent, tag: "div"), 2f);
        _glowPen = new Pen(Css.CssSkin.Color(Css.CssDom.Window, "outline-color", Color.FromArgb(90, Sx.Accent), tag: "div"), 6f);
        _zonePen = new Pen(Css.CssSkin.Color(Css.CssDom.Zone, "border-color", Color.FromArgb(120, Sx.Accent), tag: "section"), 1.5f);
        _guidePen = new Pen(Css.CssSkin.Color(Css.CssDom.SnapGuide, "color", Color.FromArgb(190, 255, 120, 200)), 1f) { DashStyle = DashStyle.Dash };
        _dotBrush = new SolidBrush(gridColor);
        Color marqueeFill = Css.CssSkin.Color(Css.CssDom.Canvas, "selection-background", Color.FromArgb(55, Sx.Accent));
        _selectionBrush = new SolidBrush(marqueeFill);
        _minimapWinBrush = new SolidBrush(Css.CssSkin.Color(Css.CssDom.Minimap, "color", Color.FromArgb(185, Sx.Accent)));
        // Панели холста берут цвета из токенов темы, а не из зашитых значений.
        _hudBg = new SolidBrush(Css.CssSkin.Color(Css.CssDom.Hud, "background", Color.FromArgb(190, Sx.SidebarDark)));
        _hudFg = new SolidBrush(Css.CssSkin.Color(Css.CssDom.Hud, "color", Color.FromArgb(230, Sx.TextPrimary)));
        _minimapBg = new SolidBrush(Css.CssSkin.Color(Css.CssDom.Minimap, "background", Color.FromArgb(170, Sx.SidebarDark)));
        _zoneTitle = new SolidBrush(Css.CssSkin.Color(Css.CssDom.ZoneTitle, "background", Color.FromArgb(38, Sx.TextPrimary)));
        _widgetBg = new SolidBrush(Css.CssSkin.Color(Css.CssDom.Widget, "background", Color.FromArgb(200, Sx.CardDark)));
        BackColor = Css.CssSkin.Color(canvas, "background", ThemeColor("canvas-bg", _settings.BgColor), tag: "canvas");
    }

    /// Плоский токен темы (то, что раньше было «мёртвым»): цвет по имени, иначе значение из настроек.
    private static Color ThemeColor(string token, Color fallback)
    {
        var values = CssTheme.Current;
        if (!values.RawVariables.TryGetValue(token, out var raw) || string.IsNullOrWhiteSpace(raw)) return fallback;
        var resolver = new Css.CssValueResolver(values.RawVariables, new System.Collections.Generic.List<Css.CssDiagnostic>(),
            new Css.CssPosition(values.Source, 1, 1));
        return resolver.TryColor(raw, out var color) ? color : fallback;
    }

    /// Плоский числовой токен темы по имени.
    private static double ThemeNumber(string token, double fallback)
    {
        var values = CssTheme.Current;
        if (!values.RawVariables.TryGetValue(token, out var raw) || string.IsNullOrWhiteSpace(raw)) return fallback;
        var resolver = new Css.CssValueResolver(values.RawVariables, new System.Collections.Generic.List<Css.CssDiagnostic>(),
            new Css.CssPosition(values.Source, 1, 1));
        return resolver.TryNumber(raw, out var number) ? number : fallback;
    }

    private void DisposeGraphics()
    {
        _gridPen?.Dispose(); _axisPen?.Dispose(); _focusPen?.Dispose(); _glowPen?.Dispose();
        _zonePen?.Dispose(); _guidePen?.Dispose();
        _dotBrush?.Dispose(); _selectionBrush?.Dispose(); _minimapWinBrush?.Dispose();
        _hudBg?.Dispose(); _hudFg?.Dispose(); _minimapBg?.Dispose(); _zoneTitle?.Dispose(); _widgetBg?.Dispose();
        _shadows?.Dispose();
        _path.Dispose();
        _wallpaper?.Dispose(); _wallpaperPrev?.Dispose();
        foreach (var ic in _fileIcons.Values) if (!ReferenceEquals(ic, SystemIcons.Application)) ic.Dispose();
        _fileIcons.Clear();
        foreach (var f in _fontCache.Values) f.Dispose();
        foreach (var f in _retiredFonts) f.Dispose();
        _fontCache.Clear();
        _retiredFonts.Clear();
    }

    /// Шрифты кэшируются. Раньше КАЖДЫЙ вызов (десятки за кадр) создавал новый Font — это дорого для GDI+.
    /// Размер округляется до 0,5 px, иначе при плавном зуме каждый кадр давал бы новый ключ.
    private Font UiFont(float px, FontStyle style = FontStyle.Regular)
    {
        int key = (int)MathF.Round(Math.Max(6f, px) * 2f);
        if (_fontCache.TryGetValue((key, style), out var cached)) return cached;

        if (_fontCache.Count >= 192)
        {
            // Старые шрифты удаляем с задержкой в одну «партию»: так никогда не освобождается шрифт,
            // который ещё используется в текущем кадре.
            foreach (var old in _retiredFonts) old.Dispose();
            _retiredFonts = _fontCache.Values.ToList();
            _fontCache.Clear();
        }

        // Семейство шрифта холста берётся из токена --font-family: раньше «Segoe UI» было зашито.
        var f = new Font(Sx.FontFamily, key / 2f, style, GraphicsUnit.Pixel);
        _fontCache[(key, style)] = f;
        return f;
    }

    private void DrawShadow(Graphics g, Rectangle r, int radius, int spread, int alpha)
        => _shadows.DrawShadow(g, r, radius, spread, alpha);

    // ═══════════════════════════════════════════════════════════
    //  Иконки файлов (через SHGetFileInfo, без своего метода в NativeMethods)
    // ═══════════════════════════════════════════════════════════

    private static Icon? GetShellIcon(string path)
    {
        try
        {
            var shfi = new NativeMethods.SHFILEINFO();
            uint flags = NativeMethods.SHGFI_ICON;   // большая иконка 32px (маленькая 16px растягивалась до 48px и мылилась)
            bool isDir = Directory.Exists(path);
            if (isDir) flags |= NativeMethods.SHGFI_USEFILEATTRIBUTES;
            IntPtr res = NativeMethods.SHGetFileInfo(path, isDir ? 0x10u : 0u, ref shfi,
                (uint)Marshal.SizeOf<NativeMethods.SHFILEINFO>(), flags);
            if (res == IntPtr.Zero || shfi.hIcon == IntPtr.Zero) return null;
            try { return (Icon)Icon.FromHandle(shfi.hIcon).Clone(); }
            finally { NativeMethods.DestroyIcon(shfi.hIcon); }
        }
        catch { return null; }
    }

    // ═══════════════════════════════════════════════════════════
    //  Кадр
    // ═══════════════════════════════════════════════════════════

    protected override void OnPaint(PaintEventArgs e)
    {
        try { PaintCanvas(e.Graphics); }
        catch (Exception ex)
        {
            // Исключение при отрисовке не должно превращать холст в красный крест или засыпать лог.
            LogFrameError("OnPaint", ex);
        }
        _painted = true;
        // ЕДИНСТВЕННЫЙ писатель DWM-превью: живая камера формы в том же сообщении, что и GDI-хром.
        // RenderLoop/FlushNow больше не пишут в DWM — раньше два источника (кэш WindowManager и
        // живая камера) по очереди давали разные rcDestination: дрожь и отставание превью.
        _wm?.SyncThumbnailsToCamera("paint", _zoom, _pan, camera: "live");
        if (_anim.Busy) KickAnimation();
    }

    private void PaintCanvas(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        _anim.BeginFrame();

        DrawWallpaper(g);
        if (_settings.ShowGrid) DrawGrid(g);
        foreach (var z in _settings.Zones) DrawZone(g, z);
        DrawConnections(g);
        DrawStrokes(g);
        foreach (var w in _settings.Widgets) DrawWidget(g, w);
        foreach (var f in _settings.DroppedFiles) DrawFile(g, f);
        DrawWindows(g);
        DrawSnapGuides(g);
        if (_settings.ShowMinimap) DrawMinimap(g);
        if (_settings.ShowHUD) DrawHud(g);
        if (_drag == DragMode.Marquee) DrawMarquee(g);
        DrawEmptyHint(g);
        DrawPaintLayer(g);
    }

    private void DrawMarquee(Graphics g)
    {
        int radius = Css.CssSkin.Int(Css.CssDom.Canvas, "selection-radius", 6);
        using var path = ModKit.Round(_marquee, radius);
        g.FillPath(_selectionBrush, path);
        g.DrawPath(_focusPen, path);
    }

    private void DrawWallpaper(Graphics g)
    {
        // Картинка из темы (--wallpaper-image: url("data:...")) важнее пользовательских обоев.
        if (CssTheme.Current.Images.Count > 0 && CssWallpaperImage() is { } themed)
        {
            g.DrawImage(themed, ClientRectangle);
            return;
        }
        if (_wallpaper == null)
        {
            using var b = new SolidBrush(Css.CssSkin.Color(Css.CssDom.Wallpaper, "background",
                Css.CssSkin.Color(Css.CssDom.Canvas, "background", _settings.BgColor, tag: "canvas"), tag: "div"));
            g.FillRectangle(b, ClientRectangle);
            return;
        }
        if (!_fading || _wallpaperPrev == null) { DrawBackdrop(g, _wallpaper); return; }

        DrawBackdrop(g, _wallpaperPrev);
        using var ia = new ImageAttributes();
        ia.SetColorMatrix(new ColorMatrix { Matrix33 = Math.Clamp(_fade, 0f, 1f) });
        g.DrawImage(_wallpaper, ClientRectangle, 0, 0, _wallpaper.Width, _wallpaper.Height, GraphicsUnit.Pixel, ia);
    }

    private Image? _themedWallpaper;
    private string _themedWallpaperKey = "";

    /// Обои, собранные темой: --wallpaper-image: url("data:..."). Кэшируются по ключу.
    private Image? CssWallpaperImage()
    {
        string? raw = Css.CssSkin.Text(Css.CssDom.Wallpaper, "background-image", tag: "div")
                      ?? Css.CssSkin.Text(Css.CssDom.Wallpaper, "background-image");
        if (string.IsNullOrWhiteSpace(raw)) return null;
        if (string.Equals(raw, _themedWallpaperKey, StringComparison.Ordinal) && _themedWallpaper is not null)
            return _themedWallpaper;

        _themedWallpaperKey = raw;
        _themedWallpaper?.Dispose();
        _themedWallpaper = null;
        try
        {
            int open = raw.IndexOf("url(", StringComparison.OrdinalIgnoreCase);
            if (open < 0) return null;
            string uri = raw[(open + 4)..].Trim().Trim(')', '"', '\'').Trim();
            if (CssTheme.Current.Images.TryGetValue(uri, out var bytes))
            {
                using var ms = new MemoryStream(bytes);
                _themedWallpaper = Image.FromStream(ms);
            }
        }
        catch (Exception ex) { Logger.Error("CssWallpaperImage", ex); }
        return _themedWallpaper;
    }

    /// Обои уже подогнаны под размер окна, поэтому рисуем пиксель-в-пиксель:
    /// без бикубики (дорого на весь экран каждый кадр) и без пересчёта по DPI.
    private void DrawBackdrop(Graphics g, Bitmap bmp)
    {
        var old = g.InterpolationMode;
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.DrawImage(bmp, ClientRectangle, 0, 0, bmp.Width, bmp.Height, GraphicsUnit.Pixel);
        g.InterpolationMode = old;
    }

    private void DrawGrid(Graphics g)
    {
        float step = _settings.GridSize * _zoom;
        if (step < 8) return;
        var v = ViewWorld;
        float sx = MathF.Floor(v.Left / _settings.GridSize) * _settings.GridSize;
        float sy = MathF.Floor(v.Top / _settings.GridSize) * _settings.GridSize;

        // Слишком мелкая точечная сетка = сотни тысяч FillRectangle за кадр — просто не рисуем её.
        bool tooDense = (v.Width / _settings.GridSize + 1) * (v.Height / _settings.GridSize + 1) > 30000;

        if (_settings.DotGrid && tooDense) { }
        else if (_settings.DotGrid)
        {
            for (float x = sx; x <= v.Right; x += _settings.GridSize)
                for (float y = sy; y <= v.Bottom; y += _settings.GridSize)
                    g.FillRectangle(_dotBrush, x * _zoom + _pan.X - 1, y * _zoom + _pan.Y - 1, 2, 2);
        }
        else
        {
            for (float x = sx; x <= v.Right; x += _settings.GridSize)
            { float p = x * _zoom + _pan.X; g.DrawLine(_gridPen, p, 0, p, ClientSize.Height); }
            for (float y = sy; y <= v.Bottom; y += _settings.GridSize)
            { float p = y * _zoom + _pan.Y; g.DrawLine(_gridPen, 0, p, ClientSize.Width, p); }
        }

        if (_pan.X >= 0 && _pan.X <= ClientSize.Width) g.DrawLine(_axisPen, _pan.X, 0, _pan.X, ClientSize.Height);
        if (_pan.Y >= 0 && _pan.Y <= ClientSize.Height) g.DrawLine(_axisPen, 0, _pan.Y, ClientSize.Width, _pan.Y);
    }

    private void DrawZone(Graphics g, WorkspaceZone z)
    {
        var r = Rectangle.Round(ToScreen(new RectangleF(z.X, z.Y, z.W, z.H)));
        if (!r.IntersectsWith(ClientRectangle)) return;

        float radius = Math.Max(5f, 14f * Math.Clamp(_zoom, 0.5f, 2f));
        using var path = ModKit.Round(r, radius);
        using (var fill = new SolidBrush(Color.FromArgb(Math.Min(60, (int)z.Color.A), z.Color))) g.FillPath(fill, path);

        // Заголовок зоны обрезается по скруглённому контуру.
        int strip = Math.Max(18, (int)(40 * _zoom));
        var state = g.Save();
        g.SetClip(path, CombineMode.Intersect);
        g.FillRectangle(_zoneTitle, new Rectangle(r.X, r.Y, r.Width, strip));
        g.Restore(state);

        g.DrawPath(_zonePen, path);

        using var tb = new SolidBrush(z.TextColor);
        g.DrawString(z.Name, UiFont(Math.Max(8f, z.FontSize * _zoom), z.FontBold ? FontStyle.Bold : FontStyle.Regular), tb,
            new Rectangle(r.X + (int)(radius * 0.5f), r.Y, Math.Max(10, r.Width - (int)radius), strip), FmtLeft);

        if (ReferenceEquals(_hover, z)) DrawGrip(g, r);
    }

    private void DrawConnections(Graphics g)
    {
        if (_settings.Connections.Count == 0 || _wm == null) return;
        if (_entryCacheDirty)
        {
            _entryByTitle.Clear();
            foreach (var e in _wm.GetEntries()) _entryByTitle[e.Title] = e;
            _entryCacheDirty = false;
        }
        foreach (var c in _settings.Connections)
        {
            if (!_entryByTitle.TryGetValue(c.SourceTitle, out var a) || !_entryByTitle.TryGetValue(c.TargetTitle, out var b)) continue;
            var ra = ToScreen(a.WorldRect); var rb = ToScreen(b.WorldRect);
            var p1 = new PointF(ra.X + ra.Width / 2, ra.Y + ra.Height / 2);
            var p2 = new PointF(rb.X + rb.Width / 2, rb.Y + rb.Height / 2);
            float mx = (p1.X + p2.X) / 2;
            using var pen = new Pen(c.Color, Math.Max(1.5f, 2.5f * _zoom)) { DashStyle = DashStyle.Dash };
            g.DrawBezier(pen, p1, new PointF(mx, p1.Y), new PointF(mx, p2.Y), p2);
        }
    }

    private void DrawStrokes(Graphics g)
    {
        foreach (var s in _settings.Strokes) DrawStroke(g, s);
        if (_stroke != null) DrawStroke(g, _stroke);
    }

    private PointF Sp(PointF world) => new(world.X * _zoom + _pan.X, world.Y * _zoom + _pan.Y);

    private void DrawStroke(Graphics g, StrokeData s)
    {
        if (s.Points.Count == 0) return;

        // Невидимые штрихи пропускаем.
        var b = s.GetBounds();
        float pad = s.Thickness * 2f + 14f;
        var sr = ToScreen(new RectangleF(b.X - pad, b.Y - pad, b.Width + pad * 2, b.Height + pad * 2));
        if (!sr.IntersectsWith(ClientRectangle)) return;

        float th = Math.Max(1f, s.Thickness * _zoom);
        if (s.Kind is StrokeKind.Pen or StrokeKind.Highlighter) DrawFreehand(g, s, th);
        else DrawShape(g, s, th);
    }

    private void DrawFreehand(Graphics g, StrokeData s, float th)
    {
        int n = s.Points.Count;
        bool marker = s.Kind == StrokeKind.Highlighter;
        var b = s.GetBounds();

        // Точка (клик без движения) — рисуем кружком, иначе линия нулевой длины не видна.
        if (n == 1 || (b.Width < 0.01f && b.Height < 0.01f))
        {
            var p = Sp(s.Points[0]);
            using var dot = new SolidBrush(s.Color);
            g.FillEllipse(dot, p.X - th / 2f, p.Y - th / 2f, th, th);
            return;
        }

        var pts = new PointF[n];
        for (int i = 0; i < n; i++) pts[i] = Sp(s.Points[i]);

        if (s.Fill && n >= 3)
        {
            using var fb = new SolidBrush(Color.FromArgb(s.FillColorArgb));
            g.FillPolygon(fb, pts);
        }

        using var pen = new Pen(s.Color, th)
        {
            StartCap = marker ? LineCap.Square : LineCap.Round,
            EndCap = marker ? LineCap.Square : LineCap.Round,
            LineJoin = LineJoin.Round
        };

        // Кривая сглаживает «ступеньки» рукописного штриха; для очень длинных штрихов — обычные отрезки (быстрее).
        if (n <= 2 || n > 700 || marker) g.DrawLines(pen, pts);
        else g.DrawCurve(pen, pts, 0.35f);
    }

    private void DrawShape(Graphics g, StrokeData s, float th)
    {
        if (s.Points.Count < 2) return;
        var a = Sp(s.Points[0]);
        var c = Sp(s.Points[^1]);
        var rect = RectangleF.FromLTRB(Math.Min(a.X, c.X), Math.Min(a.Y, c.Y), Math.Max(a.X, c.X), Math.Max(a.Y, c.Y));

        using var pen = new Pen(s.Color, th) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var fillBrush = new SolidBrush(Color.FromArgb(s.FillColorArgb));

        switch (s.Kind)
        {
            case StrokeKind.Line:
                g.DrawLine(pen, a, c);
                break;

            case StrokeKind.Arrow:
            {
                float dx = c.X - a.X, dy = c.Y - a.Y;
                float len = MathF.Sqrt(dx * dx + dy * dy);
                if (len < 1f) break;
                float head = Math.Min(Math.Max(12f * _zoom, th * 3.4f), len * 0.7f);
                float ux = dx / len, uy = dy / len;
                var baseP = new PointF(c.X - ux * head * 0.8f, c.Y - uy * head * 0.8f);
                g.DrawLine(pen, a, baseP);
                var left = new PointF(c.X - ux * head - uy * head * 0.5f, c.Y - uy * head + ux * head * 0.5f);
                var right = new PointF(c.X - ux * head + uy * head * 0.5f, c.Y - uy * head - ux * head * 0.5f);
                using var hb = new SolidBrush(s.Color);
                g.FillPolygon(hb, new[] { c, left, right });
                break;
            }

            case StrokeKind.Rect:
                if (rect.Width < 0.5f && rect.Height < 0.5f) break;
                if (s.Fill) g.FillRectangle(fillBrush, rect.X, rect.Y, rect.Width, rect.Height);
                g.DrawRectangle(pen, rect.X, rect.Y, rect.Width, rect.Height);
                break;

            case StrokeKind.RoundRect:
            {
                if (rect.Width < 0.5f && rect.Height < 0.5f) break;
                using var path = ModKit.Round(rect, Math.Max(3f, Math.Min(rect.Width, rect.Height) * 0.22f));
                if (s.Fill) g.FillPath(fillBrush, path);
                g.DrawPath(pen, path);
                break;
            }

            case StrokeKind.Ellipse:
                if (rect.Width < 0.5f && rect.Height < 0.5f) break;
                if (s.Fill) g.FillEllipse(fillBrush, rect);
                g.DrawEllipse(pen, rect);
                break;
        }
    }

    // ═══════════════════════════════════════════════════════════
    //  Виджеты
    // ═══════════════════════════════════════════════════════════

    private void DrawWidget(Graphics g, WidgetData w)
    {
        var r = Rectangle.Round(ToScreen(new RectangleF(w.X, w.Y, w.W, w.H)));
        if (!r.IntersectsWith(ClientRectangle)) return;

        string classes = Css.CssDom.Widget + " " + Css.CssDom.WidgetBody;
        var state = ReferenceEquals(_hover, w) ? Css.CssState.Hover : Css.CssState.None;

        // Анимация появления: лёгкое «всплытие» с небольшим перелётом.
        float pop = 1f;
        if (w.BornTick != 0)
        {
            float t = (Environment.TickCount64 - w.BornTick) / Math.Clamp(Sx.TransitionDurationMs * 2f, 80f, 3000f);
            if (t >= 1f) w.BornTick = 0;
            else { pop = Ease.OutBack(t); _anim.Keep(); }
        }

        var state0 = g.Save();
        try
        {
            if (pop < 0.999f || pop > 1.001f)
            {
                float k = 0.80f + 0.20f * pop;
                float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f;
                g.TranslateTransform(cx, cy);
                g.ScaleTransform(k, k);
                g.TranslateTransform(-cx, -cy);
            }

            int radius = Css.CssSkin.Int(classes, "border-radius",
                Math.Max(2, (int)(_settings.WidgetCornerRadius * Math.Clamp(_zoom, 0.4f, 6f))), state);
            if (w.ShowShadow && _settings.ShowWidgetShadow)
                DrawShadow(g, r, radius, Math.Max(3, (int)(8 * _zoom)), (int)(100 * Math.Clamp(pop, 0f, 1f)));

            if (w.CachedMod != null)
            {
                var inner = g.Save();
                try { w.CachedMod.Draw(g, w, r, _zoom); }
                catch (Exception ex)
                {
                    g.Restore(inner);
                    Logger.Error("Mod.Draw " + w.ModId, ex);
                    DrawWidgetError(g, r, w.ModId);
                }
                finally { g.Restore(inner); }
            }
            else DrawWidgetPlaceholder(g, r, w);

            if (_multi.Contains(w))
            {
                using var path = ModKit.Round(RectangleF.Inflate(r, 1.5f, 1.5f), radius + 1.5f);
                g.DrawPath(_focusPen, path);
            }
            if (_multi.Contains(w) || ReferenceEquals(_hover, w)) DrawGrip(g, r);
        }
        finally { g.Restore(state0); }
    }

    private void DrawWidgetPlaceholder(Graphics g, Rectangle r, WidgetData w)
    {
        int radius = Math.Max(6, (int)(10 * Math.Clamp(_zoom, 0.5f, 2f)));
        DrawShadow(g, r, radius, 6, 80);
        _shadows.DrawPanel(g, r, radius, Color.FromArgb(205, 38, 38, 46), Color.FromArgb(70, 255, 255, 255));

        float tile = Math.Clamp(r.Height * 0.30f, 14f, 64f);
        UiIcons.Monogram(g, new RectangleF(r.X + (r.Width - tile) / 2f, r.Y + r.Height * 0.12f, tile, tile),
            string.IsNullOrEmpty(w.ModId) ? "?" : w.ModId.Split('.').Last(), Sx.Accent, UiFont(Math.Max(10f, tile * 0.5f), FontStyle.Bold), Sx.TextPrimary);

        using var muted = new SolidBrush(Sx.TextMuted);
        g.DrawString(w.LoadError ?? Lang.Get("CompileError"), UiFont(Math.Max(7f, r.Height * 0.12f)), muted,
            new RectangleF(r.X + 4, r.Y + r.Height * 0.52f, r.Width - 8, r.Height * 0.22f), FmtCenter);
        g.DrawString(string.IsNullOrEmpty(w.ModId) ? "mod" : w.ModId, UiFont(Math.Max(7f, r.Height * 0.11f)), muted,
            new RectangleF(r.X + 4, r.Y + r.Height * 0.74f, r.Width - 8, r.Height * 0.2f), FmtCenter);
    }

    private void DrawWidgetError(Graphics g, Rectangle r, string text)
    {
        _shadows.DrawPanel(g, r, 10, Color.FromArgb(210, 95, 26, 26), Color.FromArgb(80, 255, 255, 255));
        using var fg = new SolidBrush(Color.White);
        g.DrawString(text, UiFont(Math.Max(8f, 11 * _zoom), FontStyle.Bold), fg, r, FmtCenter);
    }

    private void DrawFile(Graphics g, DroppedFile f)
    {
        var r = ToScreen(new RectangleF(f.X, f.Y, 64, 64));
        if (!r.IntersectsWith(ClientRectangle)) return;

        if (_multi.Contains(f))
        {
            using var path = ModKit.Round(new RectangleF(r.X - 5, r.Y - 5, r.Width + 10, r.Height + 10), Math.Max(6f, 12f * _zoom));
            g.FillPath(_selectionBrush, path);
            g.DrawPath(_focusPen, path);
        }

        string ext = IconKey(f.Path);
        if (!_fileIcons.TryGetValue(ext, out var icon))
        {
            icon = GetShellIcon(f.Path) ?? SystemIcons.Application;
            if (_fileIcons.Count > 128)
                foreach (var k in _fileIcons.Keys.Take(64).ToList())
                { if (!ReferenceEquals(_fileIcons[k], SystemIcons.Application)) _fileIcons[k].Dispose(); _fileIcons.Remove(k); }
            _fileIcons[ext] = icon;
        }

        g.DrawIcon(icon, Rectangle.Round(new RectangleF(r.X + 8 * _zoom, r.Y, 48 * _zoom, 48 * _zoom)));
        if (_settings.ShowFileLabels && _zoom > 0.35f)
        {
            Color labelColor = Css.CssSkin.Color("file-label", "color", Color.FromArgb(228, 236, 236, 242));
            using var tb = new SolidBrush(labelColor);
            g.DrawString(Path.GetFileName(f.Path), UiFont(Math.Max(7f, 10 * _zoom)), tb,
                new RectangleF(r.X - 16 * _zoom, r.Y + 48 * _zoom, 96 * _zoom, 18 * _zoom), FmtCenter);
        }
    }

    /// Иконки кэшируются по расширению, но у .exe/.lnk/.ico/.url/папок иконка своя у каждого файла —
    /// раньше все .exe показывали иконку первого найденного.
    private static string IconKey(string path)
    {
        string ext = Path.GetExtension(path).ToLowerInvariant();
        return ext is "" or ".exe" or ".lnk" or ".ico" or ".url" or ".msi" or ".scr" ? path.ToLowerInvariant() : ext;
    }

    private void DrawSnapGuides(Graphics g)
    {
        foreach (var (a, b) in _snapGuides)
        {
            var pa = new PointF(a.X * _zoom + _pan.X, a.Y * _zoom + _pan.Y);
            var pb = new PointF(b.X * _zoom + _pan.X, b.Y * _zoom + _pan.Y);
            g.DrawLine(_guidePen, pa, pb);
        }
    }

    private void DrawGrip(Graphics g, Rectangle r)
    {
        int s = Math.Max(10, (int)(ResizeGrip * 1.3f * Math.Clamp(_zoom, 0.6f, 2f)));
        DrawGripMark(g, new Rectangle(r.Right - s, r.Bottom - s, s, s), 1f, Math.Clamp(_zoom, 0.6f, 2f));
    }

    // ═══════════════════════════════════════════════════════════
    //  Миникарта / HUD / подсказки
    // ═══════════════════════════════════════════════════════════

    /// Всё, что нарисовано на холсте, зависит от зума: миникарта и HUD раньше были «прибиты» к экрану
    /// и при отдалении казались огромными. Теперь они масштабируются вместе с содержимым.
    private float UiScale => Math.Clamp(_zoom, 0.55f, 1.6f);

    private Rectangle MinimapRect
    {
        get
        {
            float s = UiScale;
            int w = (int)Math.Round(180 * s), h = (int)Math.Round(120 * s);
            int pad = (int)Math.Round(20 * s);
            return new Rectangle(ClientSize.Width - w - pad, ClientSize.Height - h - pad, w, h);
        }
    }

    private void DrawMinimap(Graphics g)
    {
        var mr = MinimapRect;
        int radius = Css.CssSkin.Int(Css.CssDom.Minimap, "border-radius", 12);
        DrawHelper.RoundRectInto(_path, mr, radius);
        g.FillPath(_minimapBg, _path);
        Color borderColor = Css.CssSkin.Color(Css.CssDom.Minimap, "border-color", Color.FromArgb(55, 255, 255, 255));
        using (var border = new Pen(borderColor)) g.DrawPath(border, _path);

        var b = ContentBounds();
        var v = ViewWorld;
        if (b.IsEmpty) b = v;
        else b = RectangleF.Union(b, v);
        if (b.Width <= 0 || b.Height <= 0) return;

        float inset = 6 * UiScale;
        float sc = Math.Min((mr.Width - inset * 2) / b.Width, (mr.Height - inset * 2) / b.Height);
        PointF Map(PointF p) => new(mr.X + inset + (p.X - b.X) * sc, mr.Y + inset + (p.Y - b.Y) * sc);

        if (_wm != null)
            foreach (var e in _wm.GetEntries())
            {
                if (!e.Shown) continue;
                var p = Map(e.WorldRect.Location);
                ModKit.FillRound(g, _minimapWinBrush, new RectangleF(p.X, p.Y, Math.Max(3, e.WorldRect.Width * sc), Math.Max(3, e.WorldRect.Height * sc)), 2f);
            }

        using (var wb = new SolidBrush(Css.CssSkin.Color(Css.CssDom.Minimap, "color-widget", Color.FromArgb(170, 255, 200, 80))))
            foreach (var w in _settings.Widgets)
            { var p = Map(new PointF(w.X, w.Y)); ModKit.FillRound(g, wb, new RectangleF(p.X, p.Y, Math.Max(3, w.W * sc), Math.Max(3, w.H * sc)), 2f); }

        var vp = Map(v.Location);
        using var pen = new Pen(Css.CssSkin.Color(Css.CssDom.MinimapViewport, "border-color", Color.FromArgb(225, 255, 255, 255)), 1.5f);
        int vpRadius = Css.CssSkin.Int(Css.CssDom.MinimapViewport, "border-radius", 3);
        ModKit.DrawRound(g, pen, new RectangleF(vp.X, vp.Y, Math.Max(6, v.Width * sc), Math.Max(6, v.Height * sc)), vpRadius);
    }

    private void NavigateMinimap(Point screen)
    {
        var mr = MinimapRect;
        var b = ContentBounds();
        var v = ViewWorld;
        b = b.IsEmpty ? v : RectangleF.Union(b, v);
        if (b.Width <= 0 || b.Height <= 0) return;

        float inset = 6 * UiScale;
        float sc = Math.Min((mr.Width - inset * 2) / b.Width, (mr.Height - inset * 2) / b.Height);
        float wx = b.X + (screen.X - mr.X - inset) / sc;
        float wy = b.Y + (screen.Y - mr.Y - inset) / sc;
        _targetPan = new PointF(ClientSize.Width / 2f - wx * _targetZoom, ClientSize.Height / 2f - wy * _targetZoom);
        KickAnimation();
        ScheduleSave();
    }

    private void DrawHud(Graphics g)
    {
        string text = $"{_zoom * 100:0}%   ·   {_wm?.Count ?? 0} {Lang.Get("WindowsCount")}   ·   {_settings.Widgets.Count} {Lang.Tr("виджетов", "widgets")}"
                    + (_multi.Count > 0 ? $"   ·   {Lang.Tr("выбрано", "selected")} {_multi.Count}" : "");
        var font = UiFont(11 * UiScale);
        var size = g.MeasureString(text, font);
        _hudRect = Rectangle.Round(new RectangleF(_settings.HudX + _hudDragOffset.X,
                                                  ClientSize.Height + _settings.HudY + _hudDragOffset.Y,
                                                  size.Width + 20 * UiScale, 28 * UiScale));
        DrawHelper.RoundRectInto(_path, _hudRect, _hudRect.Height / 2);
        g.FillPath(_hudBg, _path);
        Color hudBorder = Css.CssSkin.Color(Css.CssDom.Hud, "border-color", Color.FromArgb(45, Sx.Accent));
        using (var border = new Pen(hudBorder)) g.DrawPath(border, _path);
        g.DrawString(text, font, _hudFg, new RectangleF(_hudRect.X + 10, _hudRect.Y, _hudRect.Width - 10, _hudRect.Height), FmtLeft);
    }

    private void DrawEmptyHint(Graphics g)
    {
        if ((_wm?.Count ?? 0) > 0 || _settings.Widgets.Count > 0 || _settings.Zones.Count > 0
            || _settings.DroppedFiles.Count > 0 || _settings.Strokes.Count > 0) return;

        // Подсказка пустого холста тоже оформляется темой: .empty-hint + .empty-hint-title.
        Color hintColor = Css.CssSkin.Color("empty-hint", "color", Color.FromArgb(85, Sx.TextPrimary));
        using var muted = new SolidBrush(hintColor);
        Color titleColor = Css.CssSkin.Color("empty-hint empty-hint-title", "color", hintColor);
        using var titleBrush = new SolidBrush(titleColor);
        float s = UiScale;
        float titleSize = (float)Css.CssSkin.Number("empty-hint empty-hint-title", "font-size", 26 * s);
        float bodySize = (float)Css.CssSkin.Number("empty-hint", "font-size", 13 * s);
        g.DrawString(Lang.Get("EmptyDesktop"), UiFont(titleSize, FontStyle.Bold), titleBrush,
            new RectangleF(0, ClientSize.Height / 2f - 42 * s, ClientSize.Width, 40 * s), FmtCenter);
        g.DrawString(Lang.Get("DragFilesHint"), UiFont(bodySize), muted,
            new RectangleF(0, ClientSize.Height / 2f + 6 * s, ClientSize.Width, 26 * s), FmtCenter);
    }
}
