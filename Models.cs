using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

namespace EndlessDesktop;

public enum AppTheme { Dark, Light, Dracula, Nord, Cyberpunk, Solarized }
public enum DropAction { OpenFile, OpenFolder }
public enum WallpaperMode { Fill, Fit, Center, Stretch, Tile }

public class DroppedFile { public string Path { get; set; } = ""; public float X { get; set; } public float Y { get; set; } }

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
    public bool IsBold { get; set; } = false;
    public bool IsItalic { get; set; } = false;
    public bool IsUnderline { get; set; } = false;
    public int Alignment { get; set; } = 0; // 0=Left, 1=Center, 2=Right
    
    [JsonIgnore] public Bitmap? CachedBitmap { get; set; }
}

public class StickyNote
{
    public string Text { get; set; } = "New note";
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
    [JsonIgnore] public Color BgColor { get => Color.FromArgb(BgColorArgb); set => BgColorArgb = value.ToArgb(); }
    [JsonIgnore] public Color TextColor { get => Color.FromArgb(TextColorArgb); set => TextColorArgb = value.ToArgb(); }
    [JsonIgnore] public Color AccentColor { get => Color.FromArgb(AccentColorArgb); set => AccentColorArgb = value.ToArgb(); }
}

public class StrokeData
{
    public List<PointF> Points { get; set; } = new();
    public int ColorArgb { get; set; } = Color.FromArgb(255, 50, 150).ToArgb();
    public float Thickness { get; set; } = 3f;
    [JsonIgnore] public Color Color { get => Color.FromArgb(ColorArgb); set => ColorArgb = value.ToArgb(); }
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
    public string Language { get; set; } = "ru";
    public AppTheme Theme { get; set; } = AppTheme.Dark;
    public bool AutoTheme { get; set; } = false;
    public int BgColorArgb { get; set; } = Color.FromArgb(20, 20, 25).ToArgb();
    public int GridColorArgb { get; set; } = Color.FromArgb(30, 100, 100, 120).ToArgb();
    public int AxisColorArgb { get; set; } = Color.FromArgb(120, 200, 120, 120).ToArgb();
    public int GridSize { get; set; } = 100;
    public int TitleBarHeight { get; set; } = 32;
    public int TitleFontSize { get; set; } = 10;
    public bool ShowHUD { get; set; } = true;
    public bool ShowGrid { get; set; } = true;
    public bool DotGrid { get; set; } = false;
    public bool ShowFileLabels { get; set; } = true;
    public bool ShowMinimap { get; set; } = true;
    public float HudX { get; set; } = 20f;
    public float HudY { get; set; } = -60f;

    public string WallpaperFolder { get; set; } = "";
    public bool SlideshowEnabled { get; set; } = false;
    public int SlideshowIntervalSeconds { get; set; } = 10;
    public WallpaperMode WallpaperMode { get; set; } = WallpaperMode.Fill;

    public float Zoom { get; set; } = 1.0f;
    public float PanX { get; set; } = 0f;
    public float PanY { get; set; } = 0f;
    public int ZoomToFitMargin { get; set; } = 40;

    public bool SnapToGrid { get; set; } = false;
    public bool SnapToWindows { get; set; } = false;
    public bool SnapToScreen { get; set; } = true;
    public int SnapTolerance { get; set; } = 12;
    public int DefaultWindowWidth { get; set; } = 800;
    public int DefaultWindowHeight { get; set; } = 600;

    public bool ShowWindowTitleBar { get; set; } = false;
    public bool ShowWindowTitleText { get; set; } = false;
    public bool ShowWidgetShadow { get; set; } = true;
    public bool ShowNoteShadow { get; set; } = true;
    public int WidgetOpacity { get; set; } = 200;
    public int DrawingColorArgb { get; set; } = Color.FromArgb(255, 50, 150).ToArgb();
    public float DrawingThickness { get; set; } = 3f;
    [JsonIgnore] public Color DrawingColor { get => Color.FromArgb(DrawingColorArgb); set => DrawingColorArgb = value.ToArgb(); }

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
    public Keys SearchKey { get; set; } = Keys.K;
    public bool ExitToTray { get; set; } = true;
    public bool StartMinimizedToTray { get; set; } = false;
    public bool AutoStartWithWindows { get; set; } = false;
    public bool AutoSaveLayout { get; set; } = true;
    public int AutoSaveLayoutIntervalSeconds { get; set; } = 30;

    public bool UseGpuRenderer { get; set; } = true;
    public int AnimationSpeed { get; set; } = 6;
    public bool ThrottleThumbnailsWhilePanning { get; set; } = true;
    public int LastSettingsTab { get; set; } = 0;

    [JsonIgnore] public Color BgColor { get => Color.FromArgb(BgColorArgb); set => BgColorArgb = value.ToArgb(); }
    [JsonIgnore] public Color GridColor { get => Color.FromArgb(GridColorArgb); set => GridColorArgb = value.ToArgb(); }
    [JsonIgnore] public Color AxisColor { get => Color.FromArgb(AxisColorArgb); set => AxisColorArgb = value.ToArgb(); }

    private static readonly string _path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "settings.json");
    private static readonly string _bakPath = _path + ".bak";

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
            var v = key?.GetValue("AppsUseLightTheme");
            if (v is int i) return i == 0 ? AppTheme.Dark : AppTheme.Light;
        }
        catch { }
        return AppTheme.Dark;
    }

    public void ApplyAutoStart()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true);
            if (key == null) return;
            if (AutoStartWithWindows) { var path = Environment.ProcessPath; if (!string.IsNullOrEmpty(path)) key.SetValue("EndlessDesktop", $"\"{path}\""); }
            else key.DeleteValue("EndlessDesktop", false);
        }
        catch { }
    }

    public void Save()
    {
        try
        {
            var json = JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });
            if (File.Exists(_path)) File.Copy(_path, _bakPath, overwrite: true);
            File.WriteAllText(_path, json);
            ApplyAutoStart();
        }
        catch (Exception ex) { Logger.Error("Settings.Save", ex); }
    }

    private static bool IsBareNonFuncKey(Keys k)
    {
        bool isFuncKey = ((int)k & 0xFF) is >= 0x70 and <= 0x87;
        bool hasModifier = (k & (Keys.Control | Keys.Shift | Keys.Alt)) != 0;
        return !isFuncKey && !hasModifier;
    }

    private static void SanitizeHotkeys(CanvasSettings s)
    {
        var def = new CanvasSettings();
        if (IsBareNonFuncKey(s.MinimizeKey)) s.MinimizeKey = def.MinimizeKey;
        if (IsBareNonFuncKey(s.ZoomToFitAllKey)) s.ZoomToFitAllKey = def.ZoomToFitAllKey;
        if (IsBareNonFuncKey(s.NextWallpaperKey)) s.NextWallpaperKey = def.NextWallpaperKey;
        if (IsBareNonFuncKey(s.ToggleGridKey)) s.ToggleGridKey = def.ToggleGridKey;
        if (IsBareNonFuncKey(s.RefreshKey)) s.RefreshKey = def.RefreshKey;
        if (IsBareNonFuncKey(s.SaveLayoutKey)) s.SaveLayoutKey = def.SaveLayoutKey;
    }

    private static void EnsureLists(CanvasSettings s)
    {
        s.DroppedFiles ??= new();
        s.Zones ??= new();
        s.Notes ??= new();
        s.Widgets ??= new();
        s.Strokes ??= new();
        s.Connections ??= new();
        s.BlacklistedProcesses ??= new();
    }

    public static CanvasSettings Load()
    {
        CanvasSettings result;
        if (!File.Exists(_path)) result = new CanvasSettings();
        else
        {
            try
            {
                var loaded = JsonSerializer.Deserialize<CanvasSettings>(File.ReadAllText(_path));
                if (loaded == null) result = new CanvasSettings();
                else { EnsureLists(loaded); SanitizeHotkeys(loaded); result = loaded; }
            }
            catch
            {
                try
                {
                    if (File.Exists(_bakPath))
                    {
                        var loaded = JsonSerializer.Deserialize<CanvasSettings>(File.ReadAllText(_bakPath));
                        if (loaded != null) { EnsureLists(loaded); SanitizeHotkeys(loaded); result = loaded; }
                        else result = new CanvasSettings();
                    }
                    else result = new CanvasSettings();
                }
                catch { result = new CanvasSettings(); }
            }
        }
        Lang.SetLanguage(result.Language);
        return result;
    }

    public CanvasSettings Clone()
    {
        var json = JsonSerializer.Serialize(this);
        return JsonSerializer.Deserialize<CanvasSettings>(json) ?? new CanvasSettings();
    }

    public void CopyFrom(CanvasSettings other)
    {
        var json = JsonSerializer.Serialize(other);
        var clone = JsonSerializer.Deserialize<CanvasSettings>(json);
        if (clone == null) return;
        foreach (var p in typeof(CanvasSettings).GetProperties())
            if (p.CanWrite) p.SetValue(this, p.GetValue(clone));
    }
}

public static class UiConstants { public const float ZoomMin = 0.05f; public const float ZoomMax = 5.0f; }