using System;
using System.Drawing;
using System.Windows.Forms;

namespace EndlessDesktop;

/// Редактор встроенных виджетов (Clock / Weather / System). Моды редактируются сами через IWidgetModEditable.
public class WidgetEditForm : Form
{
    public WidgetData ResultWidget { get; private set; } = null!;
    private readonly WidgetData _draft;

    public WidgetEditForm(WidgetData widget)
    {
        _draft = widget.CloneShallow();
        ResultWidget = _draft;

        FormBorderStyle = FormBorderStyle.None;
        Size = new Size(460, 620);
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Sx.BgDark;
        Font = Sx.FontBody;
        TopMost = true;
        ShowInTaskbar = false;
        KeyPreview = true;
        DialogHelpers.EnableFadeIn(this);

        var scroll = new CustomScrollPanel { Dock = DockStyle.Fill, BackColor = Sx.BgDark };
        var content = scroll.Content;
        int y = 16;

        var c1 = Card(content, ref y, 220, Lang.Get("Size") + " / X,Y"); int ry = 44;
        ry = Row(c1, "X", Num(-100000, 100000, (decimal)_draft.X, v => _draft.X = (float)v), ry);
        ry = Row(c1, "Y", Num(-100000, 100000, (decimal)_draft.Y, v => _draft.Y = (float)v), ry);
        ry = Row(c1, Lang.Get("Width"), Num(60, 4000, (decimal)_draft.W, v => _draft.W = (float)v), ry);
        ry = Row(c1, Lang.Get("Height"), Num(40, 4000, (decimal)_draft.H, v => _draft.H = (float)v), ry);

        var c2 = Card(content, ref y, 176, Lang.Get("Colors")); ry = 44;
        var swBg = Swatch(_draft.BgColor, c => _draft.BgColor = c); ry = Row(c2, Lang.Get("BgColor"), swBg, ry);
        var swText = Swatch(_draft.TextColor, c => _draft.TextColor = c); ry = Row(c2, Lang.Get("TextColor"), swText, ry);
        var swAccent = Swatch(_draft.AccentColor, c => _draft.AccentColor = c); ry = Row(c2, Lang.Get("AccentColor"), swAccent, ry);
        var tglShadow = new ToggleSwitch { Checked = _draft.ShowShadow };
        tglShadow.CheckedChanged += (s, e) => _draft.ShowShadow = tglShadow.Checked;
        ry = Row(c2, Lang.Get("ShowShadow"), tglShadow, ry);

        var c3 = Card(content, ref y, 176, Lang.Get("Font")); ry = 44;
        var txtFont = new ModernTextBox { Width = 200, Text = _draft.FontName };
        txtFont.TextChanged += (s, e) => _draft.FontName = string.IsNullOrWhiteSpace(txtFont.Text) ? "Segoe UI" : txtFont.Text;
        ry = Row(c3, Lang.Get("Font"), txtFont, ry);
        ry = Row(c3, Lang.Get("FontSize"), Num(6, 72, (decimal)_draft.FontSize, v => _draft.FontSize = (float)v), ry);
        var tglBold = new ToggleSwitch { Checked = _draft.FontBold };
        tglBold.CheckedChanged += (s, e) => _draft.FontBold = tglBold.Checked;
        ry = Row(c3, "Bold", tglBold, ry);

        if (_draft.Type == "Clock")
        {
            var c4 = Card(content, ref y, 264, Lang.Get("Clock")); ry = 44;
            var tglTime = new ToggleSwitch { Checked = _draft.ShowTime };
            tglTime.CheckedChanged += (s, e) => _draft.ShowTime = tglTime.Checked;
            ry = Row(c4, Lang.Get("ShowTime"), tglTime, ry);
            var txtTime = new ModernTextBox { Width = 140, Text = _draft.TimeFormat };
            txtTime.TextChanged += (s, e) => _draft.TimeFormat = string.IsNullOrWhiteSpace(txtTime.Text) ? "HH:mm" : txtTime.Text;
            ry = Row(c4, Lang.Get("FormatTime"), txtTime, ry);
            var tglDate = new ToggleSwitch { Checked = _draft.ShowDate };
            tglDate.CheckedChanged += (s, e) => _draft.ShowDate = tglDate.Checked;
            ry = Row(c4, Lang.Get("ShowDate"), tglDate, ry);
            var txtDate = new ModernTextBox { Width = 140, Text = _draft.DateFormat };
            txtDate.TextChanged += (s, e) => _draft.DateFormat = string.IsNullOrWhiteSpace(txtDate.Text) ? "dd.MM.yy" : txtDate.Text;
            ry = Row(c4, Lang.Get("FormatDate"), txtDate, ry);
            var tglDay = new ToggleSwitch { Checked = _draft.ShowDayOfWeek };
            tglDay.CheckedChanged += (s, e) => _draft.ShowDayOfWeek = tglDay.Checked;
            ry = Row(c4, Lang.Get("DayOfWeek"), tglDay, ry);
        }
        else if (_draft.Type == "System")
        {
            var c4 = Card(content, ref y, 132, Lang.Get("System")); ry = 44;
            var tglCpu = new ToggleSwitch { Checked = _draft.ShowCpu };
            tglCpu.CheckedChanged += (s, e) => _draft.ShowCpu = tglCpu.Checked;
            ry = Row(c4, Lang.Get("ShowCpu"), tglCpu, ry);
            var tglRam = new ToggleSwitch { Checked = _draft.ShowRam };
            tglRam.CheckedChanged += (s, e) => _draft.ShowRam = tglRam.Checked;
            ry = Row(c4, Lang.Get("ShowRam"), tglRam, ry);
        }
        else if (_draft.Type == "Weather")
        {
            var c4 = Card(content, ref y, 100, Lang.Get("Weather"));
            c4.Controls.Add(new Label
            {
                Text = Lang.Get("WeatherInfo"), ForeColor = Sx.TextMuted, BackColor = Sx.CardDark,
                Location = new Point(16, 44), AutoSize = true, MaximumSize = new Size(380, 0)
            });
        }

        var footer = DialogHelpers.CreateFooter(this,
            onSave: () => { ResultWidget = _draft; DialogResult = DialogResult.OK; Close(); },
            onReset: () => { });
        Controls.Add(scroll);
        Controls.Add(footer);
        Controls.Add(DialogHelpers.CreateTitleBar(this, $"{Lang.Get("WidgetSettings")} ({_draft.Type})"));

        Load += (s, e) => { DialogHelpers.ApplyRoundedCorners(this); footer.PerformLayout(); };
        KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); } };
    }

    private static Panel Card(Panel parent, ref int y, int height, string title)
    {
        var card = new Panel
        {
            Location = new Point(20, y),
            Width = Math.Max(320, parent.Width - 52),
            Height = height,
            BackColor = Sx.CardDark,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
        };
        card.Paint += (s, e) => { using var p = new Pen(Sx.BorderDark); e.Graphics.DrawRectangle(p, 0, 0, card.Width - 1, card.Height - 1); };
        card.Controls.Add(new Label { Text = title, Font = Sx.FontSubheader, ForeColor = Sx.TextPrimary, BackColor = Sx.CardDark, Location = new Point(16, 12), AutoSize = true });
        parent.Controls.Add(card);
        y += height + 14;
        return card;
    }

    private static int Row(Panel card, string label, Control c, int y)
    {
        card.Controls.Add(new Label { Text = label, ForeColor = Sx.TextPrimary, BackColor = Sx.CardDark, Location = new Point(16, y + 6), AutoSize = true, MaximumSize = new Size(180, 0) });
        c.Location = new Point(card.Width - c.Width - 16, y);
        c.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        card.Controls.Add(c);
        return y + 44;
    }

    private static ModernNumeric Num(decimal min, decimal max, decimal val, Action<decimal> set)
    {
        var n = new ModernNumeric(min, max) { Width = 110 };
        n.Value = Math.Clamp(val, min, max);
        n.ValueChanged += (s, e) => set(n.Value);
        return n;
    }

    private ColorSwatch Swatch(Color initial, Action<Color> set)
    {
        var sw = new ColorSwatch { Width = 80, Height = 28, SelectedColor = initial };
        sw.Click += (s, e) =>
        {
            using var d = new ModernColorDialog { Color = sw.SelectedColor };
            if (d.ShowDialog(this) == DialogResult.OK) { sw.SelectedColor = d.Color; set(d.Color); }
        };
        return sw;
    }
}