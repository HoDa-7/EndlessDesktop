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

    /// РЎРёСЃС‚РµРјРЅР°СЏ РЅР°СЃС‚СЂРѕР№РєР° В«СѓРјРµРЅСЊС€РёС‚СЊ РґРІРёР¶РµРЅРёРµВ» (Windows В«РђРЅРёРјР°С†РёСЏ СЌР»РµРјРµРЅС‚РѕРІ СѓРїСЂР°РІР»РµРЅРёСЏВ»).
    /// РЎС‡РёС‚С‹РІР°РµС‚СЃСЏ РїСЂРё РїРµСЂРІРѕРј РѕР±СЂР°С‰РµРЅРёРё; РµСЃР»Рё РЅР°СЃС‚СЂРѕР№РєР° РЅРµРґРѕСЃС‚СѓРїРЅР° вЂ” Р°РЅРёРјР°С†РёРё СЂР°Р·СЂРµС€РµРЅС‹.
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
        using var p = Sx.Round(new Rectangle(0, 0, form.Width, form.Height), 10);
        var old = form.Region;
        form.Region = new Region(p);
        old?.Dispose();
    }

    /// РџРѕСЏРІР»РµРЅРёРµ РґРёР°Р»РѕРіР°: РїР»Р°РІРЅРѕРµ РїСЂРѕСЏРІР»РµРЅРёРµ Рё Р»С‘РіРєРёР№ РїРѕРґСЉС‘Рј СЃРЅРёР·Сѓ (в‰€200 РјСЃ, РєСЂРёРІР°СЏ Р·Р°РјРµРґР»РµРЅРёСЏ).
    public static void EnableFadeIn(Form form)
    {
        if (ReduceMotion) { form.Opacity = 1; return; }
        form.Opacity = 0;

        const int lift = 14;
        const float durationMs = 210f;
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
        var bar = new Panel { Dock = DockStyle.Top, Height = 42, BackColor = Sx.SidebarDark };
        bar.MouseDown += (s, e) => { if (e.Button == MouseButtons.Left) { ReleaseCapture(); SendMessage(form.Handle, 0xA1, (IntPtr)0x2, IntPtr.Zero); } };
        var lbl = new Label { Text = title ?? "", ForeColor = Sx.TextPrimary, Font = Sx.FontSubheader, BackColor = Sx.SidebarDark, Location = new Point(16, 12), AutoSize = true };
        lbl.MouseDown += (s, e) => { if (e.Button == MouseButtons.Left) { ReleaseCapture(); SendMessage(form.Handle, 0xA1, (IntPtr)0x2, IntPtr.Zero); } };
        bar.Controls.Add(lbl);
        var close = new CloseButton { Location = new Point(bar.Width - 44, 3), Anchor = AnchorStyles.Top | AnchorStyles.Right };
        close.Click += (s, e) => { form.DialogResult = DialogResult.Cancel; form.Close(); };
        bar.Controls.Add(close);
        return bar;
    }

    public static Panel CreateFooter(Form form, Action onSave, Action onReset)
    {
        var footer = new Panel { Dock = DockStyle.Bottom, Height = 64, BackColor = Sx.BgDark };
        footer.Paint += (s, e) => { using var pen = new Pen(Sx.BorderDark); e.Graphics.DrawLine(pen, 0, 0, footer.Width, 0); };
        var save = new RoundButton { Text = Lang.Get("Save"), Variant = RoundButton.Style.Primary, Width = 140, Height = 36 };
        var cancel = new RoundButton { Text = Lang.Get("Cancel"), Width = 120, Height = 36 };
        var reset = new RoundButton { Text = Lang.Get("Reset"), Width = 120, Height = 36 };
        save.Click += (s, e) => onSave();
        cancel.Click += (s, e) => { form.DialogResult = DialogResult.Cancel; form.Close(); };
        reset.Click += (s, e) => onReset();
        footer.Resize += (s, e) =>
        {
            int saveX = footer.Width - save.Width - 20;
            int cancelX = saveX - cancel.Width - 10;
            reset.Visible = 20 + reset.Width + 10 < cancelX;
            save.Location = new Point(saveX, 14);
            cancel.Location = new Point(cancelX, 14);
            reset.Location = new Point(20, 14);
        };
        footer.Controls.AddRange(new Control[] { reset, cancel, save });
        return footer;
    }
}
