using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace EndlessDesktop;

internal static class DialogHelpers
{
    [DllImport("user32.dll")] private static extern bool ReleaseCapture();
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int value, int size);
    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33, DWMWCP_ROUND = 2;
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SystemParametersInfo(uint action, uint param, out int value, uint winIni);
    private const uint SPI_GETCLIENTAREAANIMATION = 0x1042;

    /// Системная настройка «уменьшить движение» (Windows «Анимация элементов управления»).
    /// Считывается при первом обращении; если настройка недоступна — анимации разрешены.
    private static bool? _reduceMotion;
    public static bool ReduceMotion
    {
        get
        {
            if (_reduceMotion is null)
            {
                bool reduce = false;
                try
                {
                    // SPI_GETCLIENTAREAANIMATION = «Анимация элементов управления» в параметрах Windows.
                    if (SystemParametersInfo(SPI_GETCLIENTAREAANIMATION, 0, out int animationsOn, 0))
                        reduce = animationsOn == 0;
                }
                catch { }
                _reduceMotion = reduce;
            }
            return _reduceMotion.Value;
        }
        set => _reduceMotion = value;
    }

    public static void ApplyRoundedCorners(Form form)
    {
        if (Environment.OSVersion.Version.Build >= 22000)
        {
            try { int pref = DWMWCP_ROUND; DwmSetWindowAttribute(form.Handle, DWMWA_WINDOW_CORNER_PREFERENCE, ref pref, sizeof(int)); } catch { }
            return;
        }
        int radius = Css.CssSkin.Int(Css.CssDom.Dialog, "border-radius", Math.Max(4, Sx.PlateRadius - 2), tag: "form");
        using var p = Sx.Round(new Rectangle(0, 0, form.Width, form.Height), radius);
        var old = form.Region;
        form.Region = new Region(p);
        old?.Dispose();
    }

    /// Появление диалога: плавное проявление и лёгкий подъём снизу.
    /// Длительность берётся из токена --transition-duration, а при системном «уменьшить движение» анимация выключается.
    public static void EnableFadeIn(Form form)
    {
        // Заодно подключаем CSS-состояния ко всем контролам диалога (включая созданные позже).
        Css.CssStateBinder.Track(form);
        if (ReduceMotion || Sx.TransitionDurationMs <= 0) { form.Opacity = 1; return; }
        form.Opacity = 0;

        const int lift = 14;
        float durationMs = Math.Clamp(Sx.TransitionDurationMs * 1.3f, 60f, 2000f);
        var clock = new System.Diagnostics.Stopwatch();
        var timer = new System.Windows.Forms.Timer { Interval = 10 };
        int targetTop = 0;

        timer.Tick += (s, e) =>
        {
            if (form.IsDisposed) { timer.Stop(); timer.Dispose(); return; }
            float t = Math.Min(1f, clock.ElapsedMilliseconds / durationMs);
            float k = Ease.OutCubic(t);
            form.Opacity = Math.Min(1.0, k);
            form.Top = targetTop + (int)Math.Round((1f - k) * lift);
            if (t >= 1f) { form.Opacity = 1; form.Top = targetTop; timer.Stop(); timer.Dispose(); }
        };
        form.FormClosed += (s, e) => { timer.Stop(); timer.Dispose(); };
        form.Shown += (s, e) =>
        {
            targetTop = form.Top;
            form.Top = targetTop + lift;
            clock.Restart();
            timer.Start();
        };
    }

    public static Panel CreateTitleBar(Form form, string title)
    {
        int barHeight = Math.Max(30, Sx.TitleHeight + 10);
        var bar = new Panel { Dock = DockStyle.Top, Height = barHeight, BackColor = Sx.SidebarDark };
        Css.CssStateBinder.Attach(bar, Css.CssDom.DialogTitlebar);
        bar.MouseDown += (s, e) => { if (e.Button == MouseButtons.Left) { ReleaseCapture(); SendMessage(form.Handle, 0xA1, (IntPtr)0x2, IntPtr.Zero); } };
        var lbl = new Label { Text = title ?? "", ForeColor = Sx.TextPrimary, Font = Sx.FontSubheader, BackColor = Sx.SidebarDark, Location = new Point(16, (barHeight - Sx.FontSubheader.Height) / 2), AutoSize = true };
        Css.CssStateBinder.Attach(lbl, Css.CssDom.DialogTitle);
        lbl.MouseDown += (s, e) => { if (e.Button == MouseButtons.Left) { ReleaseCapture(); SendMessage(form.Handle, 0xA1, (IntPtr)0x2, IntPtr.Zero); } };
        bar.Controls.Add(lbl);
        var close = new CloseButton { Location = new Point(bar.Width - 44, 3), Anchor = AnchorStyles.Top | AnchorStyles.Right };
        close.Click += (s, e) => { form.DialogResult = DialogResult.Cancel; form.Close(); };
        bar.Controls.Add(close);
        return bar;
    }

    public static Panel CreateFooter(Form form, Action onSave, Action onReset)
    {
        // Футер-полоса: кнопки 36px, вертикальный отступ ≥16px сверху и снизу.
        int height = Math.Max(68, Sx.SpacingLoose * 2 + 16);
        var footer = new Panel { Dock = DockStyle.Bottom, Height = height, BackColor = Sx.BgDark };
        Css.CssStateBinder.Attach(footer, Css.CssDom.DialogFooter);
        footer.Paint += (s, e) => { using var pen = new Pen(Sx.Divider); e.Graphics.DrawLine(pen, 0, 0, footer.Width, 0); };
        var save = new RoundButton { Text = Lang.Get("Save"), Variant = RoundButton.Style.Primary, Width = 140, Height = 36 };
        var cancel = new RoundButton { Text = Lang.Get("Cancel"), Width = 120, Height = 36 };
        var reset = new RoundButton { Text = Lang.Get("Reset"), Width = 120, Height = 36, Variant = RoundButton.Style.Danger };
        save.Click += (s, e) => onSave();
        cancel.Click += (s, e) => { form.DialogResult = DialogResult.Cancel; form.Close(); };
        reset.Click += (s, e) => onReset();
        footer.Resize += (s, e) =>
        {
            int y = (height - 36) / 2; // кнопки по вертикали по центру полосы
            int saveX = footer.Width - save.Width - 20;
            int cancelX = saveX - cancel.Width - 10;
            reset.Visible = 20 + reset.Width + 10 < cancelX;
            save.Location = new Point(saveX, y);
            cancel.Location = new Point(cancelX, y);
            reset.Location = new Point(20, y);
        };
        footer.Controls.AddRange(new Control[] { reset, cancel, save });
        return footer;
    }
}
