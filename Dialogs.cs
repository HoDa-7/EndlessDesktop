using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace EndlessDesktop;

internal static class DialogHelpers
{
    [DllImport("user32.dll")] private static extern bool ReleaseCapture();
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hWnd, int Msg, IntPtr wParam, IntPtr lParam);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    public static void ApplyRoundedCorners(Form form)
    {
        try { int pref = 2; DwmSetWindowAttribute(form.Handle, 33, ref pref, sizeof(int)); } catch { }
        
        int r = 10;
        var p = new GraphicsPath();
        p.AddArc(0, 0, r * 2, r * 2, 180, 90);
        p.AddArc(form.Width - r * 2, 0, r * 2, r * 2, 270, 90);
        p.AddArc(form.Width - r * 2, form.Height - r * 2, r * 2, r * 2, 0, 90);
        p.AddArc(0, form.Height - r * 2, r * 2, r * 2, 90, 90);
        p.CloseFigure();
        
        form.Region?.Dispose();
        form.Region = new Region(p);
    }

    public static void EnableFadeIn(Form form)
    {
        form.Opacity = 0;
        var timer = new System.Windows.Forms.Timer { Interval = 15 };
        int step = 0;
        timer.Tick += (s, e) =>
        {
            step++;
            if (form.IsDisposed) { timer.Stop(); timer.Dispose(); return; }
            if (step <= 10) form.Opacity = Math.Min(1.0, form.Opacity + 0.1);
            else { timer.Stop(); timer.Dispose(); }
        };
        form.FormClosed += (s, e) => { timer.Stop(); timer.Dispose(); };
        form.Load += (s, e) => timer.Start();
    }

    public static Panel CreateTitleBar(Form form, string title)
    {
        var titleBar = new Panel { Dock = DockStyle.Top, Height = 40, BackColor = Sx.SidebarDark };
        titleBar.MouseDown += (s, e) =>
        {
            if (e.Button != MouseButtons.Left) return;
            ReleaseCapture();
            SendMessage(form.Handle, 0xA1, (IntPtr)0x2, IntPtr.Zero);
        };
        titleBar.Controls.Add(new Label
        {
            Text = title ?? "", ForeColor = Sx.TextPrimary, Font = Sx.FontSubheader,
            Location = new Point(15, 10), AutoSize = true
        });

        var btnClose = new CloseButton { Location = new Point(titleBar.Width - 44, 2), Anchor = AnchorStyles.Top | AnchorStyles.Right };
        btnClose.Click += (s, e) => { form.DialogResult = DialogResult.Cancel; form.Close(); };
        titleBar.Controls.Add(btnClose);
        return titleBar;
    }

    public static Panel CreateFooter(Form form, Action onSave, Action onReset)
    {
        var footer = new Panel { Dock = DockStyle.Bottom, Height = 64, BackColor = Sx.BgDark };
        footer.Paint += (s, e) => { using var pen = new Pen(Sx.BorderDark); e.Graphics.DrawLine(pen, 0, 0, footer.Width, 0); };

        var btnSave = new RoundButton { Text = Lang.Get("Save"), Variant = RoundButton.Style.Primary, Width = 140, Height = 36 };
        var btnCancel = new RoundButton { Text = Lang.Get("Cancel"), Variant = RoundButton.Style.Secondary, Width = 120, Height = 36 };
        var btnReset = new RoundButton { Text = Lang.Get("Reset"), Variant = RoundButton.Style.Secondary, Width = 120, Height = 36 };

        btnSave.Click += (s, e) => onSave();
        btnCancel.Click += (s, e) => { form.DialogResult = DialogResult.Cancel; form.Close(); };
        btnReset.Click += (s, e) => onReset();

        footer.Resize += (s, e) =>
        {
            const int gap = 10;
            int saveLeft = footer.Width - btnSave.Width - 24;
            int cancelLeft = saveLeft - btnCancel.Width - gap;
            int resetRight = 24 + btnReset.Width;

            btnReset.Visible = resetRight + gap < cancelLeft;
            btnSave.Location = new Point(saveLeft, 14);
            btnCancel.Location = new Point(cancelLeft, 14);
            btnReset.Location = new Point(24, 14);
        };

        footer.Controls.AddRange(new Control[] { btnReset, btnCancel, btnSave });
        return footer;
    }
}

public class CommandPaletteForm : Form
{
    private TextBox _txtSearch = null!;
    private ListBox _lstResults = null!;
    public object? SelectedItem { get; private set; }

    private class SearchResult
    {
        public string Title { get; set; } = "";
        public string SubTitle { get; set; } = "";
        public object Tag { get; set; } = null!;
    }

    private readonly Font _titleFont = new("Segoe UI", 10f, FontStyle.Bold);
    private readonly Font _subFont = new("Segoe UI", 9f, FontStyle.Regular);
    private readonly SolidBrush _textBrush = new(Color.White);
    private readonly SolidBrush _subBrush = new(Color.Gray);

    public CommandPaletteForm(List<(string title, string sub, object tag)> items)
    {
        FormBorderStyle = FormBorderStyle.None;
        Size = new Size(600, 300);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(30, 30, 35);
        ShowInTaskbar = false;
        TopMost = true;
        KeyPreview = true;

        _txtSearch = new TextBox
        {
            Location = new Point(20, 20), Width = 560,
            Font = new Font("Segoe UI", 16f),
            BackColor = Color.FromArgb(45, 45, 50), ForeColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle
        };
        _txtSearch.TextChanged += (s, e) => Filter(items);
        _txtSearch.KeyDown += (s, e) =>
        {
            if (e.KeyCode == Keys.Down) { if (_lstResults.SelectedIndex < _lstResults.Items.Count - 1) _lstResults.SelectedIndex++; e.Handled = true; e.SuppressKeyPress = true; }
            else if (e.KeyCode == Keys.Up) { if (_lstResults.SelectedIndex > 0) _lstResults.SelectedIndex--; e.Handled = true; e.SuppressKeyPress = true; }
            else if (e.KeyCode == Keys.Enter) { AcceptSelection(); e.Handled = true; e.SuppressKeyPress = true; }
        };

        _lstResults = new ListBox
        {
            Location = new Point(20, 60), Size = new Size(560, 210),
            Font = new Font("Segoe UI", 11f),
            BackColor = Color.FromArgb(30, 30, 35), ForeColor = Color.LightGray,
            BorderStyle = BorderStyle.None, DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 40
        };
        _lstResults.DrawItem += DrawResultItem;
        _lstResults.DoubleClick += (s, e) => AcceptSelection();
        _lstResults.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) AcceptSelection(); };

        Controls.Add(_txtSearch);
        Controls.Add(_lstResults);
        Filter(items);
        Load += (s, e) => { _txtSearch.Focus(); ApplyRoundRegion(); };
        KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) Close(); };
    }

    private void ApplyRoundRegion()
    {
        int r = 8;
        var p = new GraphicsPath();
        p.AddArc(0, 0, r * 2, r * 2, 180, 90);
        p.AddArc(Width - r * 2, 0, r * 2, r * 2, 270, 90);
        p.AddArc(Width - r * 2, Height - r * 2, r * 2, r * 2, 0, 90);
        p.AddArc(0, Height - r * 2, r * 2, r * 2, 90, 90);
        p.CloseFigure();
        Region = new Region(p);
    }

    private void Filter(List<(string title, string sub, object tag)> allItems)
    {
        string query = _txtSearch.Text.ToLowerInvariant();
        _lstResults.Items.Clear();
        foreach (var item in allItems.Where(x => x.title.ToLowerInvariant().Contains(query)))
            _lstResults.Items.Add(new SearchResult { Title = item.title ?? "", SubTitle = item.sub ?? "", Tag = item.tag });
        if (_lstResults.Items.Count > 0) _lstResults.SelectedIndex = 0;
    }

    private void AcceptSelection()
    {
        if (_lstResults.SelectedItem is SearchResult res)
        {
            SelectedItem = res.Tag;
            DialogResult = DialogResult.OK;
            Close();
        }
    }

    private void DrawResultItem(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= _lstResults.Items.Count) return;
        var item = (SearchResult)_lstResults.Items[e.Index];
        bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
        using var bg = new SolidBrush(selected ? Color.FromArgb(55, 55, 60) : Color.FromArgb(30, 30, 35));
        e.Graphics.FillRectangle(bg, e.Bounds);
        e.Graphics.DrawString(item.Title, _titleFont, _textBrush, e.Bounds.X + 10, e.Bounds.Y + 4);
        e.Graphics.DrawString(item.SubTitle, _subFont, _subBrush, e.Bounds.X + 10, e.Bounds.Y + 20);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        _titleFont.Dispose();
        _subFont.Dispose();
        _textBrush.Dispose();
        _subBrush.Dispose();
    }
}

public class WidgetEditForm : Form
{
    public WidgetData ResultWidget { get; private set; } = null!;
    private WidgetData _draft;
    private ModernSearchCombo _cmbFont = null!;

    public WidgetEditForm(WidgetData widget)
    {
        _draft = new WidgetData
        {
            Type = widget.Type, X = widget.X, Y = widget.Y, W = widget.W, H = widget.H,
            BgColor = widget.BgColor, TextColor = widget.TextColor, AccentColor = widget.AccentColor,
            FontName = widget.FontName, FontSize = widget.FontSize, FontBold = widget.FontBold,
            ShowCpu = widget.ShowCpu, ShowRam = widget.ShowRam, ShowShadow = widget.ShowShadow,
            ShowTime = widget.ShowTime, ShowDate = widget.ShowDate, ShowDayOfWeek = widget.ShowDayOfWeek,
            TimeFormat = widget.TimeFormat, DateFormat = widget.DateFormat
        };

        FormBorderStyle = FormBorderStyle.None;
        Size = new Size(480, 580);
        MinimumSize = new Size(420, 500);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Sx.BgDark;
        Font = Sx.FontBody;
        TopMost = true;

        DialogHelpers.EnableFadeIn(this);

        var scroll = new CustomScrollPanel { Dock = DockStyle.Fill, BackColor = Sx.BgDark };
        var content = scroll.Content;
        int pageY = 24;

        var cardApp = CreateCard(content, ref pageY, Lang.Get("Appearance"));
        int cardY = 56;

        var swBg = new ColorSwatch { Width = 80, SelectedColor = _draft.BgColor };
        swBg.Click += (s, e) =>
        {
            using var dlg = new ModernColorDialog { Color = _draft.BgColor };
            if (dlg.ShowDialog(this) == DialogResult.OK)
            {
                _draft.BgColor = dlg.Color;
                swBg.SelectedColor = dlg.Color;
                swBg.Invalidate();
            }
        };
        cardY = AddRow(cardApp, Lang.Get("BgColor"), swBg, cardY);

        var tglShadow = new ToggleSwitch { Checked = _draft.ShowShadow };
        tglShadow.CheckedChanged += (s, e) => _draft.ShowShadow = tglShadow.Checked;
        cardY = AddRow(cardApp, Lang.Get("ShowShadow"), tglShadow, cardY);

        var swText = new ColorSwatch { Width = 80, SelectedColor = _draft.TextColor };
        swText.Click += (s, e) =>
        {
            using var dlg = new ModernColorDialog { Color = _draft.TextColor };
            if (dlg.ShowDialog(this) == DialogResult.OK)
            {
                _draft.TextColor = dlg.Color;
                swText.SelectedColor = dlg.Color;
                swText.Invalidate();
            }
        };
        cardY = AddRow(cardApp, Lang.Get("TextColor"), swText, cardY);

        ColorSwatch? swAccent = null;
        if (_draft.Type != "Clock")
        {
            swAccent = new ColorSwatch { Width = 80, SelectedColor = _draft.AccentColor };
            swAccent.Click += (s, e) =>
            {
                using var dlg = new ModernColorDialog { Color = _draft.AccentColor };
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    _draft.AccentColor = dlg.Color;
                    swAccent.SelectedColor = dlg.Color;
                    swAccent.Invalidate();
                }
            };
            cardY = AddRow(cardApp, Lang.Get("AccentColor"), swAccent, cardY);
        }

        cardApp.Height = cardY + 24;
        pageY += cardApp.Height + 20;

        var cardFont = CreateCard(content, ref pageY, Lang.Get("Font"));
        cardY = 56;

        _cmbFont = new ModernSearchCombo { Width = 220 };
        var fonts = FontFamily.Families.Select(f => f.Name).ToArray();
        _cmbFont.SetItems(fonts);
        _cmbFont.Text = _draft.FontName ?? "Segoe UI";
        _cmbFont.TextChanged += (s, e) => _draft.FontName = _cmbFont.Text ?? "Segoe UI";
        cardY = AddRow(cardFont, Lang.Get("Font"), _cmbFont, cardY);

        var numSize = new ModernNumeric(6, 72) { Width = 100, Value = (decimal)_draft.FontSize };
        numSize.ValueChanged += (s, e) => _draft.FontSize = (float)numSize.Value;
        cardY = AddRow(cardFont, Lang.Get("Size"), numSize, cardY);

        cardFont.Height = cardY + 24;
        pageY += cardFont.Height + 20;

        ToggleSwitch? tglTime = null, tglDate = null, tglDay = null, tglCpu = null, tglRam = null;
        ModernTextBox? txtTimeFmt = null, txtDateFmt = null;

        if (_draft.Type == "Clock")
        {
            var cardClock = CreateCard(content, ref pageY, Lang.Get("Clock"));
            cardY = 56;

            tglTime = new ToggleSwitch { Checked = _draft.ShowTime };
            tglTime.CheckedChanged += (s, e) => _draft.ShowTime = tglTime.Checked;
            cardY = AddRow(cardClock, Lang.Get("ShowTime"), tglTime, cardY);

            txtTimeFmt = new ModernTextBox { Width = 100, Text = _draft.TimeFormat ?? "HH:mm" };
            txtTimeFmt.Inner.TextChanged += (s, e) => _draft.TimeFormat = txtTimeFmt.Text ?? "HH:mm";
            cardY = AddRow(cardClock, Lang.Get("FormatTime"), txtTimeFmt, cardY);

            tglDate = new ToggleSwitch { Checked = _draft.ShowDate };
            tglDate.CheckedChanged += (s, e) => _draft.ShowDate = tglDate.Checked;
            cardY = AddRow(cardClock, Lang.Get("ShowDate"), tglDate, cardY);

            txtDateFmt = new ModernTextBox { Width = 100, Text = _draft.DateFormat ?? "dd.MM.yy" };
            txtDateFmt.Inner.TextChanged += (s, e) => _draft.DateFormat = txtDateFmt.Text ?? "dd.MM.yy";
            cardY = AddRow(cardClock, Lang.Get("FormatDate"), txtDateFmt, cardY);

            tglDay = new ToggleSwitch { Checked = _draft.ShowDayOfWeek };
            tglDay.CheckedChanged += (s, e) => _draft.ShowDayOfWeek = tglDay.Checked;
            cardY = AddRow(cardClock, Lang.Get("DayOfWeek"), tglDay, cardY);

            cardClock.Height = cardY + 24;
            pageY += cardClock.Height + 20;
        }
        else if (_draft.Type == "System")
        {
            var cardSys = CreateCard(content, ref pageY, Lang.Get("System"));
            cardY = 56;

            tglCpu = new ToggleSwitch { Checked = _draft.ShowCpu };
            tglCpu.CheckedChanged += (s, e) => _draft.ShowCpu = tglCpu.Checked;
            cardY = AddRow(cardSys, Lang.Get("ShowCpu"), tglCpu, cardY);

            tglRam = new ToggleSwitch { Checked = _draft.ShowRam };
            tglRam.CheckedChanged += (s, e) => _draft.ShowRam = tglRam.Checked;
            cardY = AddRow(cardSys, Lang.Get("ShowRam"), tglRam, cardY);

            cardSys.Height = cardY + 24;
            pageY += cardSys.Height + 20;
        }
        else if (_draft.Type == "Weather")
        {
            var cardWeather = CreateCard(content, ref pageY, Lang.Get("Weather"));
            cardY = 56;

            var lblInfo = new Label
            {
                Text = Lang.Get("WeatherInfo"),
                Font = Sx.FontBody, ForeColor = Sx.TextMuted, BackColor = Sx.CardDark,
                Location = new Point(24, cardY), AutoSize = true
            };
            cardWeather.Controls.Add(lblInfo);
            cardY += 50;

            cardWeather.Height = cardY + 24;
            pageY += cardWeather.Height + 20;
        }

        var footer = DialogHelpers.CreateFooter(
            this,
            onSave: () => { ResultWidget = _draft; DialogResult = DialogResult.OK; Close(); },
            onReset: () =>
            {
                var fresh = new WidgetData { Type = _draft.Type, X = _draft.X, Y = _draft.Y };
                _draft = fresh;

                swBg.SelectedColor = _draft.BgColor; swBg.Invalidate();
                swText.SelectedColor = _draft.TextColor; swText.Invalidate();
                if (swAccent != null) { swAccent.SelectedColor = _draft.AccentColor; swAccent.Invalidate(); }
                tglShadow.Checked = _draft.ShowShadow;

                _cmbFont.Text = _draft.FontName ?? "Segoe UI";
                numSize.Value = (decimal)_draft.FontSize;

                if (tglTime != null) tglTime.Checked = _draft.ShowTime;
                if (txtTimeFmt != null) txtTimeFmt.Text = _draft.TimeFormat ?? "HH:mm";
                if (tglDate != null) tglDate.Checked = _draft.ShowDate;
                if (txtDateFmt != null) txtDateFmt.Text = _draft.DateFormat ?? "dd.MM.yy";
                if (tglDay != null) tglDay.Checked = _draft.ShowDayOfWeek;
                if (tglCpu != null) tglCpu.Checked = _draft.ShowCpu;
                if (tglRam != null) tglRam.Checked = _draft.ShowRam;
            });

        var titleBar = DialogHelpers.CreateTitleBar(this, $"{Lang.Get("WidgetSettings")} ({_draft.Type})");

        Controls.Add(scroll);
        Controls.Add(footer);
        Controls.Add(titleBar);

        Load += (s, e) =>
        {
            DialogHelpers.ApplyRoundedCorners(this);
            footer.PerformLayout();
        };
        Resize += (s, e) => DialogHelpers.ApplyRoundedCorners(this);
    }

    private static RoundedPanel CreateCard(Control parent, ref int pageY, string title)
    {
        int cardWidth = Math.Max(100, parent.Width - 48);
        var card = new RoundedPanel
        {
            Location = new Point(24, pageY),
            Size = new Size(cardWidth, 10),
            FillColor = Sx.CardDark, BorderColor = Sx.BorderDark, Radius = 8,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
        };
        card.Controls.Add(new Label
        {
            Text = title ?? "", Font = Sx.FontBodyBold, ForeColor = Sx.TextPrimary,
            BackColor = Sx.CardDark, Location = new Point(24, 20), AutoSize = true
        });
        parent.Controls.Add(card);
        return card;
    }

    private static int AddRow(RoundedPanel card, string label, Control control, int cardY, int customHeight = 56)
    {
        if (!string.IsNullOrEmpty(label))
            card.Controls.Add(new Label
            {
                Text = label, Font = Sx.FontBody, ForeColor = Sx.TextPrimary,
                BackColor = Sx.CardDark, Location = new Point(24, cardY + (customHeight - 20) / 2),
                AutoSize = true
            });

        control.Location = new Point(card.Width - control.Width - 24, cardY + (customHeight - control.Height) / 2);
        control.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        card.Controls.Add(control);
        return cardY + customHeight;
    }
}

public class ZoneEditForm : Form
{
    public WorkspaceZone ResultZone { get; private set; } = null!;
    private WorkspaceZone _draft;

    public ZoneEditForm(WorkspaceZone zone)
    {
        _draft = new WorkspaceZone
        {
            Name = zone.Name, X = zone.X, Y = zone.Y, W = zone.W, H = zone.H,
            Color = zone.Color, TextColor = zone.TextColor,
            FontName = zone.FontName, FontSize = zone.FontSize, FontBold = zone.FontBold
        };

        FormBorderStyle = FormBorderStyle.None;
        Size = new Size(420, 460);
        MinimumSize = new Size(380, 400);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Sx.BgDark;
        Font = Sx.FontBody;
        TopMost = true;

        DialogHelpers.EnableFadeIn(this);

        var scroll = new CustomScrollPanel { Dock = DockStyle.Fill, BackColor = Sx.BgDark, Padding = new Padding(20) };
        var panel = scroll.Content;
        int y = 10;

        var txtName = new ModernTextBox { Width = 200 };
        txtName.Text = _draft.Name ?? "";
        txtName.Inner.TextChanged += (s, e) => _draft.Name = txtName.Text ?? "";
        y = AddRow(panel, Lang.Get("ZoneName"), txtName, y);

        var swBg = new ColorSwatch { Width = 80, SelectedColor = _draft.Color };
        swBg.Click += (s, e) =>
        {
            using var dlg = new ModernColorDialog { Color = _draft.Color };
            if (dlg.ShowDialog(this) == DialogResult.OK)
            {
                _draft.Color = dlg.Color;
                swBg.SelectedColor = dlg.Color;
                swBg.Invalidate();
            }
        };
        y = AddRow(panel, Lang.Get("BgColor"), swBg, y);

        var swText = new ColorSwatch { Width = 80, SelectedColor = _draft.TextColor };
        swText.Click += (s, e) =>
        {
            using var dlg = new ModernColorDialog { Color = _draft.TextColor };
            if (dlg.ShowDialog(this) == DialogResult.OK)
            {
                _draft.TextColor = dlg.Color;
                swText.SelectedColor = dlg.Color;
                swText.Invalidate();
            }
        };
        y = AddRow(panel, Lang.Get("TextColor"), swText, y);

        var txtFont = new ModernTextBox { Width = 200 };
        txtFont.Text = _draft.FontName ?? "Segoe UI";
        txtFont.Inner.TextChanged += (s, e) => _draft.FontName = txtFont.Text ?? "Segoe UI";
        y = AddRow(panel, Lang.Get("Font"), txtFont, y);

        var numSize = new ModernNumeric(8, 72) { Width = 100, Value = (decimal)Math.Clamp(_draft.FontSize, 8, 72) };
        numSize.ValueChanged += (s, e) => _draft.FontSize = (float)numSize.Value;
        y = AddRow(panel, Lang.Get("FontSize"), numSize, y);

        var footer = DialogHelpers.CreateFooter(
            this,
            onSave: () => { ResultZone = _draft; DialogResult = DialogResult.OK; Close(); },
            onReset: () =>
            {
                var fresh = new WorkspaceZone { X = _draft.X, Y = _draft.Y, W = _draft.W, H = _draft.H };
                _draft = fresh;
                txtName.Text = _draft.Name ?? "";
                swBg.SelectedColor = _draft.Color; swBg.Invalidate();
                swText.SelectedColor = _draft.TextColor; swText.Invalidate();
                txtFont.Text = _draft.FontName ?? "Segoe UI";
                numSize.Value = (decimal)_draft.FontSize;
            });

        var titleBar = DialogHelpers.CreateTitleBar(this, Lang.Get("ZoneSettings"));

        Controls.Add(scroll);
        Controls.Add(footer);
        Controls.Add(titleBar);

        Load += (s, e) =>
        {
            DialogHelpers.ApplyRoundedCorners(this);
            footer.PerformLayout();
        };
        Resize += (s, e) => DialogHelpers.ApplyRoundedCorners(this);
    }

    private static int AddRow(Control parent, string label, Control control, int y)
    {
        const int rowH = 48;
        parent.Controls.Add(new Label
        {
            Text = label, Font = Sx.FontBody, ForeColor = Sx.TextPrimary,
            Location = new Point(10, y + (rowH - 20) / 2), AutoSize = true
        });
        control.Location = new Point(parent.Width - control.Width - 30, y + (rowH - control.Height) / 2);
        control.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        parent.Controls.Add(control);
        return y + rowH;
    }
}

// ФИКС: Добавлен класс с методом CloneNote
public static class StickyNoteExtensions
{
    public static StickyNote CloneNote(this StickyNote n) => new()
    {
        Text = n.Text ?? "", 
        Rtf = n.Rtf ?? "", 
        X = n.X, 
        Y = n.Y, 
        W = n.W, 
        H = n.H,
        Color = n.Color, 
        FontName = n.FontName ?? "Segoe UI", 
        FontSize = n.FontSize, 
        TextColor = n.TextColor
    };
}