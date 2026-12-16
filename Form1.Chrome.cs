using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace EndlessDesktop;

/// «Обвязка» окон на холсте: тень, рамка, плашка с названием и кнопки.
/// Размеры берутся из ОДНОГО места (ChromeOf) и для отрисовки, и для попадания мышью — раньше они
/// считались по-разному, и кнопки над окном нельзя было нажать. Всё масштабируется вместе с зумом.
public partial class Form1
{
    private enum EntryPart { None, Body, Plate, Close, Open, Pin, Grip }

    private readonly struct ChromeRects
    {
        public ChromeRects(Rectangle frame, Rectangle plate, Rectangle close, Rectangle open, Rectangle pin, Rectangle grip, float scale)
        {
            Frame = frame; Plate = plate; Close = close; Open = open; Pin = pin; Grip = grip; Scale = scale;
        }

        public Rectangle Frame { get; }
        public Rectangle Plate { get; }
        public Rectangle Close { get; }
        public Rectangle Open { get; }
        public Rectangle Pin { get; }
        public Rectangle Grip { get; }
        public float Scale { get; }
    }

    /// Масштаб кнопок, плашки и теней. Следует за зумом без верхнего предела,
    /// снизу ограничен только «чтобы элементы оставались видимыми».
    private float ChromeScale => Math.Max(0.4f, _zoom);

    /// Кнопки доступны ВСЕГДА: раньше при мелком масштабе они исчезали и не нажимались,
    /// из-за чего окно нельзя было ни закрыть, ни свернуть с плашки.
    private bool ChromeActive => true;

    private ChromeRects ChromeOf(WindowManager.Entry e)
    {
        var frame = WindowManager.ScreenRect(e, _zoom, _pan);
        float s = ChromeScale;

        int th = Math.Max(16, (int)Math.Round(_settings.TitleBarHeight * s));
        int gap = Math.Max(3, (int)Math.Round(5 * s));
        var plate = new Rectangle(frame.X, frame.Y - th - gap, frame.Width, th);

        int pad = Math.Max(2, (int)Math.Round(4 * s));
        int bs = Math.Max(12, th - pad * 2);
        // Кнопки больше не выходят за пределы плашки: при мелком масштабе правое поле обрезало
        // «Закрыть», и по ней нельзя было попасть.
        int margin = Math.Max(pad, (int)Math.Round(8 * s));
        int x = Math.Max(plate.X + pad, plate.Right - margin - bs);
        int y = plate.Y + (th - bs) / 2;
        var close = new Rectangle(x, y, bs, bs);
        x -= bs + pad;
        var open = new Rectangle(Math.Max(plate.X + pad, x), y, bs, bs);
        x -= bs + pad;
        var pin = new Rectangle(Math.Max(plate.X + pad, x), y, bs, bs);

        int gs = Math.Max(14, (int)Math.Round(ResizeGrip * 1.6f * s));
        var grip = new Rectangle(frame.Right - gs, frame.Bottom - gs, gs, gs);
        return new ChromeRects(frame, plate, close, open, pin, grip, s);
    }

    private bool PlateShown(WindowManager.Entry e) => _settings.ShowWindowTitleBar || ReferenceEquals(_hover, e);

    /// Мостик между рамкой окна и плашкой: плашка висит НАД окном с зазором, и курсор, проходя через
    /// этот зазор, терял наведение — плашка гасла, кнопки «Закрыть/Свернуть» становились недостижимы.
    private static Rectangle PlateBridge(ChromeRects c)
        => new(c.Plate.X, c.Frame.Y - 2, c.Plate.Width, Math.Max(2, c.Plate.Height + 4));

    /// Что находится под курсором среди окон холста (закреплённые — выше остальных).
    private (WindowManager.Entry? Entry, EntryPart Part) HitWindow(Point p)
    {
        if (_wm == null) return (null, EntryPart.None);
        var list = _wm.GetEntries();
        for (int pass = 0; pass < 2; pass++)
        {
            bool pinned = pass == 0;
            for (int i = list.Count - 1; i >= 0; i--)
            {
                var e = list[i];
                if (!e.Shown || e.IsPinned != pinned) continue;

                var c = ChromeOf(e);
                // Наведение на кнопки и плашку проверяем ВСЕГДА (а не только когда плашка уже видна):
                // иначе, как только она погасла, попасть в неё курсором было нельзя.
                if (ChromeActive)
                {
                    if (c.Close.Contains(p)) return (e, EntryPart.Close);
                    if (c.Open.Contains(p)) return (e, EntryPart.Open);
                    if (c.Pin.Contains(p)) return (e, EntryPart.Pin);
                }
                if (c.Plate.Contains(p) || PlateBridge(c).Contains(p)) return (e, EntryPart.Plate);
                if (c.Frame.Contains(p)) return (e, c.Grip.Contains(p) ? EntryPart.Grip : EntryPart.Body);
            }
        }
        return (null, EntryPart.None);
    }

    // ═══════════════════════════════════════════════════════════
    //  Отрисовка
    // ═══════════════════════════════════════════════════════════

    private void DrawWindows(Graphics g)
    {
        if (_wm == null) return;
        long now = Environment.TickCount64;
        bool win11 = Environment.OSVersion.Version.Build >= 22000;   // у окон Windows 11 скруглённые углы

        foreach (var e in _wm.GetEntries())
        {
            if (!e.Shown) continue;   // свёрнутые окна — без тени, рамки и кнопок

            var c = ChromeOf(e);
            float s = c.Scale;
            var outer = Rectangle.Union(c.Frame, c.Plate);
            outer.Inflate(48, 48);
            if (!outer.IntersectsWith(ClientRectangle)) continue;

            bool sel = _multi.Contains(e);
            bool hov = ReferenceEquals(_hover, e) && !_drawMode;
            float hoverT = _anim.Step(e, hov, _frameDt, 16f);

            float appear = Ease.OutCubic((now - e.BornTick) / 280f);
            if (appear < 1f) _anim.Keep();

            float thumbScale = e.RealW > 0 ? c.Frame.Width / (float)e.RealW : 1f;
            int radius = win11 ? Math.Max(2, (int)Math.Round(8f * thumbScale)) : Math.Max(2, (int)Math.Round(4f * s));

            // Тень растёт и сжимается вместе с зумом и «усиливается» при наведении.
            int spread = Math.Max(5, (int)Math.Round((14 + 6 * hoverT) * s));
            DrawShadow(g, c.Frame, radius, spread, (int)((120 + 40 * hoverT) * appear));

            // Рамка снаружи превью (превью DWM рисуется поверх, поэтому рамка немного шире).
            float pw = (sel ? 2.4f : 1.2f) * Math.Clamp(s, 0.7f, 1.6f);
            var rf = RectangleF.Inflate(c.Frame, pw / 2f, pw / 2f);
            using (var path = ModKit.Round(rf, radius + pw / 2f))
            {
                if (sel)
                    using (var glow = new Pen(Color.FromArgb(70, Sx.Accent), pw * 3f)) g.DrawPath(glow, path);
                using var pen = new Pen(sel ? Sx.Accent : Color.FromArgb((int)((50 + 80 * hoverT) * appear), 255, 255, 255), pw);
                g.DrawPath(pen, path);
            }

            if (sel || hover(hoverT)) DrawGripMark(g, c.Grip, sel ? 1f : hoverT, s);

            // Выбранное окно показывает плашку всегда: иначе у «спрятанной» панели кнопки
            // закрыть/свернуть были недоступны, пока курсор не попадёт точно в плашку.
            if (!_settings.ShowWindowTitleBar && hoverT <= 0.01f && !sel) continue;
            DrawPlate(g, e, c, hoverT, appear, sel);
        }

        static bool hover(float t) => t > 0.01f;
    }

    private void DrawPlate(Graphics g, WindowManager.Entry e, ChromeRects c, float hoverT, float appear, bool selected = false)
    {
        float s = c.Scale;
        // Плашка выбранного окна видна всегда — кнопки должны быть доступны независимо от наведения.
        float pa = (_settings.ShowWindowTitleBar || selected ? 1f : hoverT) * appear;
        if (pa <= 0.01f) return;

        var plate = c.Plate;
        int pr = Math.Max(4, plate.Height / 2 - 1);   // «таблетка»: полностью скруглённые края
        _shadows.DrawPanel(g, plate, pr, Color.FromArgb((int)(222 * pa), 22, 22, 28), Color.FromArgb((int)(48 * pa), 255, 255, 255));

        int pad = Math.Max(3, (int)Math.Round(6 * s));
        // Место под кнопки резервируется всегда, когда плашка видна: иначе подпись
        // налезала на кнопки при невысоком hoverT.
        float btnAreaW = plate.Right - c.Pin.Left + pad;
        bool pinnedMark = e.IsPinned && hoverT < 0.5f && ChromeActive;
        if (pinnedMark) btnAreaW = Math.Max(btnAreaW, c.Pin.Width + pad);

        if ((_settings.ShowWindowTitleText || hoverT > 0.01f || selected) && plate.Width > 60)
        {
            using var fg = new SolidBrush(Color.FromArgb((int)(235 * pa), 236, 236, 242));
            var textRect = new RectangleF(plate.X + pr * 0.6f + pad, plate.Y,
                                          Math.Max(10f, plate.Width - btnAreaW - pr * 0.6f - pad * 2f), plate.Height);
            g.DrawString(e.Title, UiFont(Math.Max(7f, _settings.TitleFontSize * s)), fg, textRect, FmtLeft);
        }

        if (!ChromeActive) return;

        if (pinnedMark)
            UiIcons.Draw(g, UiIcon.PinFilled, new RectangleF(c.Close.X, c.Close.Y, c.Close.Width, c.Close.Height), Color.FromArgb((int)(235 * pa), Sx.Accent));

        // Кнопки видны при любой видимой плашке (hoverT > 0), а не только при заметном наведении.
        if (hoverT > 0f || selected)
        {
            float ba = Math.Max(hoverT, selected ? 1f : 0f) * appear;
            PlateButton(g, e, EntryPart.Pin, c.Pin, e.IsPinned ? UiIcon.PinFilled : UiIcon.Pin, ba, false, e.IsPinned);
            PlateButton(g, e, EntryPart.Open, c.Open, UiIcon.Expand, ba, false, false);
            PlateButton(g, e, EntryPart.Close, c.Close, UiIcon.Close, ba, true, false);
        }
    }

    private void PlateButton(Graphics g, WindowManager.Entry e, EntryPart part, Rectangle r, UiIcon icon, float alpha, bool danger, bool active)
    {
        bool over = ReferenceEquals(_hover, e) && _hoverPart == part;
        float t = _anim.Step((e, (int)part), over, _frameDt, 22f);

        // Кнопка слегка «вырастает» под курсором.
        float grow = 1f + 0.10f * t;
        var rr = RectangleF.Inflate(r, r.Width * (grow - 1f) / 2f, r.Height * (grow - 1f) / 2f);

        Color baseColor = danger ? Color.FromArgb(214, 70, 70) : (active ? Sx.Accent : Color.FromArgb(255, 255, 255));
        int fillA = (int)((danger ? 30 + 160 * t : (active ? 60 + 90 * t : 14 + 70 * t)) * alpha);
        using (var br = new SolidBrush(Color.FromArgb(Math.Clamp(fillA, 0, 255), baseColor)))
            ModKit.FillRound(g, br, rr, rr.Width * 0.32f);

        var iconColor = Color.FromArgb(Math.Clamp((int)(235 * alpha), 0, 255), active && !danger ? Color.White : Color.White);
        UiIcons.Draw(g, icon, rr, iconColor);
    }

    private void DrawGripMark(Graphics g, Rectangle grip, float alpha, float s)
    {
        if (alpha <= 0.01f) return;
        using var pen = new Pen(Color.FromArgb((int)(190 * alpha), Sx.Accent), Math.Max(1.5f, 1.8f * s)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        int m = Math.Max(3, grip.Width / 6);
        for (int i = 0; i < 3; i++)
        {
            int o = m + i * Math.Max(3, grip.Width / 4);
            if (o >= grip.Width - 2) break;
            g.DrawLine(pen, grip.Right - 2, grip.Bottom - o, grip.Right - o, grip.Bottom - 2);
        }
    }

    private bool IsAnimKeyAlive(object key)
    {
        if (_wm == null) return true;
        var entries = _wm.GetEntries();
        if (key is WindowManager.Entry en) return entries.Contains(en);
        if (key is ValueTuple<WindowManager.Entry, int> tup) return entries.Contains(tup.Item1);
        return true;
    }
}
