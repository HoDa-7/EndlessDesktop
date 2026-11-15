using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows.Forms;

namespace EndlessDesktop;

public class SettingsForm : Form
{
    private readonly CanvasSettings _draft;
    public CanvasSettings Result { get; private set; } = null!;
    public event Action<CanvasSettings>? LivePreviewRequested;

    private Panel _titleBar = null!, _sidebar = null!, _content = null!, _footer = null!;
    private RoundButton _btnSave = null!, _btnCancel = null!, _btnReset = null!, _btnExport = null!, _btnImport = null!;
    private CloseButton _btnClose = null!;
    private ModernTextBox _txtSearch = null!;

    private readonly Dictionary<string, CustomScrollPanel> _sections = new();
    private readonly Dictionary<string, SidebarItem> _sidebarItems = new();
    private string _currentSection = "general";
    private bool _loading;

    private ModernCombo _cmbTheme = null!, _cmbDropAction = null!, _cmbWallMode = null!, _cmbLanguage = null!;
    private ToggleSwitch _tglAutoTheme = null!, _tglConfirmExe = null!, _tglExitToTray = null!, _tglStartMin = null!, _tglAutoStart = null!;
    private ToggleSwitch _tglGrid = null!, _tglHud = null!, _tglLabels = null!, _tglDotGrid = null!, _tglMinimap = null!, _tglSnapGrid = null!, _tglSnapWin = null!, _tglSnapScreen = null!, _tglSlideshow = null!, _tglGpu = null!, _tglThrottle = null!, _tglAutoSave = null!;
    private ModernNumeric _numGrid = null!, _numTitleH = null!, _numTitleFont = null!, _numSnapTol = null!, _numDefW = null!, _numDefH = null!, _numAnimSpeed = null!, _numSlideshow = null!, _numAutoSave = null!;
    private ColorSwatch _swBg = null!, _swGrid = null!, _swAxis = null!;
    private ModernTextBox _txtWall = null!;
    private RoundButton _btnBrowseWall = null!;
    private readonly Dictionary<string, TextBox> _hotkeys = new();
    private ListBox _lstBlacklist = null!;
    private ModernTextBox _txtNewProc = null!;
    private RoundButton _btnAddProc = null!, _btnRemoveProc = null!;

    private static readonly HashSet<Keys> ReservedKeys = new() { Keys.Escape, Keys.Space, Keys.Enter, Keys.Tab };

    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
    [DllImport("user32.dll")] private static extern bool ReleaseCapture();
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hWnd, int Msg, IntPtr wParam, IntPtr lParam);

    public SettingsForm(CanvasSettings settings)
    {
        _draft = settings.Clone();
        ShowInTaskbar = false;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterScreen;
        Size = new Size(880, 660);
        DoubleBuffered = true;
        BackColor = Sx.BgDark;
        Font = Sx.FontBody;
        KeyPreview = true;

        BuildUI();
        LoadFromDraft();
        Load += (s, e) =>
        {
            try { int pref = 2; DwmSetWindowAttribute(Handle, 33, ref pref, sizeof(int)); } catch { }
            _btnClose.Location = new Point(_titleBar.Width - 44, 2);
        };
        KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); } };
    }

    private void TitleBar_MouseDown(object? sender, MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            ReleaseCapture();
            SendMessage(Handle, 0xA1, (IntPtr)0x2, IntPtr.Zero);
        }
    }

    private void BuildUI()
    {
        _titleBar = new Panel { Dock = DockStyle.Top, Height = 44, BackColor = Sx.BgDark };
        _titleBar.MouseDown += TitleBar_MouseDown;
        _titleBar.Paint += (s, e) => { TextRenderer.DrawText(e.Graphics, Lang.Get("Settings"), Sx.FontSubheader, new Rectangle(20, 0, 400, _titleBar.Height), Sx.TextPrimary, TextFormatFlags.VerticalCenter | TextFormatFlags.Left); };
        _btnClose = new CloseButton { Anchor = AnchorStyles.Top | AnchorStyles.Right, Location = new Point(Size.Width - 44, 2) };
        _btnClose.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
        _titleBar.Controls.Add(_btnClose);
        _titleBar.Resize += (s, e) => _btnClose.Location = new Point(_titleBar.Width - 44, 2);

        _footer = new Panel { Dock = DockStyle.Bottom, Height = 64, BackColor = Sx.BgDark };
        _footer.Paint += (s, e) => { using var pen = new Pen(Sx.BorderDark); e.Graphics.DrawLine(pen, 0, 0, _footer.Width, 0); };
        _btnSave = new RoundButton { Text = Lang.Get("Save"), Variant = RoundButton.Style.Primary, Width = 140, Height = 36 };
        _btnCancel = new RoundButton { Text = Lang.Get("Cancel"), Variant = RoundButton.Style.Secondary, Width = 140, Height = 36 };
        _btnReset = new RoundButton { Text = Lang.Get("Reset"), Variant = RoundButton.Style.Secondary, Width = 120, Height = 36 };
        _btnExport = new RoundButton { Text = Lang.Get("Export"), Variant = RoundButton.Style.Secondary, Width = 100, Height = 36 };
        _btnImport = new RoundButton { Text = Lang.Get("Import"), Variant = RoundButton.Style.Secondary, Width = 100, Height = 36 };

        _btnCancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
        _btnSave.Click += (s, e) => SaveAndClose();
        _btnReset.Click += (s, e) =>
        {
            if (MessageBox.Show(Lang.Get("ResetSettings"), Lang.Get("Confirm"), MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            var fresh = new CanvasSettings();
            fresh.DroppedFiles = _draft.DroppedFiles;
            fresh.Zones = _draft.Zones;
            fresh.Notes = _draft.Notes;
            fresh.Widgets = _draft.Widgets;
            fresh.Strokes = _draft.Strokes;
            fresh.Connections = _draft.Connections;
            fresh.BlacklistedProcesses = new List<string>(_draft.BlacklistedProcesses);
            _draft.CopyFrom(fresh);
            LoadFromDraft();
            LivePreviewRequested?.Invoke(_draft);
        };
        _btnExport.Click += (s, e) => { using var dlg = new SaveFileDialog { Filter = "JSON|*.json" }; if (dlg.ShowDialog() == DialogResult.OK) File.WriteAllText(dlg.FileName, JsonSerializer.Serialize(_draft, new JsonSerializerOptions { WriteIndented = true })); };
        _btnImport.Click += (s, e) => { using var dlg = new OpenFileDialog { Filter = "JSON|*.json" }; if (dlg.ShowDialog() == DialogResult.OK) { try { var loaded = JsonSerializer.Deserialize<CanvasSettings>(File.ReadAllText(dlg.FileName)); if (loaded != null) { _draft.CopyFrom(loaded); LoadFromDraft(); LivePreviewRequested?.Invoke(_draft); } } catch { MessageBox.Show(Lang.Get("ErrorFile")); } } };

        _footer.Controls.AddRange(new Control[] { _btnSave, _btnCancel, _btnReset, _btnExport, _btnImport });
        _footer.Resize += (s, e) => { _btnSave.Location = new Point(_footer.Width - 160, 14); _btnCancel.Location = new Point(_footer.Width - 160 - 150, 14); _btnReset.Location = new Point(20, 14); _btnImport.Location = new Point(150, 14); _btnExport.Location = new Point(260, 14); };

        _sidebar = new Panel { Dock = DockStyle.Left, Width = 220, BackColor = Sx.SidebarDark };
        _txtSearch = new ModernTextBox { Width = 200, Height = 32, Location = new Point(10, 16) };
        _txtSearch.Inner.PlaceholderText = Lang.Get("Search");
        _txtSearch.Inner.TextChanged += (s, e) => FilterSidebar(_txtSearch.Text);
        _sidebar.Controls.Add(_txtSearch);

        var items = new (string key, string glyph, string label)[] { 
            ("general", "\uE713", Lang.Get("General")), 
            ("appearance", "\uE771", Lang.Get("Appearance")), 
            ("windows", "\uE737", Lang.Get("Windows")), 
            ("wallpaper", "\uE91B", Lang.Get("Wallpaper")), 
            ("hotkeys", "\uE765", Lang.Get("Hotkeys")), 
            ("performance", "\uE9D9", Lang.Get("Performance")) 
        };
        int sy = 60;
        foreach (var (key, glyph, label) in items)
        {
            var item = new SidebarItem { Text = label, Glyph = glyph, Width = _sidebar.Width - 20, Location = new Point(10, sy) };
            item.ItemClicked += (s, e) => ShowSection(key);
            _sidebar.Controls.Add(item);
            _sidebarItems[key] = item;
            sy += item.Height + 2;
        }

        _content = new Panel { Dock = DockStyle.Fill, BackColor = Sx.BgDark, Padding = new Padding(24) };

        Controls.Add(_content);
        Controls.Add(_sidebar);
        Controls.Add(_footer);
        Controls.Add(_titleBar);

        BuildSection_General(); BuildSection_Appearance(); BuildSection_Windows(); BuildSection_Wallpaper(); BuildSection_Hotkeys(); BuildSection_Performance();
        ShowSection(_draft.LastSettingsTab switch { 1 => "appearance", 2 => "windows", 3 => "wallpaper", 4 => "hotkeys", 5 => "performance", _ => "general" });
    }

    private void FilterSidebar(string query)
    {
        query = query.Trim().ToLowerInvariant();
        foreach (var (k, item) in _sidebarItems) item.Visible = string.IsNullOrEmpty(query) || item.Text.ToLowerInvariant().Contains(query);

        if (_sidebarItems[_currentSection].Visible) return;

        var first = _sidebarItems.FirstOrDefault(x => x.Value.Visible);
        if (first.Value != null) ShowSection(first.Key);
    }

    private void ShowSection(string key)
    {
        _currentSection = key;
        foreach (var (k, item) in _sidebarItems) item.Selected = (k == key);
        foreach (var (k, panel) in _sections) panel.Visible = (k == key);
    }

    private CustomScrollPanel CreateSection(string key)
    {
        var p = new CustomScrollPanel { Dock = DockStyle.Fill, BackColor = Sx.BgDark, Visible = false };
        _sections[key] = p;
        _content.Controls.Add(p);
        return p;
    }

    private void AddHeader(Panel parent, string title, string subtitle, ref int y)
    {
        var lblTitle = new Label { Text = title, Font = Sx.FontHeader, ForeColor = Sx.TextPrimary, BackColor = Sx.BgDark, Location = new Point(0, y), Margin = Padding.Empty, AutoSize = true };
        parent.Controls.Add(lblTitle);
        y += lblTitle.PreferredHeight + 8;
        var lblSub = new Label { Text = subtitle, Font = Sx.FontBody, ForeColor = Sx.TextMuted, BackColor = Sx.BgDark, Location = new Point(0, y), Margin = Padding.Empty, AutoSize = true };
        parent.Controls.Add(lblSub);
        y += lblSub.PreferredHeight + 24;
    }

    private RoundedPanel AddCard(Panel parent, ref int y, int height, string? cardTitle = null)
    {
        int cardWidth = parent.Width > 100 ? parent.Width - 32 : 600;

        var card = new RoundedPanel
        {
            Location = new Point(0, y),
            Size = new Size(cardWidth, height),
            Margin = Padding.Empty,
            FillColor = Sx.CardDark,
            BorderColor = Sx.BorderDark,
            Radius = 8,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
        };
        parent.Controls.Add(card);

        if (cardTitle != null)
            card.Controls.Add(new Label { Text = cardTitle, Font = Sx.FontBodyBold, ForeColor = Sx.TextPrimary, BackColor = Sx.CardDark, Location = new Point(20, 14), Margin = Padding.Empty, AutoSize = true });

        y += height + 16;
        return card;
    }

    private int AddRow(RoundedPanel card, string labelText, Control control, int y)
    {
        int rowH = 48;

        var lbl = new Label
        {
            Text = labelText,
            Font = Sx.FontBody,
            ForeColor = Sx.TextPrimary,
            BackColor = Sx.CardDark,
            Location = new Point(20, y),
            Size = new Size(card.Width - control.Width - 60, rowH),
            TextAlign = ContentAlignment.MiddleLeft,
            AutoSize = false,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
        };
        card.Controls.Add(lbl);

        control.Location = new Point(card.Width - control.Width - 20, y + (rowH - control.Height) / 2);
        control.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        control.Margin = Padding.Empty;
        card.Controls.Add(control);

        return y + rowH;
    }

    private void BuildSection_General()
    {
        var p = CreateSection("general"); int y = 0; AddHeader(p.Content, Lang.Get("General"), "", ref y);
        var card = AddCard(p.Content, ref y, 448, Lang.Get("Behavior")); int yy = 44;

        _cmbLanguage = new ModernCombo(new[] { "Русский", "English", "Español", "Français", "Deutsch", "中文", "日本語", "Português", "Italiano", "한국어" }) { Width = 200 };
        _cmbLanguage.SelectedIndex = _draft.Language switch { "en" => 1, "es" => 2, "fr" => 3, "de" => 4, "zh" => 5, "ja" => 6, "pt" => 7, "it" => 8, "ko" => 9, _ => 0 };
        _cmbLanguage.SelectedIndexChanged += (s, e) => {
            _draft.Language = _cmbLanguage.SelectedIndex switch { 1 => "en", 2 => "es", 3 => "fr", 4 => "de", 5 => "zh", 6 => "ja", 7 => "pt", 8 => "it", 9 => "ko", _ => "ru" };
        };
        yy = AddRow(card, Lang.Get("Language"), _cmbLanguage, yy);

        _cmbTheme = new ModernCombo(new[] { "Dark", "Light", "Dracula", "Nord", "Cyberpunk", "Solarized" }) { Width = 200 };
        _cmbTheme.SelectedIndexChanged += (s, e) =>
        {
            if (_loading) return;
            _draft.Theme = (AppTheme)_cmbTheme.SelectedIndex;
            _draft.ApplyThemeDefaults();
            if (_swBg != null) { _swBg.SelectedColor = _draft.BgColor; _swBg.Invalidate(); }
            if (_swGrid != null) { _swGrid.SelectedColor = _draft.GridColor; _swGrid.Invalidate(); }
            if (_swAxis != null) { _swAxis.SelectedColor = _draft.AxisColor; _swAxis.Invalidate(); }
            LivePreviewRequested?.Invoke(_draft);
        };
        yy = AddRow(card, Lang.Get("Theme"), _cmbTheme, yy);

        _tglAutoTheme = new ToggleSwitch();
        _tglAutoTheme.CheckedChanged += (s, e) => { _draft.AutoTheme = _tglAutoTheme.Checked; LivePreviewRequested?.Invoke(_draft); };
        yy = AddRow(card, Lang.Get("AutoTheme"), _tglAutoTheme, yy);

        _cmbDropAction = new ModernCombo(new[] { Lang.Get("OpenFile"), Lang.Get("OpenFile") }) { Width = 200 }; yy = AddRow(card, Lang.Get("DoubleClick"), _cmbDropAction, yy);
        _tglConfirmExe = new ToggleSwitch(); yy = AddRow(card, Lang.Get("AskExe"), _tglConfirmExe, yy);
        _tglExitToTray = new ToggleSwitch(); yy = AddRow(card, Lang.Get("HideTray"), _tglExitToTray, yy);
        _tglStartMin = new ToggleSwitch(); yy = AddRow(card, Lang.Get("StartTray"), _tglStartMin, yy);
        _tglAutoStart = new ToggleSwitch(); yy = AddRow(card, Lang.Get("AutoStart"), _tglAutoStart, yy);
    }

    private void BuildSection_Appearance()
    {
        var p = CreateSection("appearance"); int y = 0; AddHeader(p.Content, Lang.Get("Appearance"), "", ref y);
        var card1 = AddCard(p.Content, ref y, 448, Lang.Get("Display")); int yy = 44;

        _numGrid = new ModernNumeric(20, 2000) { Width = 120 };
        _numGrid.ValueChanged += (s, e) => { _draft.GridSize = (int)_numGrid.Value; LivePreviewRequested?.Invoke(_draft); };
        yy = AddRow(card1, Lang.Get("GridSize"), _numGrid, yy);

        _numTitleH = new ModernNumeric(16, 100) { Width = 120 };
        _numTitleH.ValueChanged += (s, e) => { _draft.TitleBarHeight = (int)_numTitleH.Value; LivePreviewRequested?.Invoke(_draft); };
        yy = AddRow(card1, Lang.Get("TitleHeight"), _numTitleH, yy);

        _numTitleFont = new ModernNumeric(6, 30) { Width = 120 }; yy = AddRow(card1, Lang.Get("TitleFont"), _numTitleFont, yy);

        _tglGrid = new ToggleSwitch();
        _tglGrid.CheckedChanged += (s, e) => { _draft.ShowGrid = _tglGrid.Checked; LivePreviewRequested?.Invoke(_draft); };
        yy = AddRow(card1, Lang.Get("Grid"), _tglGrid, yy);

        _tglDotGrid = new ToggleSwitch();
        _tglDotGrid.CheckedChanged += (s, e) => { _draft.DotGrid = _tglDotGrid.Checked; LivePreviewRequested?.Invoke(_draft); };
        yy = AddRow(card1, Lang.Get("DotGrid"), _tglDotGrid, yy);

        _tglHud = new ToggleSwitch();
        _tglHud.CheckedChanged += (s, e) => { _draft.ShowHUD = _tglHud.Checked; LivePreviewRequested?.Invoke(_draft); };
        yy = AddRow(card1, Lang.Get("ShowHUD"), _tglHud, yy);

        _tglMinimap = new ToggleSwitch();
        _tglMinimap.CheckedChanged += (s, e) => { _draft.ShowMinimap = _tglMinimap.Checked; LivePreviewRequested?.Invoke(_draft); };
        yy = AddRow(card1, Lang.Get("ShowMinimap"), _tglMinimap, yy);

        _tglLabels = new ToggleSwitch(); yy = AddRow(card1, Lang.Get("FileLabels"), _tglLabels, yy);

        var card2 = AddCard(p.Content, ref y, 208, Lang.Get("Colors")); yy = 44;
        _swBg = new ColorSwatch { Width = 80, Height = 28 }; _swBg.Click += (s, e) => PickColor(_swBg); yy = AddRow(card2, Lang.Get("BgColor2"), _swBg, yy);
        _swGrid = new ColorSwatch { Width = 80, Height = 28 }; _swGrid.Click += (s, e) => PickColor(_swGrid); yy = AddRow(card2, Lang.Get("GridColor"), _swGrid, yy);
        _swAxis = new ColorSwatch { Width = 80, Height = 28 }; _swAxis.Click += (s, e) => PickColor(_swAxis); yy = AddRow(card2, Lang.Get("AxisColor"), _swAxis, yy);
    }

    private void BuildSection_Windows()
    {
        var p = CreateSection("windows"); int y = 0; AddHeader(p.Content, Lang.Get("Windows"), "", ref y);
        var card = AddCard(p.Content, ref y, 400, Lang.Get("Behavior")); int yy = 44;
        _tglSnapGrid = new ToggleSwitch(); yy = AddRow(card, Lang.Get("SnapGrid"), _tglSnapGrid, yy);
        _tglSnapWin = new ToggleSwitch(); yy = AddRow(card, Lang.Get("SnapWin"), _tglSnapWin, yy);
        _tglSnapScreen = new ToggleSwitch(); yy = AddRow(card, Lang.Get("SnapScreen"), _tglSnapScreen, yy);
        _numSnapTol = new ModernNumeric(2, 100) { Width = 120 }; yy = AddRow(card, Lang.Get("SnapTol"), _numSnapTol, yy);
        _numDefW = new ModernNumeric(200, 4000) { Width = 120 }; yy = AddRow(card, Lang.Get("WinW"), _numDefW, yy);
        _numDefH = new ModernNumeric(150, 4000) { Width = 120 }; yy = AddRow(card, Lang.Get("WinH"), _numDefH, yy);
        _numAnimSpeed = new ModernNumeric(1, 10) { Width = 120 }; yy = AddRow(card, Lang.Get("AnimSpeed"), _numAnimSpeed, yy);
    }

    private void BuildSection_Wallpaper()
    {
        var p = CreateSection("wallpaper"); int y = 0; AddHeader(p.Content, Lang.Get("Wallpaper"), "", ref y);
        var card = AddCard(p.Content, ref y, 252, Lang.Get("Wallpaper")); int yy = 44;

        card.Controls.Add(new Label
        {
            Text = Lang.Get("WallFolder"),
            Font = Sx.FontBody,
            ForeColor = Sx.TextPrimary,
            BackColor = Sx.CardDark,
            Location = new Point(20, yy),
            Size = new Size(card.Width - 360, 44),
            TextAlign = ContentAlignment.MiddleLeft,
            AutoSize = false,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
        });

        _txtWall = new ModernTextBox { Width = 260, Location = new Point(card.Width - 260 - 20, yy + 6) }; _txtWall.Anchor = AnchorStyles.Top | AnchorStyles.Right; card.Controls.Add(_txtWall);
        _btnBrowseWall = new RoundButton { Text = "...", Width = 40, Height = 32, Location = new Point(card.Width - 260 - 70, yy + 6) }; _btnBrowseWall.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _btnBrowseWall.Click += (s, e) => { using var dlg = new FolderBrowserDialog(); if (dlg.ShowDialog() == DialogResult.OK) _txtWall.Text = dlg.SelectedPath; }; card.Controls.Add(_btnBrowseWall);
        yy += 44;

        _tglSlideshow = new ToggleSwitch(); yy = AddRow(card, Lang.Get("Slideshow"), _tglSlideshow, yy);
        _numSlideshow = new ModernNumeric(1, 3600) { Width = 120 }; yy = AddRow(card, Lang.Get("Interval"), _numSlideshow, yy);

        _cmbWallMode = new ModernCombo(new[] { "Fill", "Fit", "Center", "Stretch", "Tile" }) { Width = 220 };
        _cmbWallMode.SelectedIndexChanged += (s, e) => { _draft.WallpaperMode = (WallpaperMode)_cmbWallMode.SelectedIndex; LivePreviewRequested?.Invoke(_draft); };
        yy = AddRow(card, Lang.Get("Mode"), _cmbWallMode, yy);
    }

    private void BuildSection_Hotkeys()
    {
        var p = CreateSection("hotkeys"); int y = 0; AddHeader(p.Content, Lang.Get("Hotkeys"), Lang.Get("HotkeysTitle"), ref y);
        var card = AddCard(p.Content, ref y, 352, Lang.Get("HotkeysCard")); int yy = 44;
        string[] keys = { "MinimizeKey", "ZoomToFitAllKey", "NextWallpaperKey", "ToggleGridKey", "RefreshKey", "SaveLayoutKey" };
        string[] labels = { Lang.Get("MinimizeGlobal"), Lang.Get("ZoomFit"), Lang.Get("NextBg"), Lang.Get("ToggleGrid"), Lang.Get("Refresh"), Lang.Get("SaveLayout") };

        for (int i = 0; i < keys.Length; i++)
        {
            var mtb = new ModernTextBox { Width = 140 };
            mtb.Inner.ReadOnly = true;
            mtb.Inner.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.ControlKey || e.KeyCode == Keys.ShiftKey || e.KeyCode == Keys.Menu) { e.SuppressKeyPress = true; return; }

                Keys k = e.KeyCode;
                if (e.Control) k |= Keys.Control;
                if (e.Shift) k |= Keys.Shift;
                if (e.Alt) k |= Keys.Alt;

                bool isFuncKey = ((int)e.KeyCode & 0xFF) is >= 0x70 and <= 0x87;
                if (!e.Control && !e.Shift && !e.Alt && !isFuncKey && ReservedKeys.Contains(e.KeyCode))
                {
                    e.SuppressKeyPress = true;
                    return;
                }

                mtb.Text = k.ToString();
                e.SuppressKeyPress = true;
            };
            _hotkeys[keys[i]] = mtb.Inner;
            yy = AddRow(card, labels[i], mtb, yy);
        }
    }

    private void BuildSection_Performance()
    {
        var p = CreateSection("performance"); int y = 0; AddHeader(p.Content, Lang.Get("Performance"), "", ref y);
        var card1 = AddCard(p.Content, ref y, 256, Lang.Get("Rendering")); int yy = 44;
        _tglGpu = new ToggleSwitch(); yy = AddRow(card1, Lang.Get("GpuCache"), _tglGpu, yy);
        _tglThrottle = new ToggleSwitch(); yy = AddRow(card1, Lang.Get("Throttle"), _tglThrottle, yy);
        _tglAutoSave = new ToggleSwitch(); yy = AddRow(card1, Lang.Get("AutoSavePos"), _tglAutoSave, yy);
        _numAutoSave = new ModernNumeric(5, 600) { Width = 120 }; yy = AddRow(card1, Lang.Get("Interval"), _numAutoSave, yy);

        var card2 = AddCard(p.Content, ref y, 280, Lang.Get("HiddenProcs"));
        _lstBlacklist = new ListBox { Location = new Point(20, 68), Size = new Size(400, 180), BackColor = Color.FromArgb(35, 35, 35), ForeColor = Color.White, BorderStyle = BorderStyle.None, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right }; card2.Controls.Add(_lstBlacklist);
        _txtNewProc = new ModernTextBox { Width = 180, Location = new Point(card2.Width - 200, 68) }; _txtNewProc.Anchor = AnchorStyles.Top | AnchorStyles.Right; card2.Controls.Add(_txtNewProc);
        _btnAddProc = new RoundButton { Text = Lang.Get("Add"), Width = 180, Height = 32, Location = new Point(card2.Width - 200, 108) }; _btnAddProc.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _btnAddProc.Click += (s, e) => { string n = _txtNewProc.Text.Trim().ToLowerInvariant(); if (!string.IsNullOrEmpty(n) && !_lstBlacklist.Items.Contains(n)) _lstBlacklist.Items.Add(n); _txtNewProc.Text = ""; }; card2.Controls.Add(_btnAddProc);
        _btnRemoveProc = new RoundButton { Text = Lang.Get("Remove"), Width = 180, Height = 32, Location = new Point(card2.Width - 200, 148) }; _btnRemoveProc.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _btnRemoveProc.Click += (s, e) => { if (_lstBlacklist.SelectedItem != null) _lstBlacklist.Items.Remove(_lstBlacklist.SelectedItem); }; card2.Controls.Add(_btnRemoveProc);
    }

    private void PickColor(ColorSwatch swatch)
    {
        using var dlg = new ModernColorDialog { Color = swatch.SelectedColor };
        if (dlg.ShowDialog(this) == DialogResult.OK)
        {
            swatch.SelectedColor = dlg.Color;
            swatch.Invalidate();
            if (swatch == _swBg) _draft.BgColor = dlg.Color;
            if (swatch == _swGrid) _draft.GridColor = dlg.Color;
            if (swatch == _swAxis) _draft.AxisColor = dlg.Color;
            LivePreviewRequested?.Invoke(_draft);
        }
    }

    private void LoadFromDraft()
    {
        _loading = true;
        try
        {
            _cmbTheme.SelectedIndex = (int)_draft.Theme; _tglAutoTheme.Checked = _draft.AutoTheme; _cmbDropAction.SelectedIndex = _draft.FileDropAction == DropAction.OpenFile ? 0 : 1; _tglConfirmExe.Checked = _draft.ConfirmBeforeRunExe; _tglExitToTray.Checked = _draft.ExitToTray; _tglStartMin.Checked = _draft.StartMinimizedToTray; _tglAutoStart.Checked = _draft.AutoStartWithWindows;
            _numGrid.Value = Math.Clamp(_draft.GridSize, 20, 2000); _numTitleH.Value = Math.Clamp(_draft.TitleBarHeight, 16, 100); _numTitleFont.Value = Math.Clamp(_draft.TitleFontSize, 6, 30); _tglGrid.Checked = _draft.ShowGrid; _tglDotGrid.Checked = _draft.DotGrid; _tglHud.Checked = _draft.ShowHUD; _tglMinimap.Checked = _draft.ShowMinimap; _tglLabels.Checked = _draft.ShowFileLabels;
            _swBg.SelectedColor = _draft.BgColor; _swGrid.SelectedColor = _draft.GridColor; _swAxis.SelectedColor = _draft.AxisColor;
            _tglSnapGrid.Checked = _draft.SnapToGrid; _tglSnapWin.Checked = _draft.SnapToWindows; _tglSnapScreen.Checked = _draft.SnapToScreen; _numSnapTol.Value = Math.Clamp(_draft.SnapTolerance, 2, 100); _numDefW.Value = Math.Clamp(_draft.DefaultWindowWidth, 200, 4000); _numDefH.Value = Math.Clamp(_draft.DefaultWindowHeight, 150, 4000); _numAnimSpeed.Value = Math.Clamp(_draft.AnimationSpeed, 1, 10);
            _txtWall.Text = _draft.WallpaperFolder; _tglSlideshow.Checked = _draft.SlideshowEnabled; _numSlideshow.Value = Math.Clamp(_draft.SlideshowIntervalSeconds, 1, 3600); _cmbWallMode.SelectedIndex = (int)_draft.WallpaperMode;
            _hotkeys["MinimizeKey"].Text = _draft.MinimizeKey.ToString(); _hotkeys["ZoomToFitAllKey"].Text = _draft.ZoomToFitAllKey.ToString(); _hotkeys["NextWallpaperKey"].Text = _draft.NextWallpaperKey.ToString(); _hotkeys["ToggleGridKey"].Text = _draft.ToggleGridKey.ToString(); _hotkeys["RefreshKey"].Text = _draft.RefreshKey.ToString(); _hotkeys["SaveLayoutKey"].Text = _draft.SaveLayoutKey.ToString();
            _tglGpu.Checked = _draft.UseGpuRenderer; _tglThrottle.Checked = _draft.ThrottleThumbnailsWhilePanning; _tglAutoSave.Checked = _draft.AutoSaveLayout; _numAutoSave.Value = Math.Clamp(_draft.AutoSaveLayoutIntervalSeconds, 5, 600);
            _lstBlacklist.Items.Clear(); foreach (var p in _draft.BlacklistedProcesses) _lstBlacklist.Items.Add(p);
        }
        finally { _loading = false; }
    }

    private bool TryParseHotkey(string key, out Keys value)
    {
        string text = _hotkeys[key].Text;
        if (!Enum.TryParse(text, out value) || value == Keys.None)
        {
            MessageBox.Show($"Invalid key for '{key}'.", Lang.Get("Error"));
            return false;
        }

        bool isFuncKey = ((int)value & 0xFF) is >= 0x70 and <= 0x87;
        bool hasModifier = (value & (Keys.Control | Keys.Shift | Keys.Alt)) != 0;
        if (!hasModifier && !isFuncKey)
        {
            MessageBox.Show($"Key '{value}' without modifier is blocked. Add Ctrl/Shift/Alt or choose F-key.", Lang.Get("Error"));
            return false;
        }
        return true;
    }

    private void SaveAndClose()
    {
        if (!TryParseHotkey("MinimizeKey", out var k1) || !TryParseHotkey("ZoomToFitAllKey", out var k2) || !TryParseHotkey("NextWallpaperKey", out var k3) || !TryParseHotkey("ToggleGridKey", out var k4) || !TryParseHotkey("RefreshKey", out var k5) || !TryParseHotkey("SaveLayoutKey", out var k6)) return;

        if (new HashSet<Keys> { k1, k2, k3, k4, k5, k6 }.Count != 6)
        {
            MessageBox.Show(Lang.Get("HotkeyConflict"));
            return;
        }

        _draft.Theme = (AppTheme)_cmbTheme.SelectedIndex; _draft.AutoTheme = _tglAutoTheme.Checked; _draft.FileDropAction = _cmbDropAction.SelectedIndex == 0 ? DropAction.OpenFile : DropAction.OpenFolder; _draft.ConfirmBeforeRunExe = _tglConfirmExe.Checked; _draft.ExitToTray = _tglExitToTray.Checked; _draft.StartMinimizedToTray = _tglStartMin.Checked; _draft.AutoStartWithWindows = _tglAutoStart.Checked;
        _draft.GridSize = (int)_numGrid.Value; _draft.TitleBarHeight = (int)_numTitleH.Value; _draft.TitleFontSize = (int)_numTitleFont.Value; _draft.ShowGrid = _tglGrid.Checked; _draft.DotGrid = _tglDotGrid.Checked; _draft.ShowHUD = _tglHud.Checked; _draft.ShowMinimap = _tglMinimap.Checked; _draft.ShowFileLabels = _tglLabels.Checked;
        _draft.BgColor = _swBg.SelectedColor; _draft.GridColor = _swGrid.SelectedColor; _draft.AxisColor = _swAxis.SelectedColor;
        _draft.SnapToGrid = _tglSnapGrid.Checked; _draft.SnapToWindows = _tglSnapWin.Checked; _draft.SnapToScreen = _tglSnapScreen.Checked; _draft.SnapTolerance = (int)_numSnapTol.Value; _draft.DefaultWindowWidth = (int)_numDefW.Value; _draft.DefaultWindowHeight = (int)_numDefH.Value; _draft.AnimationSpeed = (int)_numAnimSpeed.Value;
        _draft.WallpaperFolder = _txtWall.Text; _draft.SlideshowEnabled = _tglSlideshow.Checked; _draft.SlideshowIntervalSeconds = (int)_numSlideshow.Value; _draft.WallpaperMode = (WallpaperMode)_cmbWallMode.SelectedIndex;
        _draft.MinimizeKey = k1; _draft.ZoomToFitAllKey = k2; _draft.NextWallpaperKey = k3; _draft.ToggleGridKey = k4; _draft.RefreshKey = k5; _draft.SaveLayoutKey = k6;
        _draft.UseGpuRenderer = _tglGpu.Checked; _draft.ThrottleThumbnailsWhilePanning = _tglThrottle.Checked; _draft.AutoSaveLayout = _tglAutoSave.Checked; _draft.AutoSaveLayoutIntervalSeconds = (int)_numAutoSave.Value;
        _draft.BlacklistedProcesses = _lstBlacklist.Items.Cast<string>().ToList(); _draft.LastSettingsTab = _currentSection switch { "general" => 0, "appearance" => 1, "windows" => 2, "wallpaper" => 3, "hotkeys" => 4, "performance" => 5, _ => 0 };

        Result = _draft; DialogResult = DialogResult.OK; Close();
    }
}