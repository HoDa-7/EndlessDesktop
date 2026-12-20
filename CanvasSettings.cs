using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

namespace EndlessDesktop;

public enum AppTheme { Dark, Light, Dracula, Nord, Cyberpunk, Solarized }
public enum DropAction { OpenFile, OpenFolder }
public enum WallpaperMode { Fill, Fit, Center, Stretch, Tile }

public class DroppedFile
{
    public string Path { get; set; } = "";
    public float X { get; set; }
    public float Y { get; set; }
}

public class WorkspaceZone
{
    public string Name { get; set; } = "Zone";
    public float X { get; set; }
    public float Y { get; set; }
    public float W { get; set; } = 600;
    public float H { get; set; } = 400;
    public int ColorArgb { get; set; } = Color.FromArgb(40, 0, 120, 215).ToArgb();
    public string FontName { get; set; } = "Segoe UI";
    public float FontSize { get; set; } = 14f;
    public bool FontBold { get; set; } = true;
    public int TextColorArgb { get; set; } = Color.White.ToArgb();
    [JsonIgnore] public Color Color { get => Color.FromArgb(ColorArgb); set => ColorArgb = value.ToArgb(); }
    [JsonIgnore] public Color TextColor { get => Color.FromArgb(TextColorArgb); set => TextColorArgb = value.ToArgb(); }
}

/// Legacy — только для чтения старых settings.json.
public class SlideObject
{
    public string Type { get; set; } = "Text";
    public string Content { get; set; } = "";
    public int X { get; set; }
    public int Y { get; set; }
    public int W { get; set; } = 150;
    public int H { get; set; } = 50;
    public int ColorArgb { get; set; } = Color.White.ToArgb();
    public string FontName { get; set; } = "Segoe UI";
    public float FontSize { get; set; } = 14f;
    public bool IsBold { get; set; }
    public bool IsItalic { get; set; }
    public bool IsUnderline { get; set; }
    public int Alignment { get; set; }
    [JsonIgnore] public Bitmap? CachedBitmap { get; set; }
}

/// Legacy — мигрирует в мод official.notes.
public class StickyNote
{
    public string Text { get; set; } = "";
    public string Rtf { get; set; } = "";
    public float X { get; set; }
    public float Y { get; set; }
    public float W { get; set; } = 200;
    public float H { get; set; } = 150;
    public int ColorArgb { get; set; } = Color.FromArgb(250, 220, 100).ToArgb();
    public string FontName { get; set; } = "Segoe UI";
    public float FontSize { get; set; } = 12f;
    public int TextColorArgb { get; set; } = Color.FromArgb(30, 30, 30).ToArgb();
    [JsonIgnore] public Color Color { get => Color.FromArgb(ColorArgb); set => ColorArgb = value.ToArgb(); }
    [JsonIgnore] public Color TextColor { get => Color.FromArgb(TextColorArgb); set => TextColorArgb = value.ToArgb(); }
    [JsonIgnore] public List<SlideObject>? CachedObjects { get; set; }
}

public class WidgetData
{
    public string Type { get; set; } = "Clock";
    public string ModId { get; set; } = "";
    public Dictionary<string, string> ModState { get; set; } = new();

    /// Момент добавления на холст (только для анимации появления, не сохраняется).
    [JsonIgnore] public long BornTick;
    public float X { get; set; }
    public float Y { get; set; }
    public float W { get; set; } = 200;
    public float H { get; set; } = 120;
    public int BgColorArgb { get; set; } = Color.FromArgb(200, 30, 30, 35).ToArgb();
    public int TextColorArgb { get; set; } = Color.White.ToArgb();
    public int AccentColorArgb { get; set; } = Color.DodgerBlue.ToArgb();
    public string FontName { get; set; } = "Segoe UI";
    public float FontSize { get; set; } = 12f;
    public bool FontBold { get; set; } = true;
    public bool ShowCpu { get; set; } = true;
    public bool ShowRam { get; set; } = true;
    public bool ShowShadow { get; set; } = true;
    public bool ShowTime { get; set; } = true;
    public bool ShowDate { get; set; } = true;
    public bool ShowDayOfWeek { get; set; } = true;
    public string TimeFormat { get; set; } = "HH:mm";
    public string DateFormat { get; set; } = "dd.MM.yy";
    public string? CustomModCode { get; set; }

    [JsonIgnore] public IWidgetMod? CachedMod { get; set; }
    [JsonIgnore] public string? LoadError { get; set; }
    [JsonIgnore] public bool IsMod => !string.IsNullOrEmpty(ModId) || !string.IsNullOrEmpty(CustomModCode);
    [JsonIgnore] public Color BgColor { get => Color.FromArgb(BgColorArgb); set => BgColorArgb = value.ToArgb(); }
    [JsonIgnore] public Color TextColor { get => Color.FromArgb(TextColorArgb); set => TextColorArgb = value.ToArgb(); }
    [JsonIgnore] public Color AccentColor { get => Color.FromArgb(AccentColorArgb); set => AccentColorArgb = value.ToArgb(); }

    public string Get(string key, string fallback = "")
        => ModState.TryGetValue(key, out var v) && !string.IsNullOrEmpty(v) ? v : fallback;

    public void Set(string key, string value) => ModState[key] = value;

    public WidgetData CloneShallow() => new()
    {
        Type = Type, ModId = ModId, X = X, Y = Y, W = W, H = H,
        BgColorArgb = BgColorArgb, TextColorArgb = TextColorArgb, AccentColorArgb = AccentColorArgb,
        FontName = FontName, FontSize = FontSize, FontBold = FontBold,
        ShowCpu = ShowCpu, ShowRam = ShowRam, ShowShadow = ShowShadow,
        ShowTime = ShowTime, ShowDate = ShowDate, ShowDayOfWeek = ShowDayOfWeek,
        TimeFormat = TimeFormat, DateFormat = DateFormat,
        CustomModCode = CustomModCode, CachedMod = CachedMod, LoadError = LoadError,
        ModState = new Dictionary<string, string>(ModState)
    };
}

public enum StrokeKind { Pen, Highlighter, Line, Arrow, Rect, RoundRect, Ellipse }

public class StrokeData
{
    public StrokeKind Kind { get; set; } = StrokeKind.Pen;

    /// Заливка фигуры (или замкнутого контура) цветом FillColorArgb.
    public bool Fill { get; set; }
    public int FillColorArgb { get; set; } = Color.FromArgb(255, 255, 210, 60).ToArgb();

    public List<PointF> Points { get; set; } = new();
    public int ColorArgb { get; set; } = Color.FromArgb(255, 50, 150).ToArgb();
    public float Thickness { get; set; } = 3f;
    [JsonIgnore] public Color Color { get => Color.FromArgb(ColorArgb); set => ColorArgb = value.ToArgb(); }

    private RectangleF _bounds;
    private int _boundsCount = -1;

    /// Габариты штриха. Кэшируются, пока не добавились новые точки, — нужны, чтобы не рисовать невидимые штрихи.
    public RectangleF GetBounds()
    {
        if (_boundsCount == Points.Count) return _bounds;
        _boundsCount = Points.Count;
        if (Points.Count == 0) return _bounds = RectangleF.Empty;

        float l = float.MaxValue, t = float.MaxValue, r = float.MinValue, b = float.MinValue;
        foreach (var p in Points)
        {
            if (p.X < l) l = p.X;
            if (p.X > r) r = p.X;
            if (p.Y < t) t = p.Y;
            if (p.Y > b) b = p.Y;
        }
        return _bounds = RectangleF.FromLTRB(l, t, r, b);
    }
}

public class WindowConnection
{
    public string SourceTitle { get; set; } = "";
    public string TargetTitle { get; set; } = "";
    public int ColorArgb { get; set; } = Color.FromArgb(200, 96, 205, 255).ToArgb();
    [JsonIgnore] public Color Color { get => Color.FromArgb(ColorArgb); set => ColorArgb = value.ToArgb(); }
}

public class CanvasSettings
{
    /// Последний загруженный экземпляр — удобен для диалогов.
    [JsonIgnore] public static CanvasSettings Current { get; private set; } = new();

    public string Language { get; set; } = "ru";
    public AppTheme Theme { get; set; } = AppTheme.Dark;
    /// Имя CSS-темы из %AppData%\EndlessDesktop\themes (без расширения). Пусто — цвета приложения по умолчанию.
    public string CssThemeName { get; set; } = "";
    public bool AutoTheme { get; set; }
    public int BgColorArgb { get; set; } = Color.FromArgb(20, 20, 25).ToArgb();
    public int GridColorArgb { get; set; } = Color.FromArgb(30, 100, 100, 120).ToArgb();
    public int AxisColorArgb { get; set; } = Color.FromArgb(120, 200, 120, 120).ToArgb();
    public int GridSize { get; set; } = 100;
    public int TitleBarHeight { get; set; } = 32;
    public int TitleFontSize { get; set; } = 10;
    public bool ShowHUD { get; set; } = true;
    public bool ShowGrid { get; set; } = true;
    public bool DotGrid { get; set; }
    public bool ShowFileLabels { get; set; } = true;
    public bool ShowMinimap { get; set; } = true;
    public float HudX { get; set; } = 20f;
    public float HudY { get; set; } = -60f;
    public string WallpaperFolder { get; set; } = "";
    public bool SlideshowEnabled { get; set; }
    public int SlideshowIntervalSeconds { get; set; } = 10;
    public WallpaperMode WallpaperMode { get; set; } = WallpaperMode.Fill;
    public float Zoom { get; set; } = 1f;
    public float PanX { get; set; }
    public float PanY { get; set; }
    public int ZoomToFitMargin { get; set; } = 40;
    public bool SnapToGrid { get; set; }
    public bool SnapToWindows { get; set; }
    public bool SnapToScreen { get; set; } = true;
    public int SnapTolerance { get; set; } = 12;
    public int DefaultWindowWidth { get; set; } = 800;
    public int DefaultWindowHeight { get; set; } = 600;
    public bool ShowWindowTitleBar { get; set; }
    public bool ShowWindowTitleText { get; set; }
    public bool ShowWidgetShadow { get; set; } = true;
    public bool ShowNoteShadow { get; set; } = true;
    public int WidgetOpacity { get; set; } = 200;
    public int WidgetCornerRadius { get; set; } = 12;
    public int DrawingColorArgb { get; set; } = Color.FromArgb(255, 50, 150).ToArgb();
    public float DrawingThickness { get; set; } = 3f;
    public int DrawingTool { get; set; }
    public bool DrawingFill { get; set; }
    public int DrawingFillColorArgb { get; set; } = Color.FromArgb(255, 255, 210, 60).ToArgb();

    // Погода
    public string WeatherCity { get; set; } = "Москва";
    public double WeatherLatitude { get; set; } = 55.7558;
    public double WeatherLongitude { get; set; } = 37.6173;
    public bool WeatherFahrenheit { get; set; }

    // Моды
    public string MarketplaceUrl { get; set; } = "";
    public bool AutoCheckModUpdates { get; set; }

    public DropAction FileDropAction { get; set; } = DropAction.OpenFile;
    public bool ConfirmBeforeRunExe { get; set; } = true;

    public List<DroppedFile> DroppedFiles { get; set; } = new();
    public List<WorkspaceZone> Zones { get; set; } = new();
    public List<StickyNote> Notes { get; set; } = new();
    public List<WidgetData> Widgets { get; set; } = new();
    public List<StrokeData> Strokes { get; set; } = new();
    public List<WindowConnection> Connections { get; set; } = new();
    public List<string> BlacklistedProcesses { get; set; } = new()
        { "shellexperiencehost", "startmenuexperiencehost", "textinputhost", "searchhost", "runtimebroker", "lockapp" };

    public Keys MinimizeKey { get; set; } = Keys.Control | Keys.M;
    public Keys ZoomToFitAllKey { get; set; } = Keys.Control | Keys.D0;
    public Keys NextWallpaperKey { get; set; } = Keys.Control | Keys.N;
    public Keys ToggleGridKey { get; set; } = Keys.Control | Keys.G;
    public Keys RefreshKey { get; set; } = Keys.F5;
    public Keys SaveLayoutKey { get; set; } = Keys.Control | Keys.S;
    public Keys SearchKey { get; set; } = Keys.Control | Keys.K;

    public bool ExitToTray { get; set; } = true;
    public bool StartMinimizedToTray { get; set; }
    public bool AutoStartWithWindows { get; set; }
    public bool AutoSaveLayout { get; set; } = true;
    public int AutoSaveLayoutIntervalSeconds { get; set; } = 30;
    public bool UseGpuRenderer { get; set; } = true;
    public int AnimationSpeed { get; set; } = 6;
    /// Оставлено для совместимости со старыми settings.json; больше не используется
    /// (пропуск кадров превью создавал «отставание окон» — троттлинг убран).
    public bool ThrottleThumbnailsWhilePanning { get; set; }
    public int LastSettingsTab { get; set; }

    /// Холст всегда поверх остальных окон (как оболочка рабочего стола).
    public bool AlwaysOnTop { get; set; }
    /// Окна, открытые «по-настоящему» с холста, тоже поднимаются поверх остальных.
    public bool OpenedWindowsOnTop { get; set; }
    /// Скорость подлёта камеры при открытии окна (множитель).
    public int FlightSpeed { get; set; } = 6;

    [JsonIgnore] public Color BgColor { get => Color.FromArgb(BgColorArgb); set => BgColorArgb = value.ToArgb(); }
    [JsonIgnore] public Color GridColor { get => Color.FromArgb(GridColorArgb); set => GridColorArgb = value.ToArgb(); }
    [JsonIgnore] public Color AxisColor { get => Color.FromArgb(AxisColorArgb); set => AxisColorArgb = value.ToArgb(); }
    [JsonIgnore] public Color DrawingColor { get => Color.FromArgb(DrawingColorArgb); set => DrawingColorArgb = value.ToArgb(); }

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    // ── Темы ────────────────────────────────────────────────────
    public void ApplyThemeDefaults()
    {
        switch (Theme)
        {
            case AppTheme.Dark: BgColor = Color.FromArgb(20, 20, 25); GridColor = Color.FromArgb(30, 100, 100, 120); AxisColor = Color.FromArgb(120, 200, 120, 120); break;
            case AppTheme.Light: BgColor = Color.FromArgb(240, 240, 245); GridColor = Color.FromArgb(40, 150, 150, 150); AxisColor = Color.FromArgb(120, 200, 120, 120); break;
            case AppTheme.Dracula: BgColor = Color.FromArgb(40, 42, 54); GridColor = Color.FromArgb(68, 71, 90); AxisColor = Color.FromArgb(255, 121, 198); break;
            case AppTheme.Nord: BgColor = Color.FromArgb(46, 52, 64); GridColor = Color.FromArgb(76, 86, 106); AxisColor = Color.FromArgb(136, 192, 208); break;
            case AppTheme.Cyberpunk: BgColor = Color.FromArgb(15, 15, 20); GridColor = Color.FromArgb(50, 255, 255, 50); AxisColor = Color.FromArgb(255, 50, 150); break;
            case AppTheme.Solarized: BgColor = Color.FromArgb(0, 43, 54); GridColor = Color.FromArgb(7, 54, 66); AxisColor = Color.FromArgb(38, 139, 210); break;
        }
    }

    public static AppTheme DetectWindowsTheme()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            if (key?.GetValue("AppsUseLightTheme") is int i) return i == 0 ? AppTheme.Dark : AppTheme.Light;
        }
        catch { }
        return AppTheme.Dark;
    }

    private static bool? _autoStartApplied;

    public void ApplyAutoStart()
    {
        // Save() вызывается часто (автосохранение), а реестр нужно трогать только при смене значения.
        if (_autoStartApplied == AutoStartWithWindows) return;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true);
            if (key == null) return;
            if (AutoStartWithWindows)
            {
                var p = Environment.ProcessPath;
                if (!string.IsNullOrEmpty(p)) key.SetValue("EndlessDesktop", $"\"{p}\"");
            }
            else key.DeleteValue("EndlessDesktop", false);
            _autoStartApplied = AutoStartWithWindows;
        }
        catch (Exception ex) { Logger.Error("AutoStart", ex); }
    }

    /// Прокидывает актуальные настройки в рендерер виджетов.
    public void ApplyRuntimeConfig()
        => WeatherService.Configure(WeatherLatitude, WeatherLongitude, WeatherFahrenheit);

    // ── Сохранение / загрузка ───────────────────────────────────
    private static string? _lastSavedJson;
    // Сериализует параллельные Save() (таймер автосохранения + диалог настроек): иначе last-writer-wins
    // гонка на _lastSavedJson/Current.
    private static readonly object _saveLock = new();

    public void Save()
    {
        try
        {
            AppPaths.Init();
            string json = JsonSerializer.Serialize(this, Json);

            lock (_saveLock)
            {
                // Ничего не изменилось с прошлого сохранения — диск не трогаем (автосохранение каждые N секунд).
                if (json != _lastSavedJson || !File.Exists(AppPaths.Settings))
                {
                    RefreshBackup();
                    AppPaths.WriteAtomic(AppPaths.Settings, json);
                    _lastSavedJson = json;
                }

                Current = this;
            }

            ApplyAutoStart();
            ApplyRuntimeConfig();
        }
        catch (Exception ex) { Logger.Error("Settings.Save", ex); }
    }

    /// .bak обновляем не чаще раза в 5 минут и только если текущий файл читается:
    /// раньше повреждённый settings.json при следующем сохранении затирал последнюю хорошую копию.
    private static void RefreshBackup()
    {
        try
        {
            if (!File.Exists(AppPaths.Settings)) return;
            if (File.Exists(AppPaths.SettingsBak) &&
                (DateTime.UtcNow - File.GetLastWriteTimeUtc(AppPaths.SettingsBak)).TotalMinutes < 5) return;
            using var doc = JsonDocument.Parse(File.ReadAllBytes(AppPaths.Settings));
            File.Copy(AppPaths.Settings, AppPaths.SettingsBak, overwrite: true);
        }
        catch { /* текущий файл битый — старую копию не трогаем */ }
    }

    public static CanvasSettings Load()
    {
        AppPaths.Init();
        var result = new CanvasSettings();

        if (File.Exists(AppPaths.Settings))
        {
            try { result = JsonSerializer.Deserialize<CanvasSettings>(File.ReadAllText(AppPaths.Settings)) ?? new CanvasSettings(); }
            catch
            {
                try
                {
                    if (File.Exists(AppPaths.SettingsBak))
                        result = JsonSerializer.Deserialize<CanvasSettings>(File.ReadAllText(AppPaths.SettingsBak)) ?? new CanvasSettings();
                }
                catch (Exception ex) { Logger.Error("Settings.Backup", ex); }
            }
        }

        EnsureLists(result);
        SanitizeHotkeys(result);
        SanitizeNumbers(result);
        MigrateNotesToMods(result);
        MigrateBuiltinWidgets(result);
        Lang.SetLanguage(result.Language);
        result.ApplyRuntimeConfig();
        Current = result;
        return result;
    }

    private static void EnsureLists(CanvasSettings s)
    {
        s.DroppedFiles ??= new(); s.Zones ??= new(); s.Notes ??= new();
        s.Widgets ??= new(); s.Strokes ??= new(); s.Connections ??= new();
        s.BlacklistedProcesses ??= new();
        foreach (var w in s.Widgets) w.ModState ??= new();
        foreach (var st in s.Strokes) st.Points ??= new();
    }

    private static bool IsBareNonFuncKey(Keys k)
    {
        bool isFunc = ((int)k & 0xFF) is >= 0x70 and <= 0x87;
        bool hasMod = (k & (Keys.Control | Keys.Shift | Keys.Alt)) != 0;
        return !isFunc && !hasMod;
    }

    private static void SanitizeHotkeys(CanvasSettings s)
    {
        var d = new CanvasSettings();
        if (IsBareNonFuncKey(s.MinimizeKey)) s.MinimizeKey = d.MinimizeKey;
        if (IsBareNonFuncKey(s.ZoomToFitAllKey)) s.ZoomToFitAllKey = d.ZoomToFitAllKey;
        if (IsBareNonFuncKey(s.NextWallpaperKey)) s.NextWallpaperKey = d.NextWallpaperKey;
        if (IsBareNonFuncKey(s.ToggleGridKey)) s.ToggleGridKey = d.ToggleGridKey;
        if (IsBareNonFuncKey(s.RefreshKey)) s.RefreshKey = d.RefreshKey;
        if (IsBareNonFuncKey(s.SaveLayoutKey)) s.SaveLayoutKey = d.SaveLayoutKey;
        if (IsBareNonFuncKey(s.SearchKey)) s.SearchKey = d.SearchKey;
    }

    private static void SanitizeNumbers(CanvasSettings s)
    {
        s.GridSize = Math.Clamp(s.GridSize, 20, 2000);
        s.TitleBarHeight = Math.Clamp(s.TitleBarHeight, 16, 100);
        s.TitleFontSize = Math.Clamp(s.TitleFontSize, 6, 30);
        s.AnimationSpeed = Math.Clamp(s.AnimationSpeed, 1, 10);
        s.FlightSpeed = Math.Clamp(s.FlightSpeed, 1, 20);
        s.WidgetOpacity = Math.Clamp(s.WidgetOpacity, 40, 255);
        s.WidgetCornerRadius = Math.Clamp(s.WidgetCornerRadius, 0, 40);
        s.DrawingThickness = Math.Clamp(s.DrawingThickness, 1f, 60f);
        s.DrawingTool = Math.Clamp(s.DrawingTool, 0, 10);
        s.SnapTolerance = Math.Clamp(s.SnapTolerance, 2, 100);
        s.ZoomToFitMargin = Math.Clamp(s.ZoomToFitMargin, 0, 400);
        s.SlideshowIntervalSeconds = Math.Clamp(s.SlideshowIntervalSeconds, 1, 3600);
        s.AutoSaveLayoutIntervalSeconds = Math.Clamp(s.AutoSaveLayoutIntervalSeconds, 5, 600);
        s.DefaultWindowWidth = Math.Clamp(s.DefaultWindowWidth, 200, 7680);
        s.DefaultWindowHeight = Math.Clamp(s.DefaultWindowHeight, 150, 4320);
        s.WeatherLatitude = Math.Clamp(s.WeatherLatitude, -90, 90);
        s.WeatherLongitude = Math.Clamp(s.WeatherLongitude, -180, 180);
        s.WeatherCity ??= "";
        s.MarketplaceUrl = (s.MarketplaceUrl ?? "").Trim();
        if (float.IsNaN(s.Zoom) || float.IsInfinity(s.Zoom)) s.Zoom = 1f;
        s.Zoom = UiConstants.SafeZoom(s.Zoom);
        if (float.IsNaN(s.PanX) || float.IsInfinity(s.PanX)) s.PanX = 0;
        if (float.IsNaN(s.PanY) || float.IsInfinity(s.PanY)) s.PanY = 0;
        foreach (var w in s.Widgets) { w.W = SafeSize(w.W); w.H = SafeSize(w.H); }
    }

    /// Инвариант размера: только «> 0», без искусственных минимумов.
    private static float SafeSize(float v)
        => float.IsNaN(v) || float.IsInfinity(v) || v < 0.5f ? 0.5f : v;

    /// Часы/погода/система стали модами: старые виджеты получают ModId и дальше рисуются модом.
    private static void MigrateBuiltinWidgets(CanvasSettings s)
    {
        foreach (var w in s.Widgets)
        {
            if (!string.IsNullOrEmpty(w.ModId) || !string.IsNullOrEmpty(w.CustomModCode)) continue;
            string? id = BuiltinMods.ForLegacyType(w.Type);
            if (id != null) w.ModId = id;
        }
    }

    private static void MigrateNotesToMods(CanvasSettings s)
    {
        if (s.Notes.Count == 0) return;
        int count = s.Notes.Count;
        foreach (var n in s.Notes)
        {
            var w = new WidgetData
            {
                Type = "CustomMod",
                ModId = "official.notes",
                X = n.X, Y = n.Y,
                W = Math.Max(200, n.W), H = Math.Max(140, n.H),
                BgColorArgb = n.ColorArgb, TextColorArgb = n.TextColorArgb,
                FontName = n.FontName ?? "Segoe UI", FontSize = n.FontSize
            };
            w.Set("title", "");
            w.Set("text", ExtractNoteText(n));
            w.Set("rtf", n.Rtf ?? "");
            w.Set("paper", n.ColorArgb.ToString("X8"));
            w.Set("ink", n.TextColorArgb.ToString("X8"));
            w.Set("font", n.FontName ?? "Segoe UI");
            w.Set("size", n.FontSize.ToString("0.##", CultureInfo.InvariantCulture));
            w.Set("align", "left");
            s.Widgets.Add(w);
        }
        s.Notes.Clear();
        Logger.Log($"Migrated {count} notes → official.notes");
    }

    private static string ExtractNoteText(StickyNote n)
    {
        string rtf = n.Rtf ?? "";
        if (rtf.TrimStart().StartsWith("["))
        {
            try
            {
                var objs = JsonSerializer.Deserialize<List<SlideObject>>(rtf);
                if (objs != null)
                {
                    string joined = string.Join(Environment.NewLine + Environment.NewLine,
                        objs.Where(o => o.Type == "Text" && !string.IsNullOrWhiteSpace(o.Content))
                            .Select(o => o.Content.Trim()));
                    if (joined.Length > 0) return joined;
                }
            }
            catch { }
        }
        return n.Text ?? "";
    }

    // ── Клонирование ────────────────────────────────────────────
    public CanvasSettings Clone() { var c = new CanvasSettings(); c.CopyFrom(this); return c; }

    public void CopyFrom(CanvasSettings o)
    {
        Language = o.Language; Theme = o.Theme; AutoTheme = o.AutoTheme;
        CssThemeName = o.CssThemeName ?? "";
        BgColorArgb = o.BgColorArgb; GridColorArgb = o.GridColorArgb; AxisColorArgb = o.AxisColorArgb;
        GridSize = o.GridSize; TitleBarHeight = o.TitleBarHeight; TitleFontSize = o.TitleFontSize;
        ShowHUD = o.ShowHUD; ShowGrid = o.ShowGrid; DotGrid = o.DotGrid;
        ShowFileLabels = o.ShowFileLabels; ShowMinimap = o.ShowMinimap;
        HudX = o.HudX; HudY = o.HudY;
        WallpaperFolder = o.WallpaperFolder; SlideshowEnabled = o.SlideshowEnabled;
        SlideshowIntervalSeconds = o.SlideshowIntervalSeconds; WallpaperMode = o.WallpaperMode;
        Zoom = o.Zoom; PanX = o.PanX; PanY = o.PanY; ZoomToFitMargin = o.ZoomToFitMargin;
        SnapToGrid = o.SnapToGrid; SnapToWindows = o.SnapToWindows; SnapToScreen = o.SnapToScreen;
        SnapTolerance = o.SnapTolerance;
        DefaultWindowWidth = o.DefaultWindowWidth; DefaultWindowHeight = o.DefaultWindowHeight;
        ShowWindowTitleBar = o.ShowWindowTitleBar; ShowWindowTitleText = o.ShowWindowTitleText;
        ShowWidgetShadow = o.ShowWidgetShadow; ShowNoteShadow = o.ShowNoteShadow;
        WidgetOpacity = o.WidgetOpacity; WidgetCornerRadius = o.WidgetCornerRadius;
        DrawingColorArgb = o.DrawingColorArgb; DrawingThickness = o.DrawingThickness;
        DrawingTool = o.DrawingTool; DrawingFill = o.DrawingFill; DrawingFillColorArgb = o.DrawingFillColorArgb;
        WeatherCity = o.WeatherCity; WeatherLatitude = o.WeatherLatitude;
        WeatherLongitude = o.WeatherLongitude; WeatherFahrenheit = o.WeatherFahrenheit;
        MarketplaceUrl = o.MarketplaceUrl; AutoCheckModUpdates = o.AutoCheckModUpdates;
        FileDropAction = o.FileDropAction; ConfirmBeforeRunExe = o.ConfirmBeforeRunExe;

        DroppedFiles = o.DroppedFiles.Select(f => new DroppedFile { Path = f.Path, X = f.X, Y = f.Y }).ToList();
        Zones = o.Zones.Select(z => new WorkspaceZone
        {
            Name = z.Name, X = z.X, Y = z.Y, W = z.W, H = z.H,
            ColorArgb = z.ColorArgb, FontName = z.FontName, FontSize = z.FontSize,
            FontBold = z.FontBold, TextColorArgb = z.TextColorArgb
        }).ToList();
        Notes = o.Notes.Select(n => new StickyNote
        {
            Text = n.Text, Rtf = n.Rtf, X = n.X, Y = n.Y, W = n.W, H = n.H,
            ColorArgb = n.ColorArgb, FontName = n.FontName, FontSize = n.FontSize, TextColorArgb = n.TextColorArgb
        }).ToList();
        Widgets = o.Widgets.Select(w => w.CloneShallow()).ToList();
        Strokes = o.Strokes.Select(s => new StrokeData { Points = new List<PointF>(s.Points), ColorArgb = s.ColorArgb, Thickness = s.Thickness, Kind = s.Kind, Fill = s.Fill, FillColorArgb = s.FillColorArgb }).ToList();
        Connections = o.Connections.Select(c => new WindowConnection { SourceTitle = c.SourceTitle, TargetTitle = c.TargetTitle, ColorArgb = c.ColorArgb }).ToList();
        BlacklistedProcesses = new List<string>(o.BlacklistedProcesses);

        MinimizeKey = o.MinimizeKey; ZoomToFitAllKey = o.ZoomToFitAllKey; NextWallpaperKey = o.NextWallpaperKey;
        ToggleGridKey = o.ToggleGridKey; RefreshKey = o.RefreshKey; SaveLayoutKey = o.SaveLayoutKey; SearchKey = o.SearchKey;
        ExitToTray = o.ExitToTray; StartMinimizedToTray = o.StartMinimizedToTray; AutoStartWithWindows = o.AutoStartWithWindows;
        AutoSaveLayout = o.AutoSaveLayout; AutoSaveLayoutIntervalSeconds = o.AutoSaveLayoutIntervalSeconds;
        UseGpuRenderer = o.UseGpuRenderer; AnimationSpeed = o.AnimationSpeed;
        ThrottleThumbnailsWhilePanning = o.ThrottleThumbnailsWhilePanning; LastSettingsTab = o.LastSettingsTab;
        AlwaysOnTop = o.AlwaysOnTop; OpenedWindowsOnTop = o.OpenedWindowsOnTop; FlightSpeed = o.FlightSpeed;

        ApplyRuntimeConfig();
    }
}

/// Общие инварианты холста. Масштаб ограничен сверху только техническим потолком ZoomMax
/// (защита от переполнения float-геометрии в GDI+), снизу — порогом ZoomEpsilon; деление на
/// zoom обязано быть безопасным.
public static class UiConstants
{
    /// Технический порог, чтобы `1f / zoom` не ушёл в бесконечность.
    public const float ZoomEpsilon = 0.0001f;

    /// Верхний потолок масштаба. Не «искусственное ограничение» ради дизайна, а защита от
    /// переполнения: при неограниченном zoom (например, от ливня WM_MOUSEWHEEL) ScreenRect и
    /// геометрия сетки уходят в ±Infinity, а GDI+ DrawLine на бесконечных координатах бросает
    /// OverflowException — холст начинал падать в OnPaint. 65536× — масштаба в 4 порядка выше
    /// любого реального зума; ниже него сетка/окна всё ещё корректны, а float-арифметика не
    /// переполняется.
    public const float ZoomMax = 65536f;

    /// Приводит масштаб к безопасному положительному значению в диапазоне [ZoomEpsilon, ZoomMax].
    public static float SafeZoom(float zoom)
    {
        if (float.IsNaN(zoom) || float.IsInfinity(zoom)) return 1f;
        if (zoom < ZoomEpsilon) return ZoomEpsilon;
        if (zoom > ZoomMax) return ZoomMax;
        return zoom;
    }

    /// Безопасный делитель масштаба для перевода экранных координат в мировые.
    public static float ZoomDivisor(float zoom) => SafeZoom(zoom);
}
