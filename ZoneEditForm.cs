using System;
using System.Drawing;
using System.Windows.Forms;

namespace EndlessDesktop;

public class ZoneEditForm : Form
{
    public WorkspaceZone ResultZone { get; private set; }
    private readonly WorkspaceZone _draft;

    public ZoneEditForm(WorkspaceZone zone)
    {
        _draft = new WorkspaceZone
        {
            Name = zone.Name, X = zone.X, Y = zone.Y, W = zone.W, H = zone.H,
            ColorArgb = zone.ColorArgb, TextColorArgb = zone.TextColorArgb,
            FontName = zone.FontName, FontSize = zone.FontSize, FontBold = zone.FontBold
        };
        ResultZone = _draft;
        FormBorderStyle = FormBorderStyle.None;
        Size = new Size(440, 560);
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Sx.BgDark; Font = Sx.FontBody; TopMost = true; ShowInTaskbar = false;
        DialogHelpers.EnableFadeIn(this);

        var scroll = new CustomScrollPanel { Dock = DockStyle.Fill, BackColor = Sx.BgDark };
        int y = 16;
        var card = Card(scroll.Content, ref y, 440, Lang.Get("ZoneSettings"));
        int ry = 44;

        var name = new ModernTextBox { Width = 210, Text = _draft.Name };
        name.Inner.TextChanged += (s, e) => _draft.Name = name.Text;
        ry = Row(card, Lang.Get("ZoneName"), name, ry);

        ry = Row(card, "X", Num(-100000, 100000, (decimal)_draft.X, v => _draft.X = (float)v), ry);
        ry = Row(card, "Y", Num(-100000, 100000, (decimal)_draft.Y, v => _draft.Y = (float)v), ry);
        ry = Row(card, Lang.Get("Width"), Num(200, 20000, (decimal)_draft.W, v => _draft.W = (float)v), ry);
        ry = Row(card, Lang.Get("Height"), Num(150, 20000, (decimal)_draft.H, v => _draft.H = (float)v), ry);

        var bg = Swatch(_draft.Color, c => _draft.Color = c);
        ry = Row(card, Lang.Get("BgColor"), bg, ry);
        var fg = Swatch(_draft.TextColor, c => _draft.TextColor = c);
        ry = Row(card, Lang.Get("TextColor"), fg, ry);

        var font = new ModernTextBox { Width = 180, Text = _draft.FontName };
        font.Inner.TextChanged += (s, e) => _draft.FontName = string.IsNullOrWhiteSpace(font.Text) ? "Segoe UI" : font.Text;
        ry = Row(card, Lang.Get("Font"), font, ry);
        ry = Row(card, Lang.Get("FontSize"), Num(6, 72, (decimal)_draft.FontSize, v => _draft.FontSize = (float)v), ry);

        var bold = new ToggleSwitch { Checked = _draft.FontBold };
        bold.CheckedChanged += (s, e) => _draft.FontBold = bold.Checked;
        ry = Row(card, "Bold", bold, ry);

        var footer = DialogHelpers.CreateFooter(this,
            onSave: () => { ResultZone = _draft; DialogResult = DialogResult.OK; Close(); },
            onReset: () =>
            {
                _draft.Color = Color.FromArgb(40, 0, 120, 215);
                _draft.TextColor = Color.White;
                bg.SelectedColor = _draft.Color;
                fg.SelectedColor = _draft.TextColor;
            });

        Controls.Add(scroll);
        Controls.Add(footer);
        Controls.Add(DialogHelpers.CreateTitleBar(this, Lang.Get("ZoneSettings")));
        Load += (s, e) => { DialogHelpers.ApplyRoundedCorners(this); footer.PerformLayout(); };
        KeyPreview = true;
        KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); } };
    }

    internal static Panel Card(Panel parent, ref int y, int height, string title)
    {
        var card = new Panel { Location = new Point(20, y), Width = Math.Max(320, parent.Width - 52), Height = height, BackColor = Sx.CardDark, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
        card.Paint += (s, e) => { using var p = new Pen(Sx.BorderDark); e.Graphics.DrawRectangle(p, 0, 0, card.Width - 1, card.Height - 1); };
        card.Controls.Add(new Label { Text = title, Font = Sx.FontSubheader, ForeColor = Sx.TextPrimary, BackColor = Sx.CardDark, Location = new Point(16, 12), AutoSize = true });
        parent.Controls.Add(card);
        y += height + 14;
        return card;
    }

    internal static int Row(Panel card, string label, Control c, int y)
    {
        card.Controls.Add(new Label { Text = label, ForeColor = Sx.TextPrimary, BackColor = Sx.CardDark, Location = new Point(16, y + 6), AutoSize = true, MaximumSize = new Size(200, 0) });
        c.Location = new Point(card.Width - c.Width - 16, y);
        c.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        card.Controls.Add(c);
        return y + 44;
    }

    internal static ModernNumeric Num(decimal min, decimal max, decimal val, Action<decimal> set)
    {
        var n = new ModernNumeric(min, max) { Width = 110 };
        n.Value = Math.Clamp(val, min, max);
        n.ValueChanged += (s, e) => set(n.Value);
        return n;
    }

    internal ColorSwatch Swatch(Color initial, Action<Color> set)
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