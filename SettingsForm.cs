using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace EndlessDesktop;

public class SettingsForm : Form
{
    public CanvasSettings Result { get; private set; }
    public event Action<CanvasSettings>? LivePreviewRequested;

    private static readonly string[] SectionKeys =
        { "general", "appearance", "windows", "wallpaper", "hotkeys", "performance", "weather", "mods" };

    private CanvasSettings _draft;
    private readonly string _baseline;
    private readonly List<Action> _reload = new();
    private readonly Dictionary<string, Panel> _sections = new();
    private readonly List<RoundButton> _nav = new();
    private readonly Panel _host = new() { Dock = DockStyle.Fill, BackColor = Sx.BgDark };
    private readonly List<HotkeyBox> _hotkeys = new();
    private ListBox _blacklist = null!, _mods = null!;
    private Label _weatherStatus = null!, _modsStatus = null!;
    private Label _modsEmpty = null!;
    // Локализованные названия режимов обоев (раньше был голый «Fill»).
    private static string[] ModeNames => new[]
    {
        Lang.Tr("Заполнение", "Fill"),
        Lang.Tr("Вписать", "Fit"),
        Lang.Tr("По центру", "Center"),
        Lang.Tr("Растянуть", "Stretch"),
        Lang.Tr("Плитка", "Tile"),
    };
    private bool _loading;
    private string _current = "general";

    public SettingsForm(CanvasSettings settings)
    {
        _draft = settings.Clone();
        Result = _draft;
        _baseline = JsonSerializer.Serialize(_draft);

        FormBorderStyle = FormBorderStyle.None;
        Size = new Size(960, 700);
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Sx.BgDark;
        Font = Sx.FontBody;
        TopMost = true;
        ShowInTaskbar = false;
        KeyPreview = true;
        DialogHelpers.EnableFadeIn(this);

        BuildUi();
        Reload();

        Load += (s, e) =>
        {
            DialogHelpers.ApplyRoundedCorners(this);
            ShowSection(SectionKeys[Math.Clamp(_draft.LastSettingsTab, 0, SectionKeys.Length - 1)]);
        };
        KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); } };
        FormClosing += OnClosingCheck;
    }

    // ═══════════════════════════════════════════════════════════
    //  Каркас
    // ═══════════════════════════════════════════════════════════

    private void BuildUi()
    {
        var sidebar = new Panel { Dock = DockStyle.Left, Width = 210, BackColor = Sx.SidebarDark, Padding = new Padding(10, 14, 10, 10) };
        var nav = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Sx.SidebarDark };

        string[] titles =
        {
            Lang.Get("General"), Lang.Get("Appearance"), Lang.Get("Windows"), Lang.Get("Wallpaper"),
            Lang.Get("Hotkeys"), Lang.Get("Performance"), Lang.Get("Weather"), Lang.Get("Marketplace")
        };

        for (int i = 0; i < SectionKeys.Length; i++)
        {
            string key = SectionKeys[i];
            var b = new RoundButton { Text = titles[i], Width = 186, Height = 38, Margin = new Padding(0, 0, 0, 6), Tag = key };
            b.Click += (s, e) => ShowSection((string)((RoundButton)s!).Tag!);
            _nav.Add(b);
            nav.Controls.Add(b);
        }
        sidebar.Controls.Add(nav);

        BuildGeneral(); BuildAppearance(); BuildWindows(); BuildWallpaper();
        BuildHotkeys(); BuildPerformance(); BuildWeather(); BuildMods();

        var footer = DialogHelpers.CreateFooter(this, SaveAndClose, ResetDefaults);
        Controls.Add(_host);
        Controls.Add(sidebar);
        Controls.Add(footer);
        Controls.Add(DialogHelpers.CreateTitleBar(this, Lang.Get("Settings")));
    }

    private void ShowSection(string key)
    {
        _current = key;
        foreach (var kv in _sections) kv.Value.Visible = kv.Key == key;
        foreach (var b in _nav) b.Variant = (string)b.Tag! == key ? RoundButton.Style.Primary : RoundButton.Style.Secondary;
        if (key == "mods") _ = RefreshModsListAsync();
    }

    private CustomScrollPanel Section(string key)
    {
        var wrap = new Panel { Dock = DockStyle.Fill, Visible = false, BackColor = Sx.BgDark };
        var scroll = new CustomScrollPanel { Dock = DockStyle.Fill, BackColor = Sx.BgDark };
        // Отступ снизу: последняя карточка не упирается в футер.
        scroll.BottomPadding = 80;
        wrap.Controls.Add(scroll);
        _sections[key] = wrap;
        _host.Controls.Add(wrap);
        return scroll;
    }

    private static void Header(Panel p, string title, string hint, ref int y)
    {
        p.Controls.Add(new Label { Text = title, Font = Sx.FontHeader, ForeColor = Sx.TextPrimary, BackColor = Sx.BgDark, Location = new Point(24, y), AutoSize = true });
        y += 36;
        if (hint.Length > 0)
        {
            p.Controls.Add(new Label { Text = hint, Font = Sx.FontSmall, ForeColor = Sx.TextMuted, BackColor = Sx.BgDark, Location = new Point(24, y), AutoSize = true, MaximumSize = new Size(640, 0) });
            y += 28;
        }
        y += 16;
    }

    private static Panel Card(Panel p, ref int y, int height, string title)
    {
        var c = new Panel { Location = new Point(24, y), Width = Math.Max(340, p.Width - 60), Height = height, BackColor = Sx.CardDark, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
        c.Paint += (s, e) => { using var pen = new Pen(Sx.BorderDark); e.Graphics.DrawRectangle(pen, 0, 0, c.Width - 1, c.Height - 1); };
        c.Controls.Add(new Label { Text = title, Font = Sx.FontSubheader, ForeColor = Sx.TextMuted, BackColor = Sx.CardDark, Location = new Point(16, 12), AutoSize = true });
        p.Controls.Add(c);
        y += height + 16;
        return c;
    }

    /// Единая сетка строки: label слева, контрол справа (правый край карточки).
    private static int Row(Panel card, string label, Control ctl, int y)
    {
        card.Controls.Add(new Label { Text = label, ForeColor = Sx.TextPrimary, BackColor = Sx.CardDark, Location = new Point(16, y + 6), AutoSize = true, MaximumSize = new Size(340, 0) });
        ctl.Location = new Point(card.Width - ctl.Width - 16, y);
        ctl.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        card.Controls.Add(ctl);
        return y + 44;
    }

    private static int RowLeft(Panel card, string label, Control ctl, int y)
    {
        card.Controls.Add(new Label { Text = label, ForeColor = Sx.TextPrimary, BackColor = Sx.CardDark, Location = new Point(16, y + 6), AutoSize = true, MaximumSize = new Size(340, 0) });
        ctl.Location = new Point(16, y);
        card.Controls.Add(ctl);
        return y + 44;
    }

    private void Preview() { if (!_loading) LivePreviewRequested?.Invoke(_draft); }
    private void Reload() { _loading = true; foreach (var a in _reload) a(); _loading = false; }

    /// Список CSS-тем: первая строка — «встроенная», дальше файлы из папки тем.
    private static string[] CssThemeNames()
    {
        var names = new List<string> { Lang.Tr("Встроенная", "Built-in") };
        names.AddRange(CssTheme.Available());
        return names.ToArray();
    }

    private int CssThemeIndex()
    {
        var names = CssTheme.Available();
        int i = names.FindIndex(n => string.Equals(n, _draft.CssThemeName, StringComparison.OrdinalIgnoreCase));
        return i < 0 ? 0 : i + 1;
    }

    // ═══════════════════════════════════════════════════════════
    //  Фабрики контролов (каждый сам пишет в _draft и умеет перечитать)
    // ═══════════════════════════════════════════════════════════

    private ToggleSwitch Tgl(Func<bool> get, Action<bool> set, bool preview = true)
    {
        var t = new ToggleSwitch { Checked = get() };
        t.CheckedChanged += (s, e) => { if (_loading) return; set(t.Checked); if (preview) Preview(); };
        _reload.Add(() => t.Checked = get());
        return t;
    }

    private ModernNumeric Num(decimal min, decimal max, Func<decimal> get, Action<decimal> set, bool preview = true, int w = 110)
    {
        var n = new ModernNumeric(min, max) { Width = w };
        n.Value = Math.Clamp(get(), min, max);
        n.ValueChanged += (s, e) => { if (_loading) return; set(n.Value); if (preview) Preview(); };
        _reload.Add(() => n.Value = Math.Clamp(get(), min, max));
        return n;
    }

    private ColorSwatch Swatch(Func<Color> get, Action<Color> set, bool preview = true)
    {
        var s = new ColorSwatch { Width = 80, Height = 28, SelectedColor = get() };
        s.Click += (a, b) =>
        {
            using var d = new ModernColorDialog { Color = s.SelectedColor };
            if (d.ShowDialog(this) != DialogResult.OK) return;
            s.SelectedColor = d.Color;
            set(d.Color);
            if (preview) Preview();
        };
        _reload.Add(() => s.SelectedColor = get());
        return s;
    }

    private ModernCombo Combo(string[] items, Func<int> get, Action<int> set, bool preview = true, int w = 200)
    {
        var c = new ModernCombo(items) { Width = w };
        c.SelectedIndex = Math.Clamp(get(), 0, items.Length - 1);
        c.SelectedIndexChanged += (s, e) => { if (_loading) return; set(c.SelectedIndex); if (preview) Preview(); };
        _reload.Add(() => c.SelectedIndex = Math.Clamp(get(), 0, items.Length - 1));
        return c;
    }

    private TextField TextFieldRow(Func<string> get, Action<string> set, int w = 240, bool preview = false)
    {
        var t = new TextField { Width = w, Text = get() };
        t.TextChanged += (s, e) => { if (_loading) return; set(t.Text); if (preview) Preview(); };
        _reload.Add(() => t.Text = get());
        return t;
    }

    private HotkeyBox Hotkey(Func<Keys> get, Action<Keys> set)
    {
        var h = new HotkeyBox { Width = 220, Value = get() };
        h.ValueChanged += (s, e) => { if (!_loading) set(h.Value); };
        _reload.Add(() => h.Value = get());
        _hotkeys.Add(h);
        return h;
    }

    private static RoundButton Btn(string text, int w, Action onClick)
    {
        var b = new RoundButton { Text = text, Width = w, Height = 32 };
        b.Click += (s, e) => onClick();
        return b;
    }

    // ═══════════════════════════════════════════════════════════
    //  Секции
    // ═══════════════════════════════════════════════════════════

    private void BuildGeneral()
    {
        var p = Section("general"); int y = 16;
        Header(p.Content, Lang.Get("General"), Lang.Get("RestartRequired"), ref y);

        var c1 = Card(p.Content, ref y, 276, Lang.Tr("Язык и тема", "Language and theme")); int r = 44;
        r = Row(c1, Lang.Get("Language"),
            Combo(Lang.Codes.Select(c => c.Title).ToArray(),
                  () => Array.FindIndex(Lang.Codes, c => c.Code == _draft.Language),
                  i => _draft.Language = Lang.Codes[Math.Max(0, i)].Code, false), r);
        r = Row(c1, Lang.Get("Theme"),
            Combo(new[] { "Dark", "Light", "Dracula", "Nord", "Cyberpunk", "Solarized" },
                  () => (int)_draft.Theme,
                  i => { _draft.Theme = (AppTheme)i; _draft.ApplyThemeDefaults(); Reload(); }), r);
        r = Row(c1, Lang.Tr("Тема сообщества (CSS)", "Community theme (CSS)"),
            Combo(CssThemeNames(), () => CssThemeIndex(), i => _draft.CssThemeName = i <= 0 ? "" : CssTheme.Available()[i - 1]), r);

        var openThemes = Btn(Lang.Tr("Папка тем", "Themes folder"), 150, () =>
        {
            CssTheme.WriteExampleIfMissing();
            try { Process.Start("explorer.exe", CssTheme.ThemesFolder); } catch { }
        });
        r = Row(c1, Lang.Get("AutoTheme"), Tgl(() => _draft.AutoTheme, v =>
        {
            _draft.AutoTheme = v;
            if (v) { _draft.Theme = CanvasSettings.DetectWindowsTheme(); _draft.ApplyThemeDefaults(); Reload(); }
        }), r);
        // Отдельная FormRow под «Авто-тема»: раньше кнопка висела на подписи и наезжала.
        openThemes.Location = new Point(16, r);
        c1.Controls.Add(openThemes);

        var c2 = Card(p.Content, ref y, 264, Lang.Tr("Поведение", "Behavior")); r = 44;
        r = Row(c2, Lang.Get("DoubleClick"),
            Combo(new[] { Lang.Get("OpenFile"), Lang.Get("ShowInExplorer") },
                  () => (int)_draft.FileDropAction, i => _draft.FileDropAction = (DropAction)i, false), r);
        r = Row(c2, Lang.Get("AskExe"), Tgl(() => _draft.ConfirmBeforeRunExe, v => _draft.ConfirmBeforeRunExe = v, false), r);
        r = Row(c2, Lang.Get("HideTray"), Tgl(() => _draft.ExitToTray, v => _draft.ExitToTray = v, false), r);
        r = Row(c2, Lang.Get("StartTray"), Tgl(() => _draft.StartMinimizedToTray, v => _draft.StartMinimizedToTray = v, false), r);
        r = Row(c2, Lang.Get("AutoStart"), Tgl(() => _draft.AutoStartWithWindows, v => _draft.AutoStartWithWindows = v, false), r);

        var c3 = Card(p.Content, ref y, 100, Lang.Get("Export") + " / " + Lang.Get("Import"));
        var exp = Btn(Lang.Get("Export"), 140, Export); exp.Location = new Point(16, 44);
        var imp = Btn(Lang.Get("Import"), 140, Import); imp.Location = new Point(166, 44);
        var open = Btn("%AppData%", 140, () => { try { Process.Start("explorer.exe", AppPaths.Root); } catch { } });
        open.Location = new Point(316, 44);
        c3.Controls.AddRange(new Control[] { exp, imp, open });
    }

    private void BuildAppearance()
    {
        var p = Section("appearance"); int y = 16;
        Header(p.Content, Lang.Get("Appearance"), "", ref y);

        var c1 = Card(p.Content, ref y, 176, Lang.Get("Colors")); int r = 44;
        r = Row(c1, Lang.Get("BgColor2"), Swatch(() => _draft.BgColor, c => _draft.BgColor = c), r);
        r = Row(c1, Lang.Get("GridColor"), Swatch(() => _draft.GridColor, c => _draft.GridColor = c), r);
        r = Row(c1, Lang.Get("AxisColor"), Swatch(() => _draft.AxisColor, c => _draft.AxisColor = c), r);

        var c2 = Card(p.Content, ref y, 352, Lang.Get("Display")); r = 44;
        r = Row(c2, Lang.Get("GridSize"), Num(20, 2000, () => _draft.GridSize, v => _draft.GridSize = (int)v), r);
        r = Row(c2, Lang.Get("Grid"), Tgl(() => _draft.ShowGrid, v => _draft.ShowGrid = v), r);
        r = Row(c2, Lang.Get("DotGrid"), Tgl(() => _draft.DotGrid, v => _draft.DotGrid = v), r);
        r = Row(c2, Lang.Get("ShowHUD"), Tgl(() => _draft.ShowHUD, v => _draft.ShowHUD = v), r);
        r = Row(c2, Lang.Get("ShowMinimap"), Tgl(() => _draft.ShowMinimap, v => _draft.ShowMinimap = v), r);
        r = Row(c2, Lang.Get("FileLabels"), Tgl(() => _draft.ShowFileLabels, v => _draft.ShowFileLabels = v), r);

        var c3 = Card(p.Content, ref y, 176, Lang.Get("AddWidget")); r = 44;
        r = Row(c3, "Radius", Num(0, 40, () => _draft.WidgetCornerRadius, v => { _draft.WidgetCornerRadius = (int)v; _draft.ApplyRuntimeConfig(); }), r);
        r = Row(c3, "Opacity", Num(40, 255, () => _draft.WidgetOpacity, v => _draft.WidgetOpacity = (int)v), r);
        r = Row(c3, Lang.Get("ShowShadow"), Tgl(() => _draft.ShowWidgetShadow, v => _draft.ShowWidgetShadow = v), r);

        var c4 = Card(p.Content, ref y, 132, Lang.Get("DrawMode")); r = 44;
        r = Row(c4, Lang.Get("Color"), Swatch(() => _draft.DrawingColor, c => _draft.DrawingColor = c, false), r);
        r = Row(c4, Lang.Get("Size"), Num(1, 30, () => (decimal)_draft.DrawingThickness, v => _draft.DrawingThickness = (float)v, false), r);
    }

    private void BuildWindows()
    {
        var p = Section("windows"); int y = 16;
        Header(p.Content, Lang.Get("Windows"), "", ref y);

        var c0 = Card(p.Content, ref y, 176, Lang.Tr("Окна и холст", "Windows and canvas")); int r0 = 44;
        r0 = Row(c0, Lang.Tr("Холст поверх всех окон", "Canvas always on top"),
            Tgl(() => _draft.AlwaysOnTop, v => _draft.AlwaysOnTop = v, false), r0);
        r0 = Row(c0, Lang.Tr("Открытые окна поверх остальных", "Opened windows on top"),
            Tgl(() => _draft.OpenedWindowsOnTop, v => _draft.OpenedWindowsOnTop = v, false), r0);
        r0 = Row(c0, Lang.Tr("Скорость подлёта камеры", "Camera flight speed"),
            Num(1, 20, () => _draft.FlightSpeed, v => _draft.FlightSpeed = (int)v, false), r0);

        var c1 = Card(p.Content, ref y, 220, Lang.Get("Behavior")); int r = 44;
        r = Row(c1, Lang.Get("SnapGrid"), Tgl(() => _draft.SnapToGrid, v => _draft.SnapToGrid = v, false), r);
        r = Row(c1, Lang.Get("SnapWin"), Tgl(() => _draft.SnapToWindows, v => _draft.SnapToWindows = v, false), r);
        r = Row(c1, Lang.Get("SnapScreen"), Tgl(() => _draft.SnapToScreen, v => _draft.SnapToScreen = v, false), r);
        r = Row(c1, Lang.Get("SnapTol"), Num(2, 100, () => _draft.SnapTolerance, v => _draft.SnapTolerance = (int)v, false), r);

        var c2 = Card(p.Content, ref y, 352, Lang.Tr("Заголовки окон", "Window titles")); r = 44;
        r = Row(c2, Lang.Get("TitleHeight"), Tgl(() => _draft.ShowWindowTitleBar, v => _draft.ShowWindowTitleBar = v), r);
        r = Row(c2, Lang.Get("Font"), Tgl(() => _draft.ShowWindowTitleText, v => _draft.ShowWindowTitleText = v), r);
        r = Row(c2, Lang.Get("TitleHeight"), Num(16, 100, () => _draft.TitleBarHeight, v => _draft.TitleBarHeight = (int)v), r);
        r = Row(c2, Lang.Get("TitleFont"), Num(6, 30, () => _draft.TitleFontSize, v => _draft.TitleFontSize = (int)v), r);
        r = Row(c2, Lang.Get("WinW"), Num(200, 7680, () => _draft.DefaultWindowWidth, v => _draft.DefaultWindowWidth = (int)v, false), r);
        r = Row(c2, Lang.Get("WinH"), Num(150, 4320, () => _draft.DefaultWindowHeight, v => _draft.DefaultWindowHeight = (int)v, false), r);

        var c3 = Card(p.Content, ref y, 268, Lang.Get("HiddenProcs"));
        _blacklist = new ListBox
        {
            Location = new Point(16, 44), Size = new Size(360, 160),
            BackColor = Sx.InputBg, ForeColor = Sx.TextPrimary, BorderStyle = BorderStyle.None,
            Font = Sx.FontBody, IntegralHeight = false,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
        };
        _reload.Add(() => { _blacklist.Items.Clear(); foreach (var s in _draft.BlacklistedProcesses) _blacklist.Items.Add(s); });
        c3.Controls.Add(_blacklist);

        var input = new TextField { Width = 200, Location = new Point(16, 214), Placeholder = "process" };
        var add = Btn(Lang.Get("Add"), 90, () =>
        {
            string v = input.Text.Trim().ToLowerInvariant().Replace(".exe", "");
            if (v.Length == 0 || _draft.BlacklistedProcesses.Contains(v)) return;
            _draft.BlacklistedProcesses.Add(v);
            input.Text = "";
            Reload();
        });
        add.Location = new Point(226, 214);
        var rem = Btn(Lang.Get("Remove"), 100, () =>
        {
            if (_blacklist.SelectedItem is string sel) { _draft.BlacklistedProcesses.Remove(sel); Reload(); }
        });
        rem.Location = new Point(326, 214);
        rem.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        c3.Controls.AddRange(new Control[] { input, add, rem });
    }

    private void BuildWallpaper()
    {
        var p = Section("wallpaper"); int y = 16;
        Header(p.Content, Lang.Get("Wallpaper"), "", ref y);

        var c1 = Card(p.Content, ref y, 100, Lang.Get("WallFolder"));
        var folder = TextFieldRow(() => _draft.WallpaperFolder, v => _draft.WallpaperFolder = v, 360);
        // Строка «папка + кнопка…» — контрол под подписью, кнопка справа от поля.
        folder.Location = new Point(16, 44);
        c1.Controls.Add(new Label { Text = Lang.Get("WallFolder"), ForeColor = Sx.TextPrimary, BackColor = Sx.CardDark, Location = new Point(16, 16), AutoSize = true, MaximumSize = new Size(340, 0) });
        var browse = Btn("...", 44, () =>
        {
            // Кастомный диалог (TopMost, без системных хуков): не прячется за холстом и другими окнами.
            using var d = new FolderPickerDialog(_draft.WallpaperFolder, this);
            if (d.ShowDialog(this) != DialogResult.OK) return;
            _draft.WallpaperFolder = d.SelectedPath;
            Reload(); Preview();
        });
        browse.Location = new Point(386, 44);
        browse.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        c1.Controls.AddRange(new Control[] { folder, browse });

        var c2 = Card(p.Content, ref y, 176, Lang.Get("Slideshow")); int r = 44;
        // Заголовок карточки уже дублировал подпись строки — строка без подписи.
        r = RowLeft(c2, "", Tgl(() => _draft.SlideshowEnabled, v => _draft.SlideshowEnabled = v, false), r);
        r = Row(c2, Lang.Get("Interval"), Num(1, 3600, () => _draft.SlideshowIntervalSeconds, v => _draft.SlideshowIntervalSeconds = (int)v, false), r);
        r = Row(c2, Lang.Get("Mode"), Combo(ModeNames,
            () => (int)_draft.WallpaperMode, i => _draft.WallpaperMode = (WallpaperMode)i), r);
    }

    private void BuildHotkeys()
    {
        var p = Section("hotkeys"); int y = 16;
        Header(p.Content, Lang.Get("Hotkeys"), Lang.Get("HotkeysTitle"), ref y);
        var c = Card(p.Content, ref y, 352, Lang.Get("HotkeysCard")); int r = 44;
        r = Row(c, Lang.Get("MinimizeGlobal"), Hotkey(() => _draft.MinimizeKey, k => _draft.MinimizeKey = k), r);
        r = Row(c, Lang.Get("ZoomFit"), Hotkey(() => _draft.ZoomToFitAllKey, k => _draft.ZoomToFitAllKey = k), r);
        r = Row(c, Lang.Get("NextBg"), Hotkey(() => _draft.NextWallpaperKey, k => _draft.NextWallpaperKey = k), r);
        r = Row(c, Lang.Get("ToggleGrid"), Hotkey(() => _draft.ToggleGridKey, k => _draft.ToggleGridKey = k), r);
        r = Row(c, Lang.Get("Refresh"), Hotkey(() => _draft.RefreshKey, k => _draft.RefreshKey = k), r);
        r = Row(c, Lang.Get("SaveLayout"), Hotkey(() => _draft.SaveLayoutKey, k => _draft.SaveLayoutKey = k), r);
        r = Row(c, Lang.Get("SearchPalette"), Hotkey(() => _draft.SearchKey, k => _draft.SearchKey = k), r);
    }

    private void BuildPerformance()
    {
        var p = Section("performance"); int y = 16;
        Header(p.Content, Lang.Get("Performance"), "", ref y);

        var c1 = Card(p.Content, ref y, 176, Lang.Get("Rendering")); int r = 44;
        r = Row(c1, Lang.Get("GpuCache"), Tgl(() => _draft.UseGpuRenderer, v => _draft.UseGpuRenderer = v, false), r);
        r = Row(c1, Lang.Get("Throttle"), Tgl(() => _draft.ThrottleThumbnailsWhilePanning, v => _draft.ThrottleThumbnailsWhilePanning = v, false), r);
        r = Row(c1, Lang.Get("AnimSpeed"), Num(1, 10, () => _draft.AnimationSpeed, v => _draft.AnimationSpeed = (int)v), r);

        var c2 = Card(p.Content, ref y, 132, Lang.Get("AutoSavePos")); r = 44;
        // Заголовок карточки дублировал подпись строки — строка без подписи.
        r = RowLeft(c2, "", Tgl(() => _draft.AutoSaveLayout, v => _draft.AutoSaveLayout = v, false), r);
        r = Row(c2, Lang.Get("Interval"), Num(5, 600, () => _draft.AutoSaveLayoutIntervalSeconds, v => _draft.AutoSaveLayoutIntervalSeconds = (int)v, false), r);
    }

    private void BuildWeather()
    {
        var p = Section("weather"); int y = 16;
        Header(p.Content, Lang.Get("Weather"), "Данные: Open-Meteo. Город ищем по названию, координаты можно править вручную.", ref y);

        var c1 = Card(p.Content, ref y, 264, Lang.Get("Weather")); int r = 44;
        r = Row(c1, Lang.Get("ZoneName"), TextFieldRow(() => _draft.WeatherCity, v => _draft.WeatherCity = v, 240), r);
        r = Row(c1, Lang.Tr("Широта", "Latitude"), Num(-90, 90, () => (decimal)_draft.WeatherLatitude,
            v => { _draft.WeatherLatitude = (double)v; _draft.ApplyRuntimeConfig(); }, false, 130), r);
        r = Row(c1, Lang.Tr("Долгота", "Longitude"), Num(-180, 180, () => (decimal)_draft.WeatherLongitude,
            v => { _draft.WeatherLongitude = (double)v; _draft.ApplyRuntimeConfig(); }, false, 130), r);
        r = Row(c1, Lang.Tr("Ед. температуры (°C/°F)", "Unit (°C/°F)"), Tgl(() => _draft.WeatherFahrenheit, v => { _draft.WeatherFahrenheit = v; _draft.ApplyRuntimeConfig(); }, false), r);

        var find = Btn("" + Lang.Get("Search"), 170, async () => await GeocodeAsync());
        find.Location = new Point(16, r);
        var refresh = Btn(Lang.Get("Refresh"), 140, async () =>
        {
            _draft.ApplyRuntimeConfig();
            WeatherService.ForceRefresh();
            await WeatherService.UpdateAsync();
            _weatherStatus.Text = Lang.Tr("Обновлено: ", "Updated: ") + DateTime.Now.ToString("HH:mm:ss");
        });
        refresh.Location = new Point(196, r);
        c1.Controls.AddRange(new Control[] { find, refresh });

        _weatherStatus = new Label
        {
            Location = new Point(16, r + 40), AutoSize = true, MaximumSize = new Size(600, 0),
            ForeColor = Sx.TextMuted, BackColor = Sx.CardDark, Font = Sx.FontSmall, Text = ""
        };
        c1.Controls.Add(_weatherStatus);
    }

    private async Task GeocodeAsync()
    {
        string name = _draft.WeatherCity.Trim();
        if (name.Length == 0) { _weatherStatus.Text = "Введите название города."; return; }
        _weatherStatus.Text = Lang.Get("Loading");
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
            string url = "https://geocoding-api.open-meteo.com/v1/search?count=1&format=json&name=" + Uri.EscapeDataString(name);
            string json = await http.GetStringAsync(url);
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("results", out var results) || results.GetArrayLength() == 0)
            { _weatherStatus.Text = "Город не найден."; return; }

            var hit = results[0];
            _draft.WeatherLatitude = hit.GetProperty("latitude").GetDouble();
            _draft.WeatherLongitude = hit.GetProperty("longitude").GetDouble();
            string found = hit.GetProperty("name").GetString() ?? name;
            if (hit.TryGetProperty("country", out var country)) found += ", " + country.GetString();
            _draft.WeatherCity = found;
            _draft.ApplyRuntimeConfig();
            Reload();
            _weatherStatus.Text = $"{found}  ·  {_draft.WeatherLatitude:F3}, {_draft.WeatherLongitude:F3}";
            WeatherService.ForceRefresh();
            await WeatherService.UpdateAsync();
        }
        catch (Exception ex)
        {
            Logger.Error("Geocode", ex);
            _weatherStatus.Text = "Ошибка поиска: " + ex.Message;
        }
    }

    private void BuildMods()
    {
        var p = Section("mods"); int y = 16;
        Header(p.Content, Lang.Get("Marketplace"), "Моды — это .cs файлы. Каталог лежит в %AppData%\\EndlessDesktop\\mods.", ref y);

        // Заголовок карточки = «Файл индекса»; дублирующего лейбла больше нет.
        var c1 = Card(p.Content, ref y, 100, Lang.Tr("Файл индекса", "Index file"));
        var url = TextFieldRow(() => _draft.MarketplaceUrl, v => _draft.MarketplaceUrl = v, 420);
        url.Placeholder = Lang.Tr("https://.../index.json", "https://.../index.json");
        url.Location = new Point(16, 44);
        url.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        c1.Controls.Add(url);

        var cUpd = Card(p.Content, ref y, 88, Lang.Tr("Обновления модов", "Mod updates"));
        Row(cUpd, Lang.Tr("Проверять при запуске", "Check on startup"),
            Tgl(() => _draft.AutoCheckModUpdates, v => _draft.AutoCheckModUpdates = v, false), 44);

        var c2 = Card(p.Content, ref y, 340, Lang.Tr("Список модов", "Installed mods"));
        _mods = new ListBox
        {
            Location = new Point(16, 44), Size = new Size(420, 190),
            BackColor = Sx.InputBg, ForeColor = Sx.TextPrimary, BorderStyle = BorderStyle.None,
            Font = Sx.FontBody, IntegralHeight = false,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
        };
        c2.Controls.Add(_mods);
        _modsEmpty = new Label
        {
            Text = Lang.Get("ModsEmpty"), ForeColor = Sx.TextMuted, BackColor = Sx.InputBg,
            Font = Sx.FontBody, AutoSize = false, Size = new Size(420, 40),
            Location = new Point(16, 120), TextAlign = ContentAlignment.MiddleCenter,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Visible = true
        };
        c2.Controls.Add(_modsEmpty);

        var open = Btn("" + Lang.Get("Open"), 130, () => { try { Process.Start("explorer.exe", ModCatalog.Folder); } catch { } });
        open.Location = new Point(16, 286);
        var rescan = Btn(Lang.Get("Refresh"), 130, async () => await RefreshModsListAsync());
        rescan.Location = new Point(156, 286);
        var del = Btn(Lang.Get("Delete"), 130, async () =>
        {
            if (_mods.SelectedItem is not ModRow row) return;
            // Раньше текст сообщения был просто словом «Подтверждение» — теперь спрашиваем по-человечески.
            if (!DialogService.Confirm(this, Lang.Get("Warning"),
                    Lang.Tr($"Удалить мод «{row.Info.Name}»?", $"Delete the mod \u201c{row.Info.Name}\u201d?"),
                    DialogService.Kind.Warning)) return;
            await ModCatalog.DeleteAsync(row.Info.Id);
            await RefreshModsListAsync();
        });
        del.Location = new Point(296, 286);
        del.Variant = RoundButton.Style.Danger;
        c2.Controls.AddRange(new Control[] { open, rescan, del });

        _modsStatus = new Label
        {
            Location = new Point(24, y), AutoSize = true, MaximumSize = new Size(640, 0),
            ForeColor = Sx.TextMuted, BackColor = Sx.BgDark, Font = Sx.FontSmall
        };
        p.Content.Controls.Add(_modsStatus);
    }

    private sealed class ModRow
    {
        public ModInfo Info = null!;
        public override string ToString()
            => $"{Info.Name}   ·   {Info.Author}" + (Info.Error != null ? "   (!) " + Info.Error : "");
    }

    private async Task RefreshModsListAsync()
    {
        if (_mods == null) return;
        _modsStatus.Text = Lang.Get("Loading");
        await ModCatalog.ScanAsync();
        _mods.BeginUpdate();
        _mods.Items.Clear();
        foreach (var m in ModCatalog.All) _mods.Items.Add(new ModRow { Info = m });
        _mods.EndUpdate();
        _modsEmpty.Visible = ModCatalog.All.Count == 0;
        _modsStatus.Text = $"{ModCatalog.All.Count} модов  ·  {ModCatalog.Folder}";
    }

    // ═══════════════════════════════════════════════════════════
    //  Сохранение / сброс / импорт
    // ═══════════════════════════════════════════════════════════

    private void SaveAndClose()
    {
        // Адрес каталога: только https (или http://localhost) — иначе код модов можно подменить по дороге.
        string marketUrl = (_draft.MarketplaceUrl ?? "").Trim();
        if (marketUrl.Length > 0 && !MarketplaceClient.TryParseUrl(marketUrl, out _, out string urlError))
        {
            DialogService.Warning(this, Lang.Get("Warning"), urlError);
            return;
        }
        _draft.MarketplaceUrl = marketUrl;

        var keys = _hotkeys.Select(h => h.Value).ToArray();
        if (keys.Distinct().Count() != keys.Length)
        {
            DialogService.Warning(this, Lang.Get("Warning"), Lang.Get("HotkeyConflict"));
            return;
        }
        foreach (var k in keys)
        {
            int vk = (int)k & 0xFF;
            if (vk is not (>= 0x70 and <= 0x87) && (k & (Keys.Control | Keys.Shift | Keys.Alt)) == 0)
            {
                DialogService.Warning(this, Lang.Get("Warning"), Lang.Get("HotkeysTitle"));
                return;
            }
        }

        _draft.LastSettingsTab = Array.IndexOf(SectionKeys, _current);
        Result = _draft;
        DialogResult = DialogResult.OK;
        Close();
    }

    private void ResetDefaults()
    {
        if (!DialogService.Confirm(this, Lang.Get("Confirm"), Lang.Get("ResetSettings"))) return;

        var fresh = new CanvasSettings
        {
            DroppedFiles = _draft.DroppedFiles,
            Zones = _draft.Zones,
            Widgets = _draft.Widgets,
            Strokes = _draft.Strokes,
            Connections = _draft.Connections,
            Zoom = _draft.Zoom, PanX = _draft.PanX, PanY = _draft.PanY
        };
        _draft = fresh;
        Reload();
        Preview();
    }

    private void Export()
    {
        using var d = new SaveFileDialog { Filter = "JSON|*.json", FileName = "EndlessDesktop-settings.json" };
        if (d.ShowDialog(this) != DialogResult.OK) return;
        try { File.WriteAllText(d.FileName, JsonSerializer.Serialize(_draft, new JsonSerializerOptions { WriteIndented = true })); }
        catch (Exception ex) { DialogService.Error(this, Lang.Get("Error"), ex.Message); }
    }

    private void Import()
    {
        using var d = new OpenFileDialog { Filter = "JSON|*.json" };
        if (d.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            var loaded = JsonSerializer.Deserialize<CanvasSettings>(File.ReadAllText(d.FileName));
            if (loaded == null) return;
            _draft = loaded;
            Reload();
            Preview();
        }
        catch (Exception ex) { DialogService.Error(this, Lang.Get("ErrorFile"), ex.Message); }
    }

    private void OnClosingCheck(object? sender, FormClosingEventArgs e)
    {
        if (DialogResult == DialogResult.OK || e.CloseReason != CloseReason.UserClosing) return;
        if (JsonSerializer.Serialize(_draft) == _baseline) return;
        if (!DialogService.Confirm(this, Lang.Get("Confirm"), Lang.Get("DiscardChanges"))) e.Cancel = true;
    }
}

/// Поле захвата горячей клавиши.
public class HotkeyBox : Control
{
    private Keys _value = Keys.None;
    public Keys Value { get => _value; set { _value = value; Invalidate(); } }
    public event EventHandler? ValueChanged;

    public HotkeyBox()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint
               | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable | ControlStyles.ResizeRedraw, true);
        Height = 32;
        TabStop = true;
        Cursor = Cursors.Hand;
    }

    protected override void OnClick(EventArgs e) { Focus(); base.OnClick(e); }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode is Keys.ControlKey or Keys.ShiftKey or Keys.Menu) return;
        _value = e.KeyData;
        e.Handled = e.SuppressKeyPress = true;
        Invalidate();
        ValueChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        var r = new Rectangle(0, 0, Width - 1, Height - 1);
        using (var path = new System.Drawing.Drawing2D.GraphicsPath())
        {
            DrawHelper.RoundRectInto(path, r, 6);
            using var b = new SolidBrush(Sx.InputBg);
            g.FillPath(b, path);
            using var pen = new Pen(Focused ? Sx.Accent : Sx.BorderDark);
            g.DrawPath(pen, path);
        }
        string text = _value == Keys.None ? "—" : new KeysConverter().ConvertToString(_value) ?? _value.ToString();
        TextRenderer.DrawText(g, text, Sx.FontBody, new Rectangle(10, 0, Width - 18, Height),
            Sx.TextPrimary, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }
}
