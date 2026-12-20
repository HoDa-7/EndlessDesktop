using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace EndlessDesktop;

/// Единая точка показа сообщений в стиле приложения вместо системного MessageBox.
/// Раньше 30 вызовов MessageBox в разных файлах давали «окна из Windows 95» с чужим шрифтом,
/// иконками и заголовком — теперь всё рисуется как остальные диалоги (Sx, скругления, фейд).
public static class DialogService
{
    public enum Kind { Info, Success, Warning, Error, Question }

    /// Сообщение с одной кнопкой «ОК».
    public static void Info(IWin32Window? owner, string title, string text)
        => Show(owner, Kind.Info, title, text, Lang.Get("Ok"), null);

    public static void Success(IWin32Window? owner, string title, string text)
        => Show(owner, Kind.Success, title, text, Lang.Get("Ok"), null);

    public static void Warning(IWin32Window? owner, string title, string text)
        => Show(owner, Kind.Warning, title, text, Lang.Get("Ok"), null);

    public static void Error(IWin32Window? owner, string title, string text)
        => Show(owner, Kind.Error, title, text, Lang.Get("Ok"), null);

    /// Вопрос с кнопками «Да/Нет». Возвращает true, если выбран «Да».
    public static bool Confirm(IWin32Window? owner, string title, string text, Kind kind = Kind.Question)
        => Show(owner, kind, title, text, Lang.Get("Yes"), Lang.Get("No")) == true;

    /// Общая точка: null для информационных сообщений, true/false для вопроса.
    public static bool? Show(IWin32Window? owner, Kind kind, string title, string text, string okText, string? cancelText)
    {
        try
        {
            using var dlg = new MessageDialog(kind, title ?? "", text ?? "", okText ?? Lang.Get("Ok"), cancelText);
            // Поверх всего: диалог не должен прятаться за холстом/другими окнами (зависит только от владельца).
            dlg.TopMost = true;
            if (owner is Form { IsDisposed: false } f && !f.Visible) owner = null;

            var result = owner != null ? dlg.ShowDialog(owner) : dlg.ShowDialog();
            if (cancelText == null) return null;
            return result == DialogResult.OK;
        }
        catch (Exception ex)
        {
            // В крайнем случае — системное окно, но с записью в лог: диалог не должен пропадать молча.
            Logger.Error("DialogService", ex);
            MessageBox.Show(owner, text, title, MessageBoxButtons.OK,
                kind == Kind.Error ? MessageBoxIcon.Error : MessageBoxIcon.Information);
            return cancelText == null ? null : (bool?)null;
        }
    }
}

/// Окно сообщения: иконка-кружок, заголовок, текст, кнопки в стиле приложения.
/// Высота подстраивается под текст, длинные сообщения переносятся по словам.
public sealed class MessageDialog : Form
{
    public MessageDialog(DialogService.Kind kind, string title, string text, string okText, string? cancelText)
    {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Sx.BgDark;
        Font = Sx.FontBody;
        ShowInTaskbar = false;
        KeyPreview = true;

        int width = 520;
        var (accent, icon) = Glyph(kind);

        // Текст измеряем заранее, чтобы окно не было «обрезано» на длинных сообщениях.
        var textFont = Sx.FontBody;
        int textWidth = width - 116;
        Size measured = TextRenderer.MeasureText(text, textFont, new Size(textWidth, int.MaxValue),
            TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        int textHeight = Math.Max(48, measured.Height);

        int headHeight = 34;
        int bodyTop = 22 + headHeight + 8;
        Height = Math.Max(190, bodyTop + textHeight + 88);

        var bar = DialogHelpers.CreateTitleBar(this, title);
        Controls.Add(bar);

        var body = new Panel { Dock = DockStyle.Fill, BackColor = Sx.BgDark, Padding = new Padding(22, 0, 22, 0) };
        body.Paint += (s, e) =>
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            var ir = new Rectangle(22, bodyTop, 56, 56);
            using (var b = new SolidBrush(Color.FromArgb(38, accent))) ModKit.FillRound(g, b, ir, 18);
            using (var pen = new Pen(Color.FromArgb(120, accent), 1.4f)) ModKit.DrawRound(g, pen, ir, 18);
            DrawGlyph(g, kind, ir, accent);

            TextRenderer.DrawText(g, title, Sx.FontHeader, new Rectangle(96, 22, width - 130, headHeight),
                Sx.TextPrimary, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(g, text, textFont, new Rectangle(96, bodyTop - 6, textWidth, textHeight + 12),
                Sx.TextMuted, TextFormatFlags.Left | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        };
        Controls.Add(body);

        var foot = new Panel { Dock = DockStyle.Bottom, Height = 64, BackColor = Sx.BgDark };
        foot.Paint += (s, e) => { using var p = new Pen(Sx.BorderDark); e.Graphics.DrawLine(p, 0, 0, foot.Width, 0); };

        var ok = new RoundButton { Text = okText, Width = 130, Height = 36, Variant = RoundButton.Style.Primary };
        ok.Click += (s, e) => { DialogResult = DialogResult.OK; Close(); };

        foot.Controls.Add(ok);
        if (cancelText != null)
        {
            var cancel = new RoundButton { Text = cancelText, Width = 130, Height = 36 };
            cancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
            foot.Controls.Add(cancel);
            foot.Resize += (s, e) =>
            {
                int x = foot.Width - 22;
                ok.Location = new Point(x - ok.Width, 14);
                cancel.Location = new Point(ok.Left - cancel.Width - 10, 14);
            };
        }
        else
        {
            foot.Resize += (s, e) => ok.Location = new Point(foot.Width - 22 - ok.Width, 14);
        }
        Controls.Add(foot);

        Width = width;
        KeyDown += (s, e) =>
        {
            if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); }
            else if (e.KeyCode == Keys.Enter) { DialogResult = cancelText == null ? DialogResult.OK : DialogResult.OK; Close(); }
        };

        Load += (s, e) =>
        {
            DialogHelpers.ApplyRoundedCorners(this);
            // Ставим по центру рабочей области монитора, где сейчас курсор.
            var wa = Screen.FromPoint(Cursor.Position).WorkingArea;
            Location = new Point(wa.X + (wa.Width - Width) / 2, wa.Y + (wa.Height - Height) / 2);
        };
        DialogHelpers.EnableFadeIn(this);
    }

    private static (Color Accent, UiIcon Icon) Glyph(DialogService.Kind kind)
    {
        // Цвет иконки — из токена темы (--success/--warning/--error), а не зашитое значение.
        static Color Themed(string semantic, Color fallback)
            => Css.CssSkin.Color("dialog-icon " + semantic, "color", fallback, tag: "span");

        return kind switch
        {
            DialogService.Kind.Success => (Themed("icon-success", Sx.Success), UiIcon.Check),
            DialogService.Kind.Warning => (Themed("icon-warning", Sx.WarningColor), UiIcon.Pin),
            DialogService.Kind.Error => (Themed("icon-error", Sx.ErrorColor), UiIcon.Close),
            DialogService.Kind.Question => (Sx.Accent, UiIcon.Expand),
            _ => (Sx.Accent, UiIcon.Open)
        };
    }

    private static void DrawGlyph(Graphics g, DialogService.Kind kind, Rectangle r, Color accent)
    {
        var inner = Rectangle.Inflate(r, -16, -16);
        switch (kind)
        {
            case DialogService.Kind.Error:
            case DialogService.Kind.Success:
                UiIcons.Draw(g, kind == DialogService.Kind.Error ? UiIcon.Close : UiIcon.Check, inner, accent, 2.6f);
                break;
            case DialogService.Kind.Warning:
                // Восклицательный знак.
                using (var pen = new Pen(accent, 2.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    var c = new PointF(inner.X + inner.Width / 2f, inner.Y + 2);
                    g.DrawLine(pen, c, new PointF(c.X, c.Y + inner.Height * 0.55f));
                    g.FillEllipse(new SolidBrush(accent), c.X - 1.8f, c.Y + inner.Height * 0.72f, 3.6f, 3.6f);
                }
                break;
            case DialogService.Kind.Question:
                using (var pen = new Pen(accent, 2.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    var c = new PointF(inner.X + inner.Width / 2f, inner.Y + inner.Height / 2f);
                    float rr = inner.Width * 0.42f;
                    g.DrawArc(pen, c.X - rr, c.Y - rr - 2, rr * 2, rr * 2, 200, 280);
                    g.FillEllipse(new SolidBrush(accent), c.X - 2f, c.Y + rr * 0.5f, 4f, 4f);
                }
                break;
            default:
                UiIcons.Draw(g, UiIcon.Open, inner, accent, 2.4f);
                break;
        }
    }
}
