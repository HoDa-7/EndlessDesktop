using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

#pragma warning disable CS8602, CS8600

namespace EndlessDesktop;

public partial class Form1 : Form
{
    private const int HotkeyIdMinimize = 1;
    private const int HitTestCooldownMs = 30;
    private const int MinimapSize = 160;
    private const int MinimapPadding = 500;
    private const int ResizeCornerThreshold = 20;
    private const int FadeDurationMs = 350;
    private const double InertiaDecayPerSec = 5.0;

    private System.ComponentModel.IContainer components = null!;

    protected override void Dispose(bool disposing)
    {
        if (disposing && (components != null)) { components.Dispose(); }
        base.Dispose(disposing);
    }

    private void InitializeComponent()
    {
        components = new System.ComponentModel.Container();
        AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
        ClientSize = new System.Drawing.Size(800, 450);
        Text = Lang.Get("AppName");
    }

    private float _zoom = 1.0f, _targetZoom = 1.0f;
    private PointF _pan = PointF.Empty, _targetPan = PointF.Empty;
    private Point _lastMouse;
    private WindowManager? _wm;
    private CanvasSettings _settings = new();

    private enum DragMode { None, Pan, PendingMove, MoveWindow, ResizeWindow, MoveFile, SelectFiles, MoveZone, ResizeZone, MoveNote, MoveWidget, ResizeWidget, MoveHud }
    private DragMode _dragMode = DragMode.None;

    private IntPtr _dragHwnd = IntPtr.Zero;
    private IntPtr _hoveredHwnd = IntPtr.Zero;
    private WidgetData? _hoveredWidget = null;
    private DroppedFile? _dragFile = null;
    private List<DroppedFile> _selectedFiles = new();
    private List<IntPtr> _selectedHwnds = new();
    private Dictionary<IntPtr, RectangleF> _dragStartRects = new();

    private Point _dragStart;
    private Point _fileDragOrigin;
    private bool _fileDragMoved;

    private RectangleF _dragStartRect;
    private float _dragAspectRatio = 1.0f;

    private WorkspaceZone? _dragZone = null;
    private PointF _dragZoneOffset;
    private StickyNote? _dragNote = null;
    private PointF _dragNoteOffset;
    private WidgetData? _dragWidget = null;
    private PointF _dragWidgetOffset;
    private PointF _hudPos = new PointF(0, 0);

    private PointF _panVelocity = PointF.Empty;
    private System.Windows.Forms.Timer _renderTimer = null!;
    private System.Windows.Forms.Timer _fullscreenTimer = null!;
    private System.Windows.Forms.Timer _widgetTimer = null!;
    private bool _isHiddenByFullscreen = false;
    private IntPtr _lastFgHwnd = IntPtr.Zero;
    private Rectangle _lastFgScreen = Rectangle.Empty;
    private bool _lastFgIsShell = false;

    private bool _isDrawingMode = false;
    private StrokeData? _currentStroke = null;

    private Rectangle? _snapRectX = null;
    private Rectangle? _snapRectY = null;

    private IntPtr _pendingActivateHwnd = IntPtr.Zero;
    private System.Windows.Forms.Timer _autoSaveLayoutTimer = null!;
    private System.Windows.Forms.Timer? _saveDebounceTimer;

    private List<string> _wallpaperPaths = new();
    private int _currentWallpaperIndex = -1;
    private Image? _currentWallpaperImg, _nextWallpaperImg;
    private Bitmap? _cachedWallpaper, _cachedNextWallpaper;
    private int _fadeAlpha = 255;
    private System.Windows.Forms.Timer _slideshowTimer = null!, _fadeTimer = null!;
    private int _wallpaperLoadGeneration = 0;
    private int _wallpaperRebuildGeneration = 0;

    private Bitmap? _fadeStaticFrame;
    private bool _fadeInProgress;

    private NotifyIcon _trayIcon = null!;
    private bool _isExiting = false;

    private ICanvasRenderer _renderer = null!;

    private Font _titleFont = null!, _menuFont = null!, _hudFont = null!;
    private Font _emptyTitleFont = null!, _emptySubFont = null!;
    private Font _toolbarIconFont = null!;

    private SolidBrush _hudBgBrush = null!, _hudTextBrush = null!,
        _titleBgBrush = null!, _titleBgSelectedBrush = null!, _closeBtnBrush = null!, _focusGlowBrush = null!,
        _selectionBrush = null!, _hoverTitleBgBrush = null!;
    private SolidBrush _toolbarBgBrush = null!, _toolbarShadowBrush = null!;

    private readonly SolidBrush _noteBgBrush = new(Color.Black);
    private readonly SolidBrush _noteTextBrush = new(Color.Black);
    private readonly SolidBrush _zoneTitleBrush = new(Color.Black);
    private readonly SolidBrush _zoneResizeBrush = new(Color.Black);
    private readonly SolidBrush _widgetResizeBrush = new(Color.Black);
    private readonly Pen _zonePen = new(Color.Black, 2f) { DashStyle = DashStyle.Dash };

    private Pen _titleBorderPen = null!, _tempPen = null!;

    private Pen _axisPen = null!, _focusPen = null!,
        _resizePen = null!, _separatorPen = null!, _snapGuidePen = null!, _hudBorderPen = null!, _focusGlowPen = null!;

    private readonly Dictionary<int, Bitmap> _shadowTiles = new();
    private readonly Dictionary<int, Font> _scaledFontCache = new();
    private readonly Dictionary<string, Bitmap> _fileIcons = new();

    private SizeF? _emptyTitleSize, _emptySubSize;

    private readonly GraphicsPath _pathBuf = new();
    private readonly HashSet<IntPtr> _selectedSet = new();
    private readonly Dictionary<string, WindowManager.Entry> _entryByTitle = new();
    private readonly Dictionary<StrokeData, PointF[]> _strokeBuffers = new();
    private readonly ImageAttributes _fadeAttrs = new();
    private readonly ColorMatrix _fadeMatrix = new();
    private SolidBrush _minimapBgBrush = null!, _minimapWinBrush = null!, _hudShadowBrush = null!;
    private Pen _minimapBorderPen = null!, _minimapViewPen = null!;
    private Bitmap? _gridTile; private TextureBrush? _gridTileBrush; private string _gridTileKey = "";
    private Pen? _gridPen; private SolidBrush? _gridDotBrush; private int _gridColorArgb;

    private string _cachedHudText = "";
    private Size _cachedHudSize = Size.Empty;
    private int _lastHudZoomPct = -1;
    private int _lastHudCount = -1;
    private bool _lastHudDrawMode;
    private Rectangle _lastHudRect;

    private readonly Stopwatch _animClock = Stopwatch.StartNew();
    private long _lastAnimTickMs;
    private float _smoothDx, _smoothDy;
    private long _lastPanMoveMs;
    private readonly List<RectangleF> _minimapRects = new();
    private long _fadeStartMs;

    private sealed class FileLabel { public Bitmap Bitmap = null!; public int Width; public int Height; }
    private readonly Dictionary<(string Path, int FontSize), FileLabel> _fileLabels = new();

    private DateTime _lastHitTestTime = DateTime.MinValue;
    private Point _lastHitTestPoint;
    private readonly ModernMenuRenderer _menuRenderer = new();
    private static readonly StringFormat CenterFormat = new() { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };

    public Form1()
    {
        InitializeComponent();
        Text = Lang.Get("AppName"); 
        ShowInTaskbar = false; 
        FormBorderStyle = FormBorderStyle.None; 
        AllowDrop = true;

        _settings = CanvasSettings.Load();
        if (_settings.AutoTheme)
        {
            var detected = CanvasSettings.DetectWindowsTheme();
            if (detected != _settings.Theme) { _settings.Theme = detected; _settings.ApplyThemeDefaults(); }
        }

        float loadedZoom = _settings.Zoom;
        if (float.IsNaN(loadedZoom) || float.IsInfinity(loadedZoom)) loadedZoom = 1.0f;
        _zoom = _targetZoom = Math.Clamp(loadedZoom, UiConstants.ZoomMin, UiConstants.ZoomMax);
        _pan = _targetPan = new PointF(_settings.PanX, _settings.PanY);

        try { _renderer = _settings.UseGpuRenderer ? new GpuRenderer() : new GdiRenderer(); }
        catch { _renderer = new GdiRenderer(); _settings.UseGpuRenderer = false; }

        try { NativeMethods.timeBeginPeriod(1); } catch { }

        StartPosition = FormStartPosition.Manual;
        var screen = Screen.FromPoint(Cursor.Position);
        Bounds = screen.WorkingArea;
        WindowState = FormWindowState.Normal;

        DoubleBuffered = true; KeyPreview = true; AutoScaleMode = AutoScaleMode.None;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);

        InitializeGdiResources();

        Icon appIcon = SystemIcons.Application;
        try { string p = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "app.ico"); if (File.Exists(p)) { appIcon = new Icon(p); this.Icon = appIcon; } } catch { }

        var trayMenu = new ContextMenuStrip();
        trayMenu.Items.Add(Lang.Get("Open"), null, (s, e) => ShowCanvas());
        trayMenu.Items.Add(Lang.Get("Exit"), null, (s, e) => { _isExiting = true; Close(); });
        _trayIcon = new NotifyIcon { Icon = appIcon, Visible = true, Text = Lang.Get("AppName"), ContextMenuStrip = trayMenu };
        _trayIcon.DoubleClick += (s, e) => ShowCanvas();

        _slideshowTimer = new System.Windows.Forms.Timer { Interval = Math.Max(1, _settings.SlideshowIntervalSeconds) * 1000 };
        _slideshowTimer.Tick += (s, e) => NextWallpaper();
        _fadeTimer = new System.Windows.Forms.Timer { Interval = 25 };
        _fadeTimer.Tick += FadeTimer_Tick;

        _renderTimer = new System.Windows.Forms.Timer { Interval = 16 };
        _renderTimer.Tick += (s, e) => RenderLoop();
        _lastAnimTickMs = _animClock.ElapsedMilliseconds;
        _renderTimer.Start();

        _autoSaveLayoutTimer = new System.Windows.Forms.Timer { Interval = Math.Max(5, _settings.AutoSaveLayoutIntervalSeconds) * 1000 };
        _autoSaveLayoutTimer.Tick += (s, e) =>
        {
            if (!_settings.AutoSaveLayout) return;
            if (_wm?.HasPendingChanges == true) _wm.SaveLayout();
        };
        if (_settings.AutoSaveLayout) _autoSaveLayoutTimer.Start();

        _widgetTimer = new System.Windows.Forms.Timer { Interval = 1000 };
        _widgetTimer.Tick += OnWidgetTick;
        _widgetTimer.Start();

        _fullscreenTimer = new System.Windows.Forms.Timer { Interval = 1000 };
        _fullscreenTimer.Tick += CheckFullscreen;
        _fullscreenTimer.Start();

        MouseWheel += OnWheel; MouseDown += OnDown; MouseMove += OnMove; MouseUp += OnUp; MouseDoubleClick += OnDoubleClick;
        MouseCaptureChanged += OnCaptureChanged; KeyDown += OnKey; Load += OnLoad; FormClosing += OnClosing; ResizeEnd += OnResizeEnd;
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged; SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
        DragEnter += OnDragEnter; DragDrop += OnDragDrop;
    }

    private object? HitTestTopmost(PointF world)
    {
        Point screenPoint = Point.Round(new PointF(world.X * _zoom + _pan.X, world.Y * _zoom + _pan.Y));
        IntPtr hwnd = _wm?.GetWindowAt(screenPoint, _zoom, _pan, _settings.ShowWindowTitleBar ? _settings.TitleBarHeight : 0) ?? IntPtr.Zero;
        if (hwnd != IntPtr.Zero) return hwnd;

        var zone = _settings.Zones.LastOrDefault(z => new RectangleF(z.X, z.Y, z.W, z.H).Contains(world));
        if (zone != null) return zone;

        var file = _settings.DroppedFiles.LastOrDefault(f => new RectangleF(f.X, f.Y, 64, 64).Contains(world));
        if (file != null) return file;

        var widget = _settings.Widgets.LastOrDefault(w => new RectangleF(w.X, w.Y, w.W, w.H).Contains(world));
        if (widget != null) return widget;

        var note = _settings.Notes.LastOrDefault(n => new RectangleF(n.X, n.Y, n.W, n.H).Contains(world));
        if (note != null) return note;

        return null;
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Space) { OnKey(this, new KeyEventArgs(Keys.Space)); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private void OnWidgetTick(object? sender, EventArgs e)
    {
        if (_settings.Widgets.Count == 0) return;
        Task.Run(async () => await WidgetsRenderer.UpdateWeatherAsync());
        if (!_fadeInProgress) Invalidate();
    }

    private void ScheduleSave()
    {
        if (_saveDebounceTimer == null)
        {
            _saveDebounceTimer = new System.Windows.Forms.Timer { Interval = 400 };
            _saveDebounceTimer.Tick += (s, e) =>
            {
                _saveDebounceTimer!.Stop();
                try { _settings.Save(); } catch (Exception ex) { Logger.Error("ScheduleSave", ex); }
            };
        }
        _saveDebounceTimer.Stop();
        _saveDebounceTimer.Start();
    }

    private void InitializeGdiResources()
    {
        _titleFont = new Font("Segoe UI", _settings.TitleFontSize, FontStyle.Regular, GraphicsUnit.Pixel);
        _menuFont = new Font("Segoe UI", 10f); _hudFont = new Font("Segoe UI", 10f);
        _emptyTitleFont = new Font("Segoe UI", 24f, FontStyle.Bold); _emptySubFont = new Font("Segoe UI", 14f);
        _toolbarIconFont = new Font("Segoe MDL2 Assets", 10f);

        _resizePen = new Pen(Color.FromArgb(180, 200, 200, 200), 1.5f);
        _separatorPen = new Pen(Color.FromArgb(20, 0, 0, 0), 1f);
        _focusPen = new Pen(Color.FromArgb(0, 120, 215), 2f);
        _focusGlowPen = new Pen(Color.FromArgb(100, 0, 120, 215), 6f);
        _selectionBrush = new SolidBrush(Color.FromArgb(60, 0, 120, 215));
        _snapGuidePen = new Pen(Color.FromArgb(255, 80, 80), 1.5f) { DashStyle = DashStyle.Dash };
        _hudBorderPen = new Pen(Color.FromArgb(40, 255, 255, 255), 1f);
        _tempPen = new Pen(Color.Transparent, 1f);
        _titleBorderPen = new Pen(Color.FromArgb(40, 255, 255, 255), 1f);
        _hudShadowBrush = new SolidBrush(Color.FromArgb(80, 0, 0, 0));
        _toolbarShadowBrush = new SolidBrush(Color.FromArgb(80, 0, 0, 0));

        RebuildThemeResources();
    }

    private const int ShadowPad = 12;
    private const int ShadowBlurSteps = 8;

    private void DrawFastShadow(Graphics g, Rectangle rect, int radius)
    {
        if (rect.Width <= 0 || rect.Height <= 0 || radius <= 0) return;
        int r = Math.Clamp((radius + 1) & ~1, 2, 64);
        if (!_shadowTiles.TryGetValue(r, out var tile))
        {
            if (_shadowTiles.Count > 40) { foreach (var b in _shadowTiles.Values) b.Dispose(); _shadowTiles.Clear(); }
            tile = BuildShadowTile(r);
            _shadowTiles[r] = tile;
        }
        NineSlice.Draw(g, tile, rect, ShadowCorner(r), ShadowPad);
    }

    private static int ShadowCorner(int radius) => ShadowPad + Math.Max(radius + 4, ShadowBlurSteps);

    private static Bitmap BuildShadowTile(int radius)
    {
        int pad = ShadowPad;
        int corner = pad + Math.Max(radius + 4, ShadowBlurSteps);
        int side = 2 * corner + 2;
        int rectW = side - 2 * pad;

        var tile = new Bitmap(side, side, PixelFormat.Format32bppPArgb);
        using var gb = Graphics.FromImage(tile);
        gb.SmoothingMode = SmoothingMode.AntiAlias;

        for (int i = 0; i < ShadowBlurSteps; i++)
        {
            int alpha = 8 + i * 3;
            int inset = ShadowBlurSteps - i;
            int w = rectW - inset * 2;
            if (w <= 0) continue;
            using var b = new SolidBrush(Color.FromArgb(alpha, 0, 0, 0));
            using var path = DrawHelper.RoundRect(new Rectangle(pad + inset, pad + inset, w, w), Math.Max(1, radius - inset / 2));
            gb.FillPath(b, path);
        }
        return tile;
    }

    private void KickAnimation()
    {
        if (_renderTimer.Enabled) return;
        _lastAnimTickMs = _animClock.ElapsedMilliseconds;
        _renderTimer.Start();
    }

    private void RenderLoop()
    {
        long nowMs = _animClock.ElapsedMilliseconds;
        double dt = (nowMs - _lastAnimTickMs) / 1000.0;
        _lastAnimTickMs = nowMs;
        if (dt <= 0.0) dt = 1.0 / 60.0;
        if (dt > 0.05) dt = 0.05;

        bool animating = false;

        float k = 3f + Math.Clamp(_settings.AnimationSpeed, 1, 10) * 1.8f;
        float a = 1f - MathF.Exp(-k * (float)dt);

        float dz = _targetZoom - _zoom;
        float dx = _targetPan.X - _pan.X;
        float dy = _targetPan.Y - _pan.Y;

        if (Math.Abs(dz) > 0.0005f || Math.Abs(dx) > 0.2f || Math.Abs(dy) > 0.2f)
        {
            _zoom += dz * a;
            _pan.X += dx * a;
            _pan.Y += dy * a;
            if (Math.Abs(_targetZoom - _zoom) < 0.001f) _zoom = _targetZoom;
            if (Math.Abs(_targetPan.X - _pan.X) < 0.2f) _pan.X = _targetPan.X;
            if (Math.Abs(_targetPan.Y - _pan.Y) < 0.2f) _pan.Y = _targetPan.Y;
            animating = true;
        }

        if (_pendingActivateHwnd != IntPtr.Zero
            && Math.Abs(_targetZoom - _zoom) < 0.01f
            && Math.Abs(_targetPan.X - _pan.X) < 0.2f
            && Math.Abs(_targetPan.Y - _pan.Y) < 0.2f)
        {
            IntPtr h = _pendingActivateHwnd; _pendingActivateHwnd = IntPtr.Zero;
            _wm?.ActivateWindow(h, _zoom, _pan, ClientSize);
        }

        if (_dragMode != DragMode.Pan && (_panVelocity.X != 0f || _panVelocity.Y != 0f))
        {
            float frames = (float)(dt * 60.0);
            _targetPan.X += _panVelocity.X * frames;
            _targetPan.Y += _panVelocity.Y * frames;
            float decay = MathF.Exp(-(float)InertiaDecayPerSec * (float)dt);
            _panVelocity.X *= decay; _panVelocity.Y *= decay;
            if (Math.Abs(_panVelocity.X) < 0.05f) _panVelocity.X = 0f;
            if (Math.Abs(_panVelocity.Y) < 0.05f) _panVelocity.Y = 0f;
            animating = true;
        }

        if (animating) Invalidate();
        else _renderTimer.Stop();
    }

    private void CheckFullscreen(object? sender, EventArgs e)
    {
        if (_isExiting) return;
        IntPtr fg = NativeMethods.GetForegroundWindow();
        if (fg == IntPtr.Zero || fg == Handle)
        {
            if (_isHiddenByFullscreen) { _isHiddenByFullscreen = false; Show(); }
            return;
        }

        if (fg != _lastFgHwnd)
        {
            _lastFgHwnd = fg;
            _lastFgScreen = Screen.FromHandle(fg).Bounds;
            _lastFgIsShell = IsShellWindow(fg);
        }

        bool isFullscreen = !_lastFgIsShell
            && _lastFgScreen != Rectangle.Empty
            && NativeMethods.GetWindowRect(fg, out var rect)
            && rect.Left <= _lastFgScreen.Left && rect.Top <= _lastFgScreen.Top
            && rect.Right >= _lastFgScreen.Right && rect.Bottom >= _lastFgScreen.Bottom;

        if (isFullscreen && !_isHiddenByFullscreen && Visible) { _isHiddenByFullscreen = true; Hide(); }
        else if (!isFullscreen && _isHiddenByFullscreen) { _isHiddenByFullscreen = false; Show(); }
    }

    private static bool IsShellWindow(IntPtr hwnd)
    {
        var sb = new StringBuilder(256);
        NativeMethods.GetClassName(hwnd, sb, 256);
        switch (sb.ToString())
        {
            case "Progman": case "WorkerW": case "Shell_TrayWnd": case "Shell_SecondaryTrayWnd":
            case "NotifyIconOverflowWindow": return true;
            default: return false;
        }
    }

    private void RebuildThemeResources()
    {
        _titleBgBrush?.Dispose(); _titleBgSelectedBrush?.Dispose(); _closeBtnBrush?.Dispose(); _focusGlowBrush?.Dispose(); _hudBgBrush?.Dispose(); _hudTextBrush?.Dispose(); _hoverTitleBgBrush?.Dispose();
        _toolbarBgBrush?.Dispose();

        if (_settings.Theme == AppTheme.Light)
        {
            _titleBgBrush = new SolidBrush(Color.FromArgb(245, 255, 255, 255)); _titleBgSelectedBrush = new SolidBrush(Color.FromArgb(245, 210, 230, 255)); _hoverTitleBgBrush = new SolidBrush(Color.FromArgb(245, 235, 235, 240));
            _closeBtnBrush = new SolidBrush(Color.FromArgb(232, 17, 35)); _focusGlowBrush = new SolidBrush(Color.FromArgb(30, 0, 120, 215)); _hudBgBrush = new SolidBrush(Color.FromArgb(220, 245, 245, 250));
            _hudTextBrush = new SolidBrush(Color.FromArgb(30, 30, 30));
            _toolbarBgBrush = new SolidBrush(Color.FromArgb(240, 250, 250, 250));

            _minimapBgBrush?.Dispose(); _minimapWinBrush?.Dispose(); _minimapBorderPen?.Dispose(); _minimapViewPen?.Dispose();
            _minimapBgBrush = new SolidBrush(Color.FromArgb(220, 250, 250, 252));
            _minimapWinBrush = new SolidBrush(Color.FromArgb(150, 0, 120, 215));
            _minimapBorderPen = new Pen(Color.FromArgb(140, 140, 140), 1f);
            _minimapViewPen = new Pen(Color.FromArgb(40, 40, 40), 1.5f);
        }
        else
        {
            _titleBgBrush = new SolidBrush(Color.FromArgb(245, 40, 40, 45)); _titleBgSelectedBrush = new SolidBrush(Color.FromArgb(245, 45, 80, 130)); _hoverTitleBgBrush = new SolidBrush(Color.FromArgb(245, 60, 60, 70));
            _closeBtnBrush = new SolidBrush(Color.FromArgb(232, 17, 35)); _focusGlowBrush = new SolidBrush(Color.FromArgb(25, 0, 120, 215)); _hudBgBrush = new SolidBrush(Color.FromArgb(220, 20, 20, 25));
            _hudTextBrush = new SolidBrush(Color.FromArgb(250, 250, 250));
            _toolbarBgBrush = new SolidBrush(Color.FromArgb(240, 30, 30, 35));

            _minimapBgBrush?.Dispose(); _minimapWinBrush?.Dispose(); _minimapBorderPen?.Dispose(); _minimapViewPen?.Dispose();
            _minimapBgBrush = new SolidBrush(Color.FromArgb(200, 20, 20, 25));
            _minimapWinBrush = new SolidBrush(Color.FromArgb(180, 0, 120, 215));
            _minimapBorderPen = new Pen(Color.FromArgb(100, 100, 100), 1f);
            _minimapViewPen = new Pen(Color.White, 1.5f);
        }
        UpdateGridPens(); ClearFileLabelCache(); _lastHudZoomPct = -1; this.BackColor = _settings.BgColor;
    }

    private void UpdateGridPens()
    {
        _axisPen?.Dispose();
        _axisPen = new Pen(_settings.AxisColor, 1f);
        InvalidateGridTile();
    }

    private void InvalidateGridTile()
    {
        _gridTileBrush?.Dispose(); _gridTileBrush = null;
        _gridTile?.Dispose(); _gridTile = null;
        _gridTileKey = "";
        _gridPen?.Dispose(); _gridPen = null;
        _gridDotBrush?.Dispose(); _gridDotBrush = null;
        _gridColorArgb = 0;
    }

    private void ClearFileLabelCache() { foreach (var l in _fileLabels.Values) l.Bitmap.Dispose(); _fileLabels.Clear(); }
    
    private async void ShowCanvas() 
    { 
        _isHiddenByFullscreen = false; 
        Show(); 
        WindowState = FormWindowState.Maximized; 
        
        Opacity = 0;
        for (double i = 0; i <= 1.0; i += 0.1)
        {
            Opacity = i;
            await Task.Delay(15);
        }
        Activate(); 
    }

    private async void HideToTray()
    {
        for (double i = 1.0; i > 0; i -= 0.1)
        {
            Opacity = i;
            await Task.Delay(15);
        }
        Hide();
        Opacity = 1.0;
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e) { if (InvokeRequired) { BeginInvoke(new Action(() => OnDisplaySettingsChanged(sender, e))); return; } _lastFgHwnd = IntPtr.Zero; _lastFgScreen = Rectangle.Empty; Bounds = Screen.FromPoint(Cursor.Position).WorkingArea; OnResizeEnd(null, EventArgs.Empty); }

    private void OnUserPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e) { if (InvokeRequired) { BeginInvoke(new Action(() => OnUserPreferenceChanged(sender, e))); return; } if (_settings.AutoTheme) { var newTheme = CanvasSettings.DetectWindowsTheme(); if (newTheme != _settings.Theme) { _settings.Theme = newTheme; _settings.ApplyThemeDefaults(); RebuildThemeResources(); Invalidate(); } } }

    private void OnCaptureChanged(object? sender, EventArgs e) { if (!Capture && _dragMode != DragMode.None) { _dragMode = DragMode.None; _dragHwnd = IntPtr.Zero; _dragFile = null; _dragZone = null; _dragNote = null; _dragWidget = null; Cursor = _isDrawingMode ? Cursors.Cross : Cursors.Default; _snapRectX = null; _snapRectY = null; _dragStartRects.Clear(); } }

    private void OnResizeEnd(object? sender, EventArgs e) { _ = RebuildWallpaperCacheAsync(); }

    protected override void OnActivated(EventArgs e) { base.OnActivated(e); _wm?.ShowAllWindows(); }

    private void RegisterGlobalMinimizeHotkey()
    {
        NativeMethods.UnregisterHotKey(Handle, HotkeyIdMinimize);
        var key = _settings.MinimizeKey;
        uint mods = 0;
        if ((key & Keys.Control) != 0) mods |= NativeMethods.MOD_CONTROL;
        if ((key & Keys.Shift) != 0) mods |= NativeMethods.MOD_SHIFT;
        if ((key & Keys.Alt) != 0) mods |= NativeMethods.MOD_ALT;
        uint vk = (uint)(key & Keys.KeyCode);
        if (vk != 0) NativeMethods.RegisterHotKey(Handle, HotkeyIdMinimize, mods, vk);
    }

    private void OnLoad(object? s, EventArgs e)
    {
        try
        {
            _wm = new WindowManager(Handle, _settings);
            _wm.StartHooks(this);
            _wm.WindowBroughtToForeground += OnWindowBroughtToForeground;
            _wm.EntriesChanged += () => { _entryByTitle.Clear(); };
        }
        catch (Exception ex) { Logger.Error("StartHooks", ex); }
        
        HardwareMonitor.Start(); 
        
        if (!string.IsNullOrEmpty(_settings.WallpaperFolder) && Directory.Exists(_settings.WallpaperFolder)) { LoadWallpaperFolder(_settings.WallpaperFolder); if (_settings.SlideshowEnabled) _slideshowTimer.Start(); }
        RegisterGlobalMinimizeHotkey();
        if (_settings.StartMinimizedToTray) { Hide(); WindowState = FormWindowState.Minimized; }
        Invalidate();
    }

    private void OnWindowBroughtToForeground(IntPtr hwnd) { if (!_selectedHwnds.Contains(hwnd)) { _selectedHwnds.Clear(); _selectedHwnds.Add(hwnd); StartZoomToWindow(hwnd, false); Invalidate(); } }

    private void OnClosing(object? s, FormClosingEventArgs e)
    {
        if (!_isExiting && e.CloseReason == CloseReason.UserClosing && _settings.ExitToTray) { e.Cancel = true; HideToTray(); _trayIcon.ShowBalloonTip(3000, Lang.Get("AppName"), Lang.Get("TrayMinimized"), ToolTipIcon.Info); return; }
        try { _wm?.SaveLayout(); } catch { }
        _settings.HudX += _hudPos.X; _settings.HudY += _hudPos.Y;
        _settings.Zoom = _targetZoom; _settings.PanX = _targetPan.X; _settings.PanY = _targetPan.Y; _settings.Save();

        HardwareMonitor.Stop(); 

        if (_wm != null) _wm.WindowBroughtToForeground -= OnWindowBroughtToForeground;
        _wm?.StopHooks();
        
        _slideshowTimer?.Stop(); _fadeTimer?.Stop(); _renderTimer?.Stop(); _autoSaveLayoutTimer?.Stop(); _widgetTimer?.Stop(); _fullscreenTimer?.Stop();
        _saveDebounceTimer?.Stop();
        _renderTimer?.Dispose(); _slideshowTimer?.Dispose(); _fadeTimer?.Dispose();
        _widgetTimer?.Dispose(); _fullscreenTimer?.Dispose(); _autoSaveLayoutTimer?.Dispose();
        _saveDebounceTimer?.Dispose();

        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged; SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
        NativeMethods.UnregisterHotKey(Handle, HotkeyIdMinimize);
        try { _trayIcon.ContextMenuStrip?.Dispose(); } catch { }
        _trayIcon.Visible = false; _trayIcon.Dispose();

        _titleFont.Dispose(); _menuFont.Dispose(); _hudFont.Dispose(); _emptyTitleFont.Dispose(); _emptySubFont.Dispose();
        _toolbarIconFont.Dispose();

        _hudBgBrush.Dispose(); _hudTextBrush.Dispose(); _titleBgBrush.Dispose(); _titleBgSelectedBrush.Dispose();
        _closeBtnBrush.Dispose(); _focusGlowBrush.Dispose(); _selectionBrush.Dispose(); _hoverTitleBgBrush.Dispose();
        _toolbarBgBrush.Dispose(); _toolbarShadowBrush.Dispose();

        _focusPen.Dispose(); _resizePen.Dispose(); _separatorPen.Dispose(); _axisPen?.Dispose();
        _snapGuidePen?.Dispose(); _hudBorderPen?.Dispose(); _tempPen?.Dispose(); _focusGlowPen?.Dispose(); _titleBorderPen.Dispose();
        _noteBgBrush.Dispose(); _noteTextBrush.Dispose(); _zoneTitleBrush.Dispose(); _zoneResizeBrush.Dispose(); _widgetResizeBrush.Dispose(); _zonePen.Dispose();

        _currentWallpaperImg?.Dispose(); _nextWallpaperImg?.Dispose(); _cachedWallpaper?.Dispose(); _cachedNextWallpaper?.Dispose();
        _fadeStaticFrame?.Dispose();
        
        foreach (var tile in _shadowTiles.Values) tile.Dispose(); _shadowTiles.Clear();
        _strokeBuffers.Clear(); _minimapRects.Clear();
        InvalidateGridTile();
        _fadeAttrs.Dispose(); _pathBuf.Dispose();
        _minimapBgBrush?.Dispose(); _minimapWinBrush?.Dispose(); _hudShadowBrush.Dispose();
        _minimapBorderPen?.Dispose(); _minimapViewPen?.Dispose();
        try { NativeMethods.timeEndPeriod(1); } catch { }

        foreach (var font in _scaledFontCache.Values) font.Dispose(); _scaledFontCache.Clear();
        foreach (var ico in _fileIcons.Values) ico.Dispose(); _fileIcons.Clear();
        ClearFileLabelCache();

        foreach (var note in _settings.Notes)
        {
            if (note.CachedObjects != null)
            {
                foreach (var obj in note.CachedObjects) obj.CachedBitmap?.Dispose();
            }
        }

        try
        {
            string imagesFolder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Images");
            if (Directory.Exists(imagesFolder))
            {
                var usedImages = new HashSet<string>();
                foreach (var note in _settings.Notes)
                {
                    if (note.Rtf != null && note.Rtf.TrimStart().StartsWith("["))
                    {
                        try
                        {
                            var objs = JsonSerializer.Deserialize<List<SlideObject>>(note.Rtf);
                            if (objs != null)
                                foreach (var o in objs)
                                    if (o.Type == "Image") usedImages.Add(o.Content);
                        }
                        catch { }
                    }
                }

                foreach (var file in Directory.GetFiles(imagesFolder))
                {
                    string name = Path.GetFileName(file);
                    if (!usedImages.Contains(name))
                    {
                        try { File.Delete(file); } catch { }
                    }
                }
            }
        }
        catch { }

        (_renderer as IDisposable)?.Dispose();
    }

    private void OnKey(object? s, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape)
        {
            bool hadSelection = _selectedHwnds.Count > 0 || _selectedFiles.Count > 0 || _isDrawingMode || _currentStroke != null;
            _selectedHwnds.Clear();
            _selectedFiles.Clear();
            _isDrawingMode = false;
            _currentStroke = null;
            if (_dragMode != DragMode.None) _dragMode = DragMode.None;
            Cursor = Cursors.Default;
            if (hadSelection) Invalidate();
            e.Handled = true;
            return;
        }

        if (MatchesHotkey(e, _settings.RefreshKey)) { _wm?.SaveLayoutBeforeRefresh(); _wm?.Refresh(); _selectedHwnds.Clear(); _selectedFiles.Clear(); Invalidate(); e.Handled = true; return; }
        if (MatchesHotkey(e, _settings.SaveLayoutKey)) { _wm?.SaveLayout(true); Invalidate(); e.Handled = true; return; }
        if (MatchesHotkey(e, _settings.SearchKey)) { ShowCommandPalette(); e.Handled = true; return; }

        if (e.KeyCode == Keys.P && !e.Control && !e.Alt && !e.Shift) { _isDrawingMode = !_isDrawingMode; Cursor = _isDrawingMode ? Cursors.Cross : Cursors.Default; e.Handled = true; return; }

        if (e.KeyCode == Keys.Delete && _selectedFiles.Count > 0)
        {
            foreach (var f in _selectedFiles.ToList()) _settings.DroppedFiles.Remove(f);
            _selectedFiles.Clear(); ScheduleSave(); Invalidate(); e.Handled = true; return;
        }

        if (e.KeyCode == Keys.Space && _selectedHwnds.Count > 0) { StartZoomToWindow(_selectedHwnds[0], false); e.Handled = true; return; }
        if (e.KeyCode == Keys.Enter && _selectedHwnds.Count > 0) { StartZoomToWindow(_selectedHwnds[0], true); e.Handled = true; return; }

        if (MatchesHotkey(e, _settings.ZoomToFitAllKey)) { ZoomToFitAll(); e.Handled = true; return; }
        if (MatchesHotkey(e, _settings.NextWallpaperKey)) { NextWallpaper(); e.Handled = true; return; }
        if (MatchesHotkey(e, _settings.ToggleGridKey)) { _settings.ShowGrid = !_settings.ShowGrid; ScheduleSave(); Invalidate(); e.Handled = true; return; }

        if (MatchesHotkey(e, _settings.MinimizeKey) && _selectedHwnds.Count > 0)
        {
            foreach (var h in _selectedHwnds) _wm?.MinimizeWindow(h);
            _selectedHwnds.Clear(); Invalidate(); e.Handled = true;
        }
    }

    private static bool HasModifier(KeyEventArgs e) => e.Control || e.Shift || e.Alt;

    private static bool MatchesHotkey(KeyEventArgs e, Keys bound)
    {
        bool boundHasModifier = (bound & (Keys.Control | Keys.Shift | Keys.Alt)) != 0
                                || ((int)bound & 0xFF) is >= 0x70 and <= 0x87;
        if (!boundHasModifier && !HasModifier(e)) return false;

        Keys pressed = e.KeyCode;
        if (e.Control) pressed |= Keys.Control;
        if (e.Shift) pressed |= Keys.Shift;
        if (e.Alt) pressed |= Keys.Alt;
        return pressed == bound;
    }

    private void OnDoubleClick(object? s, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || _dragMode != DragMode.None) return;

        PointF world = new PointF((e.X - _pan.X) / _zoom, (e.Y - _pan.Y) / _zoom);
        object? target = HitTestTopmost(world);

        switch (target)
        {
            case DroppedFile f: OpenDroppedFile(f); return;
            case StickyNote n:
                using (var form = new PresentationEditForm(n)) 
                    if (form.ShowDialog() == DialogResult.OK)
                    {
                        int idx = _settings.Notes.IndexOf(n);
                        if (_settings.Notes[idx].CachedObjects != null)
                        {
                            foreach (var obj in _settings.Notes[idx].CachedObjects) obj.CachedBitmap?.Dispose();
                        }
                        _settings.Notes[idx] = form.ResultNote;
                        ScheduleSave(); Invalidate();
                    }
                return;
            case WidgetData w:
                using (var form = new WidgetEditForm(w))
                    if (form.ShowDialog() == DialogResult.OK)
                    {
                        int idx = _settings.Widgets.IndexOf(w);
                        _settings.Widgets[idx] = form.ResultWidget;
                        ScheduleSave(); Invalidate();
                    }
                return;
            case WorkspaceZone z:
                using (var form = new ZoneEditForm(z))
                    if (form.ShowDialog() == DialogResult.OK)
                    {
                        int idx = _settings.Zones.IndexOf(z);
                        _settings.Zones[idx] = form.ResultZone;
                        ScheduleSave(); Invalidate();
                    }
                return;
            case IntPtr hwnd:
                _selectedHwnds.Clear();
                _selectedHwnds.Add(hwnd);
                StartZoomToWindow(hwnd, true);
                return;
        }

        if (_selectedFiles.Count == 0 && _selectedHwnds.Count == 0) ResetZoomAndPan();
    }

    private void OnDown(object? s, MouseEventArgs e)
    {
        CancelFade();
        Focus(); _pendingActivateHwnd = IntPtr.Zero; KickAnimation();
        PointF world = new PointF((e.X - _pan.X) / _zoom, (e.Y - _pan.Y) / _zoom);

        if (_settings.ShowMinimap && e.Button == MouseButtons.Left && GetMinimapRect().Contains(e.Location))
        { NavigateViaMinimap(e.Location); return; }

        if (_settings.ShowHUD && e.Button == MouseButtons.Left && _lastHudRect.Contains(e.Location))
        { _dragMode = DragMode.MoveHud; _dragStart = e.Location; Cursor = Cursors.SizeAll; Capture = true; return; }

        if (e.Button == MouseButtons.Right) { ShowContextMenuAt(e.Location, world); return; }
        if (e.Button == MouseButtons.Middle) { _dragMode = DragMode.Pan; _lastMouse = e.Location; Cursor = Cursors.SizeAll; _panVelocity = PointF.Empty; _smoothDx = _smoothDy = 0f; _lastPanMoveMs = _animClock.ElapsedMilliseconds; return; }

        if (e.Button != MouseButtons.Left) return;

        if (_isDrawingMode)
        {
            _currentStroke = new StrokeData { Thickness = _settings.DrawingThickness, Color = _settings.DrawingColor };
            _currentStroke.Points.Add(world);
            _settings.Strokes.Add(_currentStroke);
            Capture = true; Invalidate(); return;
        }

        if (_wm != null && _zoom >= 0.3f)
        {
            var entries = _wm.GetEntries();
            for (int i = entries.Count - 1; i >= 0; i--)
            {
                var entry = entries[i];
                if (entry.IsForeground) continue;
                int titleBarH = _settings.ShowWindowTitleBar ? (int)(_settings.TitleBarHeight * _zoom) : 0;
                var toolRect = GetToolbarRect(entry, titleBarH);
                if (toolRect.Contains(e.Location))
                {
                    int relX = e.X - toolRect.X;
                    if (relX < 24) _wm.TogglePin(entry.Hwnd);
                    else if (relX < 50) { _selectedHwnds.Clear(); _selectedHwnds.Add(entry.Hwnd); StartZoomToWindow(entry.Hwnd, true); }
                    else _wm.CloseWindow(entry.Hwnd);
                    Invalidate();
                    return;
                }
            }
        }

        object? target = HitTestTopmost(world);

        if (target is IntPtr hitHwnd && _wm != null && _zoom >= 0.3f)
        {
            var wr = _wm.GetWindowWorldRect(hitHwnd);
            if (!wr.IsEmpty)
            {
                int destL = (int)(wr.Left * _zoom + _pan.X), destT = (int)(wr.Top * _zoom + _pan.Y);
                int destW = (int)(wr.Width * _zoom), destH = (int)(wr.Height * _zoom);
                int rsz = ChromeMetrics.ResizeCornerSize(destH, _zoom);
                if (new Rectangle(destL + destW - rsz, destT + destH - rsz, rsz, rsz).Contains(e.Location))
                {
                    _dragMode = DragMode.ResizeWindow;
                    _dragHwnd = hitHwnd;
                    _dragStart = e.Location;
                    _dragStartRect = wr;
                    _dragAspectRatio = wr.Height <= 0 ? 1f : wr.Width / wr.Height;
                    Capture = true;
                    return;
                }
            }
        }

        if (target is WidgetData hitWidget
            && world.X > hitWidget.X + hitWidget.W - ResizeCornerThreshold
            && world.Y > hitWidget.Y + hitWidget.H - ResizeCornerThreshold)
        {
            _dragMode = DragMode.ResizeWidget;
            _dragWidget = hitWidget;
            _dragStart = e.Location;
            _dragStartRect = new RectangleF(hitWidget.X, hitWidget.Y, hitWidget.W, hitWidget.H);
            Capture = true; return;
        }

        switch (target)
        {
            case WorkspaceZone z when world.Y - z.Y < 40:
                _dragMode = DragMode.MoveZone; _dragZone = z;
                _dragZoneOffset = new PointF(world.X - z.X, world.Y - z.Y);
                Capture = true; return;

            case WorkspaceZone z when world.X > z.X + z.W - ResizeCornerThreshold && world.Y > z.Y + z.H - ResizeCornerThreshold:
                _dragMode = DragMode.ResizeZone; _dragZone = z; Capture = true; return;

            case WidgetData w:
                _dragMode = DragMode.MoveWidget; _dragWidget = w;
                _dragWidgetOffset = new PointF(world.X - w.X, world.Y - w.Y);
                Capture = true; Invalidate(); return;

            case StickyNote n:
                _dragMode = DragMode.MoveNote; _dragNote = n;
                _dragNoteOffset = new PointF(world.X - n.X, world.Y - n.Y);
                Capture = true; Invalidate(); return;

            case DroppedFile f:
                if ((ModifierKeys & Keys.Control) != 0)
                {
                    if (_selectedFiles.Contains(f)) _selectedFiles.Remove(f);
                    else _selectedFiles.Add(f);
                }
                else if (!_selectedFiles.Contains(f)) { _selectedFiles.Clear(); _selectedFiles.Add(f); }
                _selectedHwnds.Clear();
                _dragMode = DragMode.MoveFile; _dragFile = f;
                _dragStart = e.Location; _fileDragOrigin = e.Location;
                _fileDragMoved = false; Capture = true; Invalidate(); return;

            case IntPtr hwnd:
                _wm!.BringToFront(hwnd);
                if ((ModifierKeys & Keys.Shift) != 0)
                {
                    if (_selectedHwnds.Contains(hwnd)) _selectedHwnds.Remove(hwnd);
                    else _selectedHwnds.Add(hwnd);
                }
                else if (!_selectedHwnds.Contains(hwnd)) { _selectedHwnds.Clear(); _selectedHwnds.Add(hwnd); }
                _dragMode = DragMode.PendingMove; _dragHwnd = hwnd;
                _dragStart = e.Location; _dragStartRect = _wm.GetWindowWorldRect(hwnd);
                _dragStartRects.Clear();
                foreach (var h in _selectedHwnds) _dragStartRects[h] = _wm.GetWindowWorldRect(h);
                Capture = true; Invalidate(); return;
        }

        if ((ModifierKeys & Keys.Control) == 0) _selectedFiles.Clear();
        _selectedHwnds.Clear();
        _dragMode = DragMode.SelectFiles;
        _dragStart = e.Location;
        Capture = true; Invalidate();
    }

    private void NavigateViaMinimap(Point click)
    {
        var mapRect = GetMinimapRect();

        float viewW = ClientSize.Width / _zoom, viewH = ClientSize.Height / _zoom;
        float minX = -_pan.X / _zoom, minY = -_pan.Y / _zoom;
        float maxX = minX + viewW, maxY = minY + viewH;

        const float padding = MinimapPadding;
        minX -= padding; minY -= padding; maxX += padding; maxY += padding;

        if (_wm != null)
            foreach (var e in _wm.GetEntries().Where(x => !x.IsForeground))
            {
                var wr = e.WorldRect;
                minX = Math.Min(minX, wr.X); minY = Math.Min(minY, wr.Y);
                maxX = Math.Max(maxX, wr.Right); maxY = Math.Max(maxY, wr.Bottom);
            }

        float worldW = maxX - minX, worldH = maxY - minY;
        if (worldW <= 0 || worldH <= 0) return;

        float scale = Math.Min((float)mapRect.Width / worldW, (float)mapRect.Height / worldH);
        float worldClickX = minX + (click.X - mapRect.X) / scale;
        float worldClickY = minY + (click.Y - mapRect.Y) / scale;

        _targetPan = new PointF(ClientSize.Width / 2f - worldClickX * _zoom,
                                ClientSize.Height / 2f - worldClickY * _zoom);
        KickAnimation();
    }

    private Rectangle GetToolbarRect(WindowManager.Entry entry, int titleBarH)
    {
        int destL = (int)(entry.WorldRect.Left * _zoom + _pan.X), destT = (int)(entry.WorldRect.Top * _zoom + _pan.Y);
        int destW = (int)(entry.WorldRect.Width * _zoom);
        return new Rectangle(destL + destW - 74, destT - titleBarH - 28, 74, 24);
    }

    private void OnMove(object? s, MouseEventArgs e)
    {
        if (_dragMode == DragMode.MoveHud) { _hudPos.X += e.X - _dragStart.X; _hudPos.Y += e.Y - _dragStart.Y; _dragStart = e.Location; Invalidate(); return; }

        if (_dragMode == DragMode.Pan)
        {
            float dx = e.X - _lastMouse.X, dy = e.Y - _lastMouse.Y;
            _pan.X += dx; _pan.Y += dy; _targetPan = _pan;
            _lastMouse = e.Location;
            long nowMs = _animClock.ElapsedMilliseconds;
            double dtMs = nowMs - _lastPanMoveMs;
            _lastPanMoveMs = nowMs;
            if (dtMs > 0.5 && dtMs < 100)
            {
                float instX = (float)(dx / dtMs * (1000.0 / 60.0));
                float instY = (float)(dy / dtMs * (1000.0 / 60.0));
                _smoothDx = Math.Clamp(_smoothDx * 0.65f + instX * 0.35f, -80f, 80f);
                _smoothDy = Math.Clamp(_smoothDy * 0.65f + instY * 0.35f, -80f, 80f);
            }
            Invalidate();
        }
        else if (_currentStroke != null)
        {
            PointF world = new PointF((e.X - _pan.X) / _zoom, (e.Y - _pan.Y) / _zoom);
            var pts = _currentStroke.Points;
            var last = pts[pts.Count - 1];
            float dx = (world.X - last.X) * _zoom, dy = (world.Y - last.Y) * _zoom;
            if (dx * dx + dy * dy >= 2.25f) pts.Add(world);
            Invalidate();
        }
        else if (_dragMode == DragMode.MoveFile && _dragFile != null)
        {
            if ((ModifierKeys & Keys.Alt) != 0) { Capture = false; _dragMode = DragMode.None; _fileDragMoved = false; var data = new DataObject(DataFormats.FileDrop, new string[] { _dragFile.Path }); DoDragDrop(data, DragDropEffects.Copy); Cursor = Cursors.Default; Invalidate(); return; }
            float dx = (e.X - _dragStart.X) / _zoom, dy = (e.Y - _dragStart.Y) / _zoom;
            foreach (var f in _selectedFiles) { f.X += dx; f.Y += dy; } _dragStart = e.Location;
            if (!_fileDragMoved && (Math.Abs(e.X - _fileDragOrigin.X) > 3 || Math.Abs(e.Y - _fileDragOrigin.Y) > 3)) _fileDragMoved = true;
            Invalidate();
        }
        else if (_dragMode == DragMode.MoveZone && _dragZone != null) { PointF world = new PointF((e.X - _pan.X) / _zoom, (e.Y - _pan.Y) / _zoom); _dragZone.X = world.X - _dragZoneOffset.X; _dragZone.Y = world.Y - _dragZoneOffset.Y; Invalidate(); }
        else if (_dragMode == DragMode.ResizeZone && _dragZone != null) { PointF world = new PointF((e.X - _pan.X) / _zoom, (e.Y - _pan.Y) / _zoom); _dragZone.W = Math.Max(100, world.X - _dragZone.X); _dragZone.H = Math.Max(100, world.Y - _dragZone.Y); Invalidate(); }
        else if (_dragMode == DragMode.MoveNote && _dragNote != null) { PointF world = new PointF((e.X - _pan.X) / _zoom, (e.Y - _pan.Y) / _zoom); _dragNote.X = world.X - _dragNoteOffset.X; _dragNote.Y = world.Y - _dragNoteOffset.Y; Invalidate(); }
        else if (_dragMode == DragMode.MoveWidget && _dragWidget != null) { PointF world = new PointF((e.X - _pan.X) / _zoom, (e.Y - _pan.Y) / _zoom); _dragWidget.X = world.X - _dragWidgetOffset.X; _dragWidget.Y = world.Y - _dragWidgetOffset.Y; Invalidate(); }
        else if (_dragMode == DragMode.ResizeWidget && _dragWidget != null)
        {
            float dx = (e.X - _dragStart.X) / _zoom;
            float dy = (e.Y - _dragStart.Y) / _zoom;
            _dragWidget.W = Math.Max(50, _dragStartRect.Width + dx);
            _dragWidget.H = Math.Max(50, _dragStartRect.Height + dy);
            Invalidate();
        }
        else if (_dragMode == DragMode.PendingMove && _dragHwnd != IntPtr.Zero && _wm != null) { float dist = (float)Math.Sqrt(Math.Pow(e.X - _dragStart.X, 2) + Math.Pow(e.Y - _dragStart.Y, 2)); if (dist > 10) { _dragMode = DragMode.MoveWindow; Cursor = Cursors.SizeAll; OnMove(s, e); } }
        else if (_dragMode == DragMode.MoveWindow && _dragHwnd != IntPtr.Zero && _wm != null)
        {
            if (!NativeMethods.IsWindow(_dragHwnd)) { _dragMode = DragMode.None; return; }
            float dx = (e.X - _dragStart.X) / _zoom, dy = (e.Y - _dragStart.Y) / _zoom;
            foreach (var h in _selectedHwnds) { if (_dragStartRects.TryGetValue(h, out var startRect)) _wm.MoveWindow(h, startRect.X + dx, startRect.Y + dy); }
            CalculateSnapGuides(_dragStartRect.X + dx, _dragStartRect.Y + dy, _dragStartRect.Width, _dragStartRect.Height); Invalidate();
        }
        else if (_dragMode == DragMode.ResizeWindow && _dragHwnd != IntPtr.Zero && _wm != null)
        {
            if (!NativeMethods.IsWindow(_dragHwnd)) { _dragMode = DragMode.None; return; }
            float dx = (e.X - _dragStart.X) / _zoom, dy = (e.Y - _dragStart.Y) / _zoom;
            float newW = _dragStartRect.Width + dx, newH = _dragStartRect.Height + dy;
            if (Math.Abs(dx) > Math.Abs(dy)) { newW = Math.Max(200, newW); newH = newW / _dragAspectRatio; }
            else { newH = Math.Max(150, newH); newW = newH * _dragAspectRatio; }
            if (newW < 200) { newW = 200; newH = newW / _dragAspectRatio; }
            if (newH < 150) { newH = 150; newW = newH * _dragAspectRatio; }
            _wm.ResizeWindow(_dragHwnd, newW, newH); Invalidate();
        }
        else if (_dragMode == DragMode.SelectFiles) { Invalidate(); }
        else if (_dragMode == DragMode.None && _wm != null) UpdateHover(e.Location);
    }

    private void UpdateHover(Point mouse)
    {
        var now = DateTime.UtcNow;
        if ((now - _lastHitTestTime).TotalMilliseconds < HitTestCooldownMs &&
            Math.Abs(mouse.X - _lastHitTestPoint.X) < 3 &&
            Math.Abs(mouse.Y - _lastHitTestPoint.Y) < 3) return;

        _lastHitTestTime = now;
        _lastHitTestPoint = mouse;

        bool cursorChanged = false;
        IntPtr newHovered = IntPtr.Zero;
        var entries = _wm?.GetEntries() ?? new List<WindowManager.Entry>();

        for (int pass = 0; pass < 2 && !cursorChanged; pass++)
        {
            bool wantPinned = pass == 0;
            for (int i = entries.Count - 1; i >= 0; i--)
            {
                var entry = entries[i]; if (entry.IsForeground || entry.IsPinned != wantPinned) continue;
                int destL = (int)(entry.WorldRect.Left * _zoom + _pan.X), destT = (int)(entry.WorldRect.Top * _zoom + _pan.Y);
                int destW = (int)(entry.WorldRect.Width * _zoom), destH = (int)(entry.WorldRect.Height * _zoom);
                int titleBarH = _settings.ShowWindowTitleBar ? (int)(_settings.TitleBarHeight * _zoom) : 0;

                var toolRect = GetToolbarRect(entry, titleBarH);
                if (_zoom >= 0.3f && toolRect.Contains(mouse)) { Cursor = Cursors.Hand; cursorChanged = true; newHovered = entry.Hwnd; break; }

                if (_zoom >= 0.3f)
                {
                    int resizeSize = ChromeMetrics.ResizeCornerSize(destH, _zoom);
                    if (new Rectangle(destL + destW - resizeSize, destT + destH - resizeSize, resizeSize, resizeSize).Contains(mouse))
                    { Cursor = Cursors.SizeNWSE; cursorChanged = true; newHovered = entry.Hwnd; break; }
                }
                if (new Rectangle(destL, destT - titleBarH, destW, destH + titleBarH).Contains(mouse))
                { Cursor = Cursors.Hand; cursorChanged = true; newHovered = entry.Hwnd; break; }
            }
        }

        if (!cursorChanged)
        {
            PointF world = new PointF((mouse.X - _pan.X) / _zoom, (mouse.Y - _pan.Y) / _zoom);
            foreach (var z in _settings.Zones)
            {
                if (world.X > z.X + z.W - ResizeCornerThreshold && world.Y > z.Y + z.H - ResizeCornerThreshold)
                { Cursor = Cursors.SizeNWSE; cursorChanged = true; break; }
                if (new RectangleF(z.X, z.Y, z.W, z.H).Contains(world))
                { Cursor = Cursors.Hand; cursorChanged = true; break; }
            }
        }

        WidgetData? foundWidget = null;
        if (!cursorChanged)
        {
            PointF world = new PointF((mouse.X - _pan.X) / _zoom, (mouse.Y - _pan.Y) / _zoom);
            foreach (var w in _settings.Widgets)
            {
                if (new RectangleF(w.X + w.W - ResizeCornerThreshold, w.Y + w.H - ResizeCornerThreshold, ResizeCornerThreshold, ResizeCornerThreshold).Contains(world))
                { Cursor = Cursors.SizeNWSE; cursorChanged = true; foundWidget = w; break; }
                if (new RectangleF(w.X, w.Y, w.W, w.H).Contains(world))
                { Cursor = Cursors.Hand; cursorChanged = true; foundWidget = w; break; }
            }
        }

        if (_hoveredWidget != foundWidget) { _hoveredWidget = foundWidget; Invalidate(); }
        if (_hoveredHwnd != newHovered) { _hoveredHwnd = newHovered; Invalidate(); }
        if (!cursorChanged && Cursor != Cursors.Default && !_isDrawingMode) Cursor = Cursors.Default;
    }

    private void OnUp(object? s, MouseEventArgs e)
    {
        if (_dragMode == DragMode.Pan)
        {
            double sinceMs = _animClock.ElapsedMilliseconds - _lastPanMoveMs;
            _panVelocity = sinceMs > 60 ? PointF.Empty : new PointF(_smoothDx, _smoothDy);
            _smoothDx = _smoothDy = 0f;
            _dragMode = DragMode.None;
            if (_panVelocity.X != 0f || _panVelocity.Y != 0f) KickAnimation();
            return;
        }
        if (_currentStroke != null)
        {
            _currentStroke = null; ScheduleSave(); Capture = false; Invalidate();
            if (_strokeBuffers.Count > _settings.Strokes.Count)
            {
                var live = new HashSet<StrokeData>(_settings.Strokes);
                foreach (var key in _strokeBuffers.Keys.Where(k => !live.Contains(k)).ToList()) _strokeBuffers.Remove(key);
            }
            return;
        }

        if (_dragMode == DragMode.MoveFile && _dragFile != null) { if (_fileDragMoved) ScheduleSave(); }
        else if (_dragMode == DragMode.PendingMove && _dragHwnd != IntPtr.Zero) { float dist = (float)Math.Sqrt(Math.Pow(e.X - _dragStart.X, 2) + Math.Pow(e.Y - _dragStart.Y, 2)); if (dist > 5) StartZoomToWindow(_dragHwnd, true); }
        else if (_dragMode == DragMode.MoveWindow && _dragHwnd != IntPtr.Zero && _wm != null) { ApplySnapToWindow(_dragHwnd); SnapToZones(_dragHwnd); }
        else if (_dragMode == DragMode.SelectFiles)
        {
            var rect = new Rectangle(Math.Min(_dragStart.X, e.X), Math.Min(_dragStart.Y, e.Y), Math.Abs(_dragStart.X - e.X), Math.Abs(_dragStart.Y - e.Y));
            _selectedFiles.Clear();
            _selectedHwnds.Clear();
            foreach (var f in _settings.DroppedFiles) { var fr = new Rectangle((int)(f.X * _zoom + _pan.X), (int)(f.Y * _zoom + _pan.Y), (int)(64 * _zoom), (int)(64 * _zoom)); if (rect.IntersectsWith(fr)) _selectedFiles.Add(f); }
            if (_wm != null)
                foreach (var entry in _wm.GetEntries())
                {
                    if (entry.IsForeground) continue;
                    var fr = new Rectangle((int)(entry.WorldRect.X * _zoom + _pan.X), (int)(entry.WorldRect.Y * _zoom + _pan.Y), (int)(entry.WorldRect.Width * _zoom), (int)(entry.WorldRect.Height * _zoom));
                    if (rect.IntersectsWith(fr)) _selectedHwnds.Add(entry.Hwnd);
                }
        }
        if (_dragMode is DragMode.MoveZone or DragMode.ResizeZone or DragMode.MoveNote or DragMode.MoveWidget or DragMode.ResizeWidget) ScheduleSave();

        _dragMode = DragMode.None; _dragHwnd = IntPtr.Zero; _dragFile = null; _dragZone = null; _dragNote = null; _dragWidget = null;
        _snapRectX = null; _snapRectY = null; Cursor = _isDrawingMode ? Cursors.Cross : Cursors.Default; Capture = false; Invalidate();
    }

    private Rectangle GetMinimapRect() => new Rectangle(ClientSize.Width - 180, ClientSize.Height - 180 - (_settings.ShowHUD ? 20 : 0), MinimapSize, MinimapSize);
    private Rectangle WorldToScreen(Rectangle r) => new Rectangle((int)(r.X * _zoom + _pan.X), (int)(r.Y * _zoom + _pan.Y), Math.Max(1, (int)(r.Width * _zoom)), Math.Max(1, (int)(r.Height * _zoom)));

    private void CalculateSnapGuides(float x, float y, float w, float h)
    {
        _snapRectX = null; _snapRectY = null;
        if (_wm == null || !_settings.SnapToWindows) return;
        float tol = _settings.SnapTolerance / Math.Max(UiConstants.ZoomMin, _zoom), titleH = _settings.TitleBarHeight;
        foreach (var other in _wm.GetEntries())
        {
            if (other.Hwnd == _dragHwnd || other.IsForeground) continue;
            var o = other.WorldRect;

            if (Math.Abs(x - o.X) < tol || Math.Abs(x + w - (o.X + o.Width)) < tol)
                _snapRectX = new Rectangle((int)o.X, (int)Math.Min(y, o.Y), 1, (int)Math.Max(y + h, o.Y + o.Height) - (int)Math.Min(y, o.Y));

            if (Math.Abs((y - titleH) - (o.Y - titleH)) < tol)
            {
                int guideY = (int)o.Y - _settings.TitleBarHeight;
                _snapRectY = new Rectangle((int)Math.Min(x, o.X), guideY, (int)Math.Max(x + w, o.X + o.Width) - (int)Math.Min(x, o.X), 1);
            }
            else if (Math.Abs(y + h - (o.Y + o.Height)) < tol)
            {
                int guideY = (int)(o.Y + o.Height);
                _snapRectY = new Rectangle((int)Math.Min(x, o.X), guideY, (int)Math.Max(x + w, o.X + o.Width) - (int)Math.Min(x, o.X), 1);
            }
        }
    }

    private void StartZoomToWindow(IntPtr hwnd, bool activateAfter)
    {
        if (_wm == null) return;
        var rect = _wm.GetWindowWorldRect(hwnd); if (rect.IsEmpty) return;
        const float targetZoom = 1.0f;
        _targetZoom = targetZoom;
        _targetPan = new PointF(ClientSize.Width / 2f - (rect.X + rect.Width / 2f) * targetZoom,
                                ClientSize.Height / 2f - (rect.Y + rect.Height / 2f) * targetZoom);
        _pendingActivateHwnd = activateAfter ? hwnd : IntPtr.Zero;
        KickAnimation();
    }

    private void ZoomToFitAll()
    {
        _pendingActivateHwnd = IntPtr.Zero;
        if (_wm == null) return;
        var entries = _wm.GetEntries().Where(e => !e.IsForeground).ToList();
        if (entries.Count == 0) return;
        float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
        foreach (var e in entries) { minX = Math.Min(minX, e.WorldRect.X); minY = Math.Min(minY, e.WorldRect.Y - _settings.TitleBarHeight); maxX = Math.Max(maxX, e.WorldRect.Right); maxY = Math.Max(maxY, e.WorldRect.Bottom); }
        if (minX > maxX) return;
        float margin = _settings.ZoomToFitMargin, availW = ClientSize.Width - margin * 2, availH = ClientSize.Height - margin * 2, worldW = maxX - minX, worldH = maxY - minY;
        if (worldW <= 0 || worldH <= 0) return;
        float targetZoom = Math.Clamp(Math.Min(availW / worldW, availH / worldH), UiConstants.ZoomMin, UiConstants.ZoomMax);
        float cx = (minX + maxX) / 2f, cy = (minY + maxY) / 2f;
        _targetZoom = targetZoom; _targetPan = new PointF(ClientSize.Width / 2f - cx * targetZoom, ClientSize.Height / 2f - cy * targetZoom);
        KickAnimation();
    }

    private void SnapToZones(IntPtr hwnd)
    {
        if (_wm == null) return;
        var rect = _wm.GetWindowWorldRect(hwnd); if (rect.IsEmpty) return;
        float cx = rect.X + rect.Width / 2, cy = rect.Y + rect.Height / 2;
        var zone = _settings.Zones.FirstOrDefault(z => new RectangleF(z.X, z.Y, z.W, z.H).Contains(cx, cy));
        if (zone != null) { _wm.MoveWindow(hwnd, zone.X + 5, zone.Y + 5); _wm.ResizeWindow(hwnd, zone.W - 10, zone.H - 10); ScheduleSave(); }
    }

    private void ApplySnapToWindow(IntPtr hwnd)
    {
        if (_wm == null) return;
        var rect = _wm.GetWindowWorldRect(hwnd); if (rect.IsEmpty) return;
        float titleH = _settings.TitleBarHeight, x = rect.X, y = rect.Y;
        float tol = _settings.SnapTolerance / Math.Max(UiConstants.ZoomMin, _zoom);
        if (_settings.SnapToGrid) { float g = Math.Max(10, _settings.GridSize); x = (float)Math.Round(x / g) * g; y = (float)Math.Round((y - titleH) / g) * g + titleH; }
        if (_settings.SnapToWindows) { foreach (var other in _wm.GetEntries()) { if (other.Hwnd == hwnd || other.IsForeground) continue; var o = other.WorldRect; if (Math.Abs(x - (o.X + o.Width)) < tol) x = o.X + o.Width; if (Math.Abs(x - o.X) < tol) x = o.X; if (Math.Abs(x + rect.Width - o.X) < tol) x = o.X - rect.Width; if (Math.Abs(y + rect.Height - (o.Y - titleH)) < tol) y = o.Y - titleH - rect.Height; if (Math.Abs((y - titleH) - (o.Y + o.Height)) < tol) y = o.Y + o.Height + titleH; if (Math.Abs((y - titleH) - (o.Y - titleH)) < tol) y = o.Y; } }
        if (_settings.SnapToScreen) { if (Math.Abs(x + rect.Width) < tol) x = -rect.Width; if (Math.Abs(y + rect.Height) < tol) y = -rect.Height; }
        if (Math.Abs(x - rect.X) > 0.1f || Math.Abs(y - rect.Y) > 0.1f) _wm.MoveWindow(hwnd, x, y);
    }

    private void CaptureStaticContent()
    {
        var w = ClientSize.Width; var h = ClientSize.Height;
        if (w <= 0 || h <= 0) return;
        _fadeStaticFrame?.Dispose();
        _fadeStaticFrame = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(_fadeStaticFrame);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.CompositingQuality = CompositingQuality.HighSpeed;
        g.PixelOffsetMode = PixelOffsetMode.HighSpeed;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        g.InterpolationMode = InterpolationMode.Bilinear;
        DrawStaticContent(g, w, h);
    }

    private void CancelFade()
    {
        if (!_fadeInProgress) return;
        _fadeInProgress = false;
        _fadeAlpha = 255;
        _fadeTimer.Stop();
        _currentWallpaperImg?.Dispose(); _currentWallpaperImg = _nextWallpaperImg; _nextWallpaperImg = null;
        _cachedWallpaper?.Dispose(); _cachedWallpaper = _cachedNextWallpaper; _cachedNextWallpaper = null;
        _fadeStaticFrame?.Dispose(); _fadeStaticFrame = null;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.Bilinear;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        g.CompositingQuality = CompositingQuality.HighSpeed;
        g.PixelOffsetMode = PixelOffsetMode.HighSpeed;

        if (_fadeInProgress && _fadeStaticFrame != null && _fadeStaticFrame.Size == ClientSize)
        {
            if (_cachedWallpaper != null) g.DrawImageUnscaled(_cachedWallpaper, 0, 0);
            else g.Clear(_settings.BgColor);

            if (_cachedNextWallpaper != null && _fadeAlpha < 255)
            {
                _fadeMatrix.Matrix33 = _fadeAlpha / 255f;
                _fadeAttrs.SetColorMatrix(_fadeMatrix);
                g.DrawImage(_cachedNextWallpaper, new Rectangle(0, 0, ClientSize.Width, ClientSize.Height),
                    0, 0, _cachedNextWallpaper.Width, _cachedNextWallpaper.Height, GraphicsUnit.Pixel, _fadeAttrs);
            }

            g.DrawImageUnscaled(_fadeStaticFrame, 0, 0);
            return;
        }

        if (_cachedWallpaper != null)
        {
            if (_cachedWallpaper.Width == ClientSize.Width && _cachedWallpaper.Height == ClientSize.Height)
                g.DrawImageUnscaled(_cachedWallpaper, 0, 0);
            else g.DrawImage(_cachedWallpaper, 0, 0, ClientSize.Width, ClientSize.Height);
        }
        else g.Clear(_settings.BgColor);

        if (_cachedNextWallpaper != null && _fadeAlpha < 255)
        {
            _fadeMatrix.Matrix33 = _fadeAlpha / 255f;
            _fadeAttrs.SetColorMatrix(_fadeMatrix);
            g.DrawImage(_cachedNextWallpaper, new Rectangle(0, 0, ClientSize.Width, ClientSize.Height),
                0, 0, _cachedNextWallpaper.Width, _cachedNextWallpaper.Height, GraphicsUnit.Pixel, _fadeAttrs);
        }

        int viewW = ClientSize.Width, viewH = ClientSize.Height;
        DrawStaticContent(g, viewW, viewH);

        if (_snapRectX.HasValue) g.DrawRectangle(_snapGuidePen, WorldToScreen(_snapRectX.Value));
        if (_snapRectY.HasValue) g.DrawRectangle(_snapGuidePen, WorldToScreen(_snapRectY.Value));
        if (_dragMode == DragMode.SelectFiles) DrawSelectionRect(g);
    }

    private void DrawStaticContent(Graphics g, int viewW, int viewH)
    {
        if (_settings.ShowGrid) DrawGrid(g);
        foreach (var note in _settings.Notes) DrawNote(g, note, viewW, viewH);
        foreach (var widget in _settings.Widgets) DrawWidget(g, widget, viewW, viewH);
        DrawStrokes(g, viewW, viewH);
        foreach (var file in _settings.DroppedFiles) DrawFile(g, file, viewW, viewH);
        foreach (var zone in _settings.Zones) DrawZone(g, zone, viewW, viewH);
        if (_wm != null) DrawWindows(g, viewW, viewH);
        if (_settings.ShowMinimap) DrawMinimap(g);
        if (_settings.ShowHUD) DrawHud(g);
    }

    private void DrawNote(Graphics g, StickyNote note, int viewW, int viewH)
    {
        var r = new Rectangle((int)(note.X * _zoom + _pan.X), (int)(note.Y * _zoom + _pan.Y), (int)(note.W * _zoom), (int)(note.H * _zoom));
        if (r.Width <= 0 || r.Height <= 0) return;
        if (r.Right < 0 || r.Bottom < 0 || r.X > viewW || r.Y > viewH) return;

        if (_settings.ShowNoteShadow) DrawFastShadow(g, r, (int)(8 * _zoom));
        _noteBgBrush.Color = note.Color;
        DrawHelper.RoundRectInto(_pathBuf, r, Math.Max(1, (int)(4 * _zoom)));
        g.FillPath(_noteBgBrush, _pathBuf);

        string rtf = note.Rtf ?? "";
        
        if (rtf.TrimStart().StartsWith("["))
        {
            if (note.CachedObjects == null)
            {
                try { note.CachedObjects = JsonSerializer.Deserialize<List<SlideObject>>(rtf) ?? new(); } 
                catch { note.CachedObjects = new(); }
            }

            var state = g.Save();
            g.SetClip(_pathBuf);
            
            foreach (var obj in note.CachedObjects)
            {
                float ox = (note.X + obj.X) * _zoom + _pan.X;
                float oy = (note.Y + obj.Y) * _zoom + _pan.Y;
                float ow = obj.W * _zoom;
                float oh = obj.H * _zoom;

                if (obj.Type == "Text")
                {
                    var style = FontStyle.Regular;
                    if (obj.IsBold) style |= FontStyle.Bold;
                    if (obj.IsItalic) style |= FontStyle.Italic;
                    if (obj.IsUnderline) style |= FontStyle.Underline;
                    
                    var font = FontCache.Get(obj.FontName ?? "Segoe UI", Math.Max(1, obj.FontSize * _zoom), style, GraphicsUnit.Pixel);
                    using var brush = new SolidBrush(Color.FromArgb(obj.ColorArgb));
                    
                    var align = obj.Alignment switch {
                        1 => StringAlignment.Center,
                        2 => StringAlignment.Far,
                        _ => StringAlignment.Near
                    };
                    
                    var format = new StringFormat { Alignment = align, LineAlignment = StringAlignment.Center };
                    g.DrawString(obj.Content, font, brush, new RectangleF(ox, oy, ow, oh), format);
                }
                else if (obj.Type == "Image")
                {
                    if (obj.CachedBitmap == null)
                    {
                        try
                        {
                            string imgPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Images", obj.Content);
                            if (File.Exists(imgPath))
                            {
                                using var fs = new FileStream(imgPath, FileMode.Open, FileAccess.Read);
                                using var temp = Image.FromStream(fs);
                                obj.CachedBitmap = new Bitmap(temp);
                            }
                        }
                        catch { }
                    }
                    if (obj.CachedBitmap != null)
                        g.DrawImage(obj.CachedBitmap, ox, oy, ow, oh);
                }
            }
            g.Restore(state);
        }
        else
        {
            string displayText = string.IsNullOrEmpty(note.Text) ? "Двойной клик для редактирования" : note.Text;
            var font = FontCache.Get(note.FontName ?? "Segoe UI", Math.Max(1, (int)(note.FontSize * _zoom)), FontStyle.Regular, GraphicsUnit.Pixel);
            _noteTextBrush.Color = note.TextColor;
            int pad = Math.Max(1, (int)(10 * _zoom));
            g.DrawString(displayText, font, _noteTextBrush, new RectangleF(r.X + pad, r.Y + pad, Math.Max(1, r.Width - pad * 2), Math.Max(1, r.Height - pad * 2)));
        }
    }

    private void DrawWidget(Graphics g, WidgetData widget, int viewW, int viewH)
    {
        var r = new Rectangle((int)(widget.X * _zoom + _pan.X), (int)(widget.Y * _zoom + _pan.Y), (int)(widget.W * _zoom), (int)(widget.H * _zoom));
        if (r.Right < 0 || r.Bottom < 0 || r.X > viewW || r.Y > viewH) return;

        if (_settings.ShowWidgetShadow && widget.ShowShadow) DrawFastShadow(g, r, (int)(12 * _zoom));
        WidgetsRenderer.DrawWidget(g, widget, _zoom, _pan, _settings.WidgetOpacity, _settings.Theme != AppTheme.Light);

        if (_zoom >= 0.3f && (widget == _hoveredWidget || (_dragMode == DragMode.ResizeWidget && _dragWidget == widget)))
        {
            _widgetResizeBrush.Color = Color.FromArgb(150, widget.AccentColor);
            g.FillPolygon(_widgetResizeBrush, new[] {
                new Point(r.Right, r.Bottom - (int)(ResizeCornerThreshold * _zoom)),
                new Point(r.Right, r.Bottom),
                new Point(r.Right - (int)(ResizeCornerThreshold * _zoom), r.Bottom)
            });
        }
    }

    private void DrawStrokes(Graphics g, int viewW, int viewH)
    {
        foreach (var stroke in _settings.Strokes)
        {
            int count = stroke.Points.Count;
            if (count < 2) continue;

            if (!_strokeBuffers.TryGetValue(stroke, out var pts) || pts.Length != count)
                _strokeBuffers[stroke] = pts = new PointF[count];

            float sMinX = float.MaxValue, sMinY = float.MaxValue, sMaxX = float.MinValue, sMaxY = float.MinValue;
            for (int i = 0; i < count; i++)
            {
                PointF p = stroke.Points[i];
                float sx = p.X * _zoom + _pan.X, sy = p.Y * _zoom + _pan.Y;
                pts[i] = new PointF(sx, sy);
                if (sx < sMinX) sMinX = sx; if (sx > sMaxX) sMaxX = sx;
                if (sy < sMinY) sMinY = sy; if (sy > sMaxY) sMaxY = sy;
            }

            float pad = stroke.Thickness * _zoom + 2f;
            if (sMaxX + pad < 0 || sMinX - pad > viewW || sMaxY + pad < 0 || sMinY - pad > viewH) continue;

            _tempPen.Color = stroke.Color;
            _tempPen.Width = Math.Max(1f, stroke.Thickness * _zoom);
            _tempPen.StartCap = LineCap.Round;
            _tempPen.EndCap = LineCap.Round;
            _tempPen.LineJoin = LineJoin.Round;
            _tempPen.DashStyle = DashStyle.Solid;
            g.DrawLines(_tempPen, pts);
        }
    }

    private void DrawFile(Graphics g, DroppedFile file, int viewW, int viewH)
    {
        int destL = (int)(file.X * _zoom + _pan.X), destT = (int)(file.Y * _zoom + _pan.Y);
        int size = Math.Max(16, (int)(64 * _zoom));
        if (destL + size < 0 || destT + size < 0 || destL > viewW || destT > viewH) return;

        if (_selectedFiles.Contains(file)) { g.FillRectangle(_selectionBrush, destL - 4, destT - 4, size + 8, size + 8); g.DrawRectangle(_focusPen, destL - 4, destT - 4, size + 8, size + 8); }
        g.DrawImage(GetFileIcon(file.Path), destL, destT, size, size);
        if (_settings.ShowFileLabels && _zoom > 0.4f)
        {
            int fontSize = Math.Max(1, (int)(size * 0.19f));
            var label = GetOrCreateFileLabel(file.Path, fontSize);
            g.DrawImageUnscaled(label.Bitmap, destL + (size - label.Width) / 2, destT + size + (int)(5 * _zoom));
        }
    }

    private void DrawZone(Graphics g, WorkspaceZone zone, int viewW, int viewH)
    {
        var r = new Rectangle((int)(zone.X * _zoom + _pan.X), (int)(zone.Y * _zoom + _pan.Y), (int)(zone.W * _zoom), (int)(zone.H * _zoom));
        if (r.Width <= 0 || r.Height <= 0) return;
        if (r.Right < 0 || r.Bottom < 0 || r.X > viewW || r.Y > viewH) return;

        _zonePen.Color = zone.Color;
        _zonePen.Width = Math.Max(1f, 2f * _zoom);
        g.DrawRectangle(_zonePen, r);
        
        int titleH = Math.Max(1, (int)(40 * _zoom));
        _zoneTitleBrush.Color = Color.FromArgb(80, zone.Color);
        g.FillRectangle(_zoneTitleBrush, r.X, r.Y, r.Width, titleH);
        
        var zoneFont = FontCache.Get(zone.FontName, Math.Max(1, (int)(zone.FontSize * _zoom)), zone.FontBold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
        TextRenderer.DrawText(g, zone.Name, zoneFont, new Rectangle(r.X + (int)(10 * _zoom), r.Y, r.Width, titleH), zone.TextColor, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
        
        _zoneResizeBrush.Color = Color.FromArgb(150, zone.Color);
        g.FillPolygon(_zoneResizeBrush, new[] {
            new Point(r.Right, r.Bottom - (int)(ResizeCornerThreshold * _zoom)),
            new Point(r.Right, r.Bottom),
            new Point(r.Right - (int)(ResizeCornerThreshold * _zoom), r.Bottom)
        });
    }

    private void DrawWindows(Graphics g, int viewW, int viewH)
    {
        var entries = _wm!.GetEntries(); int titleBarBase = _settings.TitleBarHeight;

        if (entries.Count == 0 && _settings.DroppedFiles.Count == 0 && _settings.Zones.Count == 0
            && _settings.Notes.Count == 0 && _settings.Widgets.Count == 0 && _settings.Strokes.Count == 0)
        {
            string t1 = Lang.Get("EmptyDesktop"); 
            string t2 = Lang.Get("DragFilesHint");
            _emptyTitleSize ??= g.MeasureString(t1, _emptyTitleFont);
            _emptySubSize ??= g.MeasureString(t2, _emptySubFont);
            var s1 = _emptyTitleSize.Value; var s2 = _emptySubSize.Value;
            float cx = ClientSize.Width / 2f, cy = ClientSize.Height / 2f;
            TextRenderer.DrawText(g, "\uE896", Sx.IconFont, new Rectangle((int)(cx - 32), (int)(cy - 110), 64, 64), Color.FromArgb(60, Sx.TextMuted), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            g.DrawString(t1, _emptyTitleFont, _hudTextBrush, cx - s1.Width / 2, cy - s1.Height + 10);
            g.DrawString(t2, _emptySubFont, _hudTextBrush, cx - s2.Width / 2, cy + 20);
        }

        if (_settings.Connections.Count > 0)
        {
            _entryByTitle.Clear();
            for (int i = 0; i < entries.Count; i++) { var en = entries[i]; if (!en.IsForeground) _entryByTitle.TryAdd(en.Title, en); }
            foreach (var conn in _settings.Connections)
            {
                if (!_entryByTitle.TryGetValue(conn.SourceTitle, out var src) || !_entryByTitle.TryGetValue(conn.TargetTitle, out var tgt)) continue;
                var p1 = new PointF((src.WorldRect.X + src.WorldRect.Width / 2) * _zoom + _pan.X, (src.WorldRect.Y + src.WorldRect.Height / 2) * _zoom + _pan.Y);
                var p2 = new PointF((tgt.WorldRect.X + tgt.WorldRect.Width / 2) * _zoom + _pan.X, (tgt.WorldRect.Y + tgt.WorldRect.Height / 2) * _zoom + _pan.Y);
                float midX = (p1.X + p2.X) / 2;
                _tempPen.Color = conn.Color; _tempPen.Width = Math.Max(1f, 3f * _zoom); _tempPen.EndCap = LineCap.ArrowAnchor; _tempPen.DashStyle = DashStyle.Solid;
                g.DrawBezier(_tempPen, p1, new PointF(midX, p1.Y), new PointF(midX, p2.Y), p2);
            }
        }

        int titleBarHGlobal = _settings.ShowWindowTitleBar ? (int)(titleBarBase * _zoom) : 0;
        foreach (var entry in entries)
        {
            if (entry.IsForeground) continue;
            int destL = (int)(entry.WorldRect.Left * _zoom + _pan.X), destT = (int)(entry.WorldRect.Top * _zoom + _pan.Y);
            int destW = (int)(entry.WorldRect.Width * _zoom), destH = (int)(entry.WorldRect.Height * _zoom);
            if (destL + destW < 0 || destT + destH + titleBarHGlobal < 0 || destL > viewW || destT - titleBarHGlobal > viewH) continue;
            if (_zoom >= 0.2f) DrawFastShadow(g, new Rectangle(destL, destT - titleBarHGlobal, destW, destH + titleBarHGlobal), (int)(8 * _zoom));
        }

        _selectedSet.Clear();
        for (int i = 0; i < _selectedHwnds.Count; i++) _selectedSet.Add(_selectedHwnds[i]);
        _wm.UpdateThumbnails(_zoom, _pan, ClientSize, _dragMode != DragMode.None);

        foreach (var entry in entries) { if (entry.IsForeground || entry.IsPinned) continue; DrawWindowEntry(g, entry, titleBarHGlobal, viewW, viewH); }
        foreach (var entry in entries) { if (entry.IsForeground || !entry.IsPinned) continue; DrawWindowEntry(g, entry, titleBarHGlobal, viewW, viewH); }
    }

    private void DrawSelectionRect(Graphics g)
    {
        var mouse = PointToClient(Cursor.Position);
        var selRect = new Rectangle(Math.Min(_dragStart.X, mouse.X), Math.Min(_dragStart.Y, mouse.Y), Math.Abs(_dragStart.X - mouse.X), Math.Abs(_dragStart.Y - mouse.Y));
        g.FillRectangle(_selectionBrush, selRect);
        g.DrawRectangle(_focusPen, selRect);
    }

    private void DrawHud(Graphics g)
    {
        int winCount = _wm?.Count ?? 0;
        int hudZoomPct = (int)Math.Round(_zoom * 100f);
        if (_lastHudZoomPct != hudZoomPct || _lastHudCount != winCount || _lastHudDrawMode != _isDrawingMode)
        {
            _cachedHudText = $" Zoom: {hudZoomPct}%  |  {Lang.Get("Windows")}: {winCount}  |  {Lang.Get("DrawMode")}: {(_isDrawingMode ? "ON" : "OFF (P)")}";
            _cachedHudSize = TextRenderer.MeasureText(_cachedHudText, _hudFont);
            _lastHudZoomPct = hudZoomPct; _lastHudCount = winCount; _lastHudDrawMode = _isDrawingMode;
        }

        int padX = 16, padY = 8, hudW = _cachedHudSize.Width + padX * 2, hudH = _cachedHudSize.Height + padY * 2;
        int hudX = (int)(_settings.HudX + _hudPos.X), hudY = (int)(ClientSize.Height + _settings.HudY + _hudPos.Y);
        _lastHudRect = new Rectangle(hudX, hudY, hudW, hudH);

        DrawHelper.RoundRectInto(_pathBuf, new Rectangle(hudX + 2, hudY + 4, hudW, hudH), 8);
        g.FillPath(_hudShadowBrush, _pathBuf);
        DrawHelper.RoundRectInto(_pathBuf, _lastHudRect, 8);
        g.FillPath(_hudBgBrush, _pathBuf);
        g.DrawPath(_hudBorderPen, _pathBuf);
        TextRenderer.DrawText(g, _cachedHudText, _hudFont, _lastHudRect, _hudTextBrush.Color, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
    }

    private void DrawWindowEntry(Graphics g, WindowManager.Entry entry, int titleBarH, int viewW, int viewH)
    {
        int effectiveTitleBarH = _settings.ShowWindowTitleBar ? titleBarH : 0;
        int destL = (int)(entry.WorldRect.Left * _zoom + _pan.X), destT = (int)(entry.WorldRect.Top * _zoom + _pan.Y);
        int destW = (int)(entry.WorldRect.Width * _zoom), destH = (int)(entry.WorldRect.Height * _zoom);
        if (destL + destW < 0 || destT + destH + effectiveTitleBarH < 0 || destL > viewW || destT - effectiveTitleBarH > viewH) return;

        bool isSelected = _selectedSet.Contains(entry.Hwnd), isHovered = (entry.Hwnd == _hoveredHwnd);
        bool isLight = _settings.Theme == AppTheme.Light;

        if (isSelected)
        {
            int glowOffset = Math.Max(4, (int)(8 * _zoom));
            g.FillRectangle(_focusGlowBrush, destL - glowOffset, destT - effectiveTitleBarH - glowOffset, destW + glowOffset * 2, destH + effectiveTitleBarH + glowOffset * 2);
            DrawHelper.RoundRectInto(_pathBuf, new Rectangle(destL - 2, destT - effectiveTitleBarH - 2, destW + 4, destH + effectiveTitleBarH + 4), 10);
            g.DrawPath(_focusGlowPen, _pathBuf);
            g.DrawPath(_focusPen, _pathBuf);
        }

        if (effectiveTitleBarH > 0)
        {
            int radius = Math.Max(4, Math.Min(effectiveTitleBarH / 2, destW / 2));
            var bgBrush = isSelected ? _titleBgSelectedBrush : (isHovered ? _hoverTitleBgBrush : _titleBgBrush);
            _renderer.DrawRoundedRectangle(g, bgBrush, new Rectangle(destL, destT - effectiveTitleBarH, destW, effectiveTitleBarH), radius);
            DrawHelper.RoundRectInto(_pathBuf, new Rectangle(destL, destT - effectiveTitleBarH, destW, effectiveTitleBarH), radius);
            g.DrawPath(_titleBorderPen, _pathBuf);
            g.DrawLine(_separatorPen, destL, destT - 1, destL + destW, destT - 1);

            if (_settings.ShowWindowTitleText && _zoom > 0.3f)
            {
                int fontSize = Math.Max(1, (int)(effectiveTitleBarH * 0.4f));
                if (!_scaledFontCache.TryGetValue(fontSize, out var scaledFont))
                {
                    scaledFont = new Font(_titleFont.FontFamily, fontSize, _titleFont.Style, GraphicsUnit.Pixel);
                    _scaledFontCache[fontSize] = scaledFont;
                }
                Color titleColor = (isSelected || isHovered)
                    ? (isLight ? Color.Black : Color.White)
                    : (isLight ? Color.Black : Color.LightGray);
                int padText = Math.Max(1, (int)(8 * _zoom));
                TextRenderer.DrawText(g, entry.Title, scaledFont,
                    new Rectangle(destL + padText, destT - effectiveTitleBarH, destW - padText * 2, effectiveTitleBarH),
                    titleColor, TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }
        }
        else if (isHovered || isSelected)
        {
            DrawHelper.RoundRectInto(_pathBuf, new Rectangle(destL - 1, destT - 1, destW + 2, destH + 2), 4);
            g.DrawPath(isSelected ? _focusPen : _titleBorderPen, _pathBuf);
        }

        if (_zoom >= 0.3f && (isHovered || isSelected))
            _renderer.DrawResizeCorner(g, _resizePen, new Rectangle(destL, destT, destW, destH), _zoom);

        if (isHovered && _dragMode == DragMode.None && _zoom >= 0.3f)
        {
            int toolY = destT - effectiveTitleBarH - 28; int toolW = 74;
            var toolbarRect = new Rectangle(destL + destW - toolW, toolY, toolW, 24);
            DrawHelper.RoundRectInto(_pathBuf, new Rectangle(toolbarRect.X, toolbarRect.Y + 2, toolbarRect.Width, toolbarRect.Height), 6);
            g.FillPath(_toolbarShadowBrush, _pathBuf);
            DrawHelper.RoundRectInto(_pathBuf, toolbarRect, 6);
            g.FillPath(_toolbarBgBrush, _pathBuf);
            g.DrawPath(_separatorPen, _pathBuf);

            Color toolIconColor = isLight ? Color.Black : Color.White;
            string pinIcon = entry.IsPinned ? "\uE840" : "\uE718";
            TextRenderer.DrawText(g, pinIcon, _toolbarIconFont, new Rectangle(toolbarRect.X, toolY, 24, 24), toolIconColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            TextRenderer.DrawText(g, "\uE921", _toolbarIconFont, new Rectangle(toolbarRect.X + 25, toolY, 24, 24), toolIconColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            TextRenderer.DrawText(g, "\uE8BB", _toolbarIconFont, new Rectangle(toolbarRect.X + 50, toolY, 24, 24), toolIconColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }

    private void DrawGrid(Graphics g)
    {
        float step = _settings.GridSize * _zoom;
        if (!(step > 0f) || float.IsNaN(step) || float.IsInfinity(step)) step = 100f;
        for (int i = 0; i < 64 && step < 40f; i++) step *= 5f;
        for (int i = 0; i < 64 && step > 600f; i++) step /= 5f;

        int tile = Math.Max(4, ((int)Math.Round(step / 4.0)) * 4);
        int viewW = ClientSize.Width, viewH = ClientSize.Height;
        var oldSm = g.SmoothingMode; g.SmoothingMode = SmoothingMode.None;

        float startX = (float)(((_pan.X % tile) + tile) % tile);
        float startY = (float)(((_pan.Y % tile) + tile) % tile);

        if (!_settings.DotGrid)
        {
            var pen = GetGridPen();
            for (float x = startX; x <= viewW; x += tile) { int ix = (int)x; g.DrawLine(pen, ix, 0, ix, viewH); }
            for (float y = startY; y <= viewH; y += tile) { int iy = (int)y; g.DrawLine(pen, 0, iy, viewW, iy); }
        }
        else
        {
            long dots = (long)((viewW / tile + 2) * (viewH / tile + 2));
            if (dots <= 900)
            {
                var brush = GetGridDotBrush();
                for (float y = startY; y <= viewH; y += tile) { int iy = (int)y; for (float x = startX; x <= viewW; x += tile) g.FillRectangle(brush, (int)x, iy, 2, 2); }
            }
            else
            {
                var texBrush = GetOrCreateGridTile(tile);
                if (texBrush != null) { texBrush.ResetTransform(); texBrush.TranslateTransform((float)Math.Round(startX), (float)Math.Round(startY)); g.FillRectangle(texBrush, 0, 0, viewW, viewH); }
            }
        }

        g.SmoothingMode = oldSm;

        if (_pan.X >= 0 && _pan.X < viewW) g.DrawLine(_axisPen, _pan.X, 0, _pan.X, viewH);
        if (_pan.Y >= 0 && _pan.Y < viewH) g.DrawLine(_axisPen, 0, _pan.Y, viewW, _pan.Y);
    }

    private Pen GetGridPen() { int argb = _settings.GridColor.ToArgb(); if (_gridPen != null && _gridColorArgb == argb) return _gridPen; _gridPen?.Dispose(); _gridPen = new Pen(_settings.GridColor, 1f); _gridColorArgb = argb; return _gridPen; }
    private SolidBrush GetGridDotBrush() { int argb = _settings.GridColor.ToArgb(); if (_gridDotBrush != null && _gridColorArgb == argb) return _gridDotBrush; _gridDotBrush?.Dispose(); _gridDotBrush = new SolidBrush(_settings.GridColor); _gridColorArgb = argb; return _gridDotBrush; }

    private TextureBrush? GetOrCreateGridTile(int step)
    {
        string key = $"{step}|{_settings.GridColor.ToArgb()}";
        if (_gridTileBrush != null && _gridTileKey == key) return _gridTileBrush;
        _gridTileBrush?.Dispose(); _gridTileBrush = null; _gridTile?.Dispose(); _gridTile = null;
        var tile = new Bitmap(step, step, PixelFormat.Format32bppPArgb);
        using (var gb = Graphics.FromImage(tile)) using (var b = new SolidBrush(_settings.GridColor)) gb.FillRectangle(b, 0, 0, 2, 2);
        _gridTile = tile; _gridTileBrush = new TextureBrush(tile, WrapMode.Tile); _gridTileKey = key; return _gridTileBrush;
    }

    private void DrawMinimap(Graphics g)
    {
        var mapRect = GetMinimapRect();
        DrawHelper.RoundRectInto(_pathBuf, mapRect, 8);
        g.FillPath(_minimapBgBrush, _pathBuf);
        g.DrawPath(_minimapBorderPen, _pathBuf);

        float viewX = -_pan.X / _zoom, viewY = -_pan.Y / _zoom, viewW = ClientSize.Width / _zoom, viewH = ClientSize.Height / _zoom;
        float minX = viewX, minY = viewY, maxX = viewX + viewW, maxY = viewY + viewH;

        _minimapRects.Clear();
        if (_wm != null) { foreach (var e in _wm.GetEntries()) { if (e.IsForeground) continue; var wr = e.WorldRect; _minimapRects.Add(wr); if (wr.X < minX) minX = wr.X; if (wr.Y < minY) minY = wr.Y; if (wr.Right > maxX) maxX = wr.Right; if (wr.Bottom > maxY) maxY = wr.Bottom; } }

        const float padding = MinimapPadding;
        minX -= padding; minY -= padding; maxX += padding; maxY += padding;
        float worldW = maxX - minX, worldH = maxY - minY;
        if (worldW <= 0f || worldH <= 0f) return;
        float scale = Math.Min((float)mapRect.Width / worldW, (float)mapRect.Height / worldH);

        foreach (var wr in _minimapRects)
        {
            int rx = mapRect.X + (int)((wr.X - minX) * scale), ry = mapRect.Y + (int)((wr.Y - minY) * scale);
            int rw = Math.Max(2, (int)(wr.Width * scale)), rh = Math.Max(2, (int)(wr.Height * scale));
            g.FillRectangle(_minimapWinBrush, rx, ry, rw, rh);
        }

        int vx = mapRect.X + (int)((viewX - minX) * scale), vy = mapRect.Y + (int)((viewY - minY) * scale);
        int vw = Math.Max(4, (int)(viewW * scale)), vh = Math.Max(4, (int)(viewH * scale));
        g.DrawRectangle(_minimapViewPen, vx, vy, vw, vh);
    }

    private void ShowContextMenuAt(Point mouse, PointF world)
    {
        object? target = HitTestTopmost(world);
        if (_selectedHwnds.Count > 1 && _wm != null)
        {
            var rects = _selectedHwnds.Select(h => _wm.GetWindowWorldRect(h)).Where(r => !r.IsEmpty).ToList();
            if (rects.Any(r => new RectangleF(r.X, r.Y - _settings.TitleBarHeight, r.Width, r.Height + _settings.TitleBarHeight).Contains(world))) { ShowMultiWindowMenu(mouse); return; }
        }

        switch (target)
        {
            case IntPtr h: ShowWindowMenu(mouse, h); return;
            case DroppedFile f: if (!_selectedFiles.Contains(f)) { _selectedFiles.Clear(); _selectedFiles.Add(f); } ShowFileMenu(mouse, f); Invalidate(); return;
            case WorkspaceZone z: ShowZoneMenu(mouse, z); return;
            case StickyNote n: ShowNoteMenu(mouse, n); return;
            case WidgetData w: ShowWidgetMenu(mouse, w); return;
        }
        ShowCustomizationMenu(mouse);
    }

    private void OnWheel(object? s, MouseEventArgs e)
    {
        CancelFade();
        if ((ModifierKeys & Keys.Control) != 0 && _hoveredHwnd != IntPtr.Zero && _wm != null)
        {
            var entry = _wm.GetEntries().FirstOrDefault(x => x.Hwnd == _hoveredHwnd);
            if (entry != null) { entry.Opacity = Math.Clamp(entry.Opacity + (e.Delta > 0 ? 25 : -25), 50, 255); Invalidate(); return; }
        }
        if ((ModifierKeys & Keys.Control) != 0)
        {
            float factor = e.Delta > 0 ? 1.15f : 1f / 1.15f;
            float newZoom = Math.Clamp(_targetZoom * factor, UiConstants.ZoomMin, UiConstants.ZoomMax);
            if (Math.Abs(newZoom - _targetZoom) < 0.001f) return;
            PointF mouse = e.Location, world = new((mouse.X - _targetPan.X) / _targetZoom, (mouse.Y - _targetPan.Y) / _targetZoom);
            _targetZoom = newZoom;
            _targetPan = new PointF(mouse.X - world.X * _targetZoom, mouse.Y - world.Y * _targetZoom);
            KickAnimation();
        }
        else
        {
            float step = e.Delta >= 0 ? 120f : -120f;
            if ((ModifierKeys & Keys.Shift) != 0) _targetPan.X += step;
            else _targetPan.Y += step;
            KickAnimation();
        }
    }

    private void OnDragEnter(object? sender, DragEventArgs e) { e.Effect = (e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop)) ? DragDropEffects.Copy : DragDropEffects.None; }

    private void OnDragDrop(object? sender, DragEventArgs e)
    {
        if (e.Data == null || !e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] files) return;
        Point screenPoint = PointToClient(new Point(e.X, e.Y));
        PointF worldPoint = new((screenPoint.X - _pan.X) / _zoom, (screenPoint.Y - _pan.Y) / _zoom);
        foreach (var file in files) { if (string.IsNullOrWhiteSpace(file)) continue; _settings.DroppedFiles.Add(new DroppedFile { Path = file, X = worldPoint.X, Y = worldPoint.Y }); worldPoint.Y += 90; }
        ScheduleSave(); Invalidate();
    }

    private void OpenDroppedFile(DroppedFile file)
    {
        try
        {
            string ext = Path.GetExtension(file.Path).ToLower();
            bool isExe = ext is ".exe" or ".bat" or ".cmd" or ".vbs" or ".ps1";
            if (isExe && _settings.ConfirmBeforeRunExe) { var r = MessageBox.Show($"{Lang.Get("ConfirmRunExe")}\n\n{file.Path}", Lang.Get("Warning"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning); if (r != DialogResult.Yes) return; }
            if (_settings.FileDropAction == DropAction.OpenFile) Process.Start(new ProcessStartInfo(file.Path) { UseShellExecute = true });
            else { if (File.Exists(file.Path)) Process.Start("explorer.exe", $"/select,\"{file.Path}\""); else if (Directory.Exists(file.Path)) Process.Start("explorer.exe", $"\"{file.Path}\""); }
        }
        catch (Exception ex) { MessageBox.Show($"{Lang.Get("ErrorOpenFile")}\n" + ex.Message, Lang.Get("Error"), MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    private Bitmap GetFileIcon(string path)
    {
        if (_fileIcons.TryGetValue(path, out var icon)) return icon;
        if (_fileIcons.Count > 1000) { var keys = _fileIcons.Keys.Take(_fileIcons.Count / 2).ToList(); foreach (var k in keys) { _fileIcons[k].Dispose(); _fileIcons.Remove(k); } }
        Bitmap bmp = SystemIcons.Application.ToBitmap();
        try
        {
            if (File.Exists(path) || Directory.Exists(path))
            {
                using var ico = Icon.ExtractAssociatedIcon(path);
                if (ico != null && ico.Width > 0 && ico.Height > 0) bmp = ico.ToBitmap();
            }
        }
        catch { }
        _fileIcons[path] = bmp; return bmp;
    }

    private FileLabel GetOrCreateFileLabel(string path, int fontSize)
    {
        var key = (path, fontSize);
        if (_fileLabels.TryGetValue(key, out var cached)) return cached;
        if (_fileLabels.Count > 500) { var toRemove = _fileLabels.Keys.Take(_fileLabels.Count / 2).ToList(); foreach (var k in toRemove) { _fileLabels[k].Bitmap.Dispose(); _fileLabels.Remove(k); } }
        string name = Path.GetFileName(path); if (string.IsNullOrEmpty(name)) name = path;
        using var font = new Font("Segoe UI", fontSize, FontStyle.Regular, GraphicsUnit.Pixel);
        var measure = TextRenderer.MeasureText(name, font);
        int w = Math.Max(4, measure.Width + 4), h = Math.Max(4, measure.Height + 2);
        var bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(_settings.Theme == AppTheme.Light ? Color.FromArgb(180, 255, 255, 255) : Color.FromArgb(180, 20, 20, 25));
            TextRenderer.DrawText(g, name, font, new Rectangle(2, 1, measure.Width, measure.Height), _settings.Theme == AppTheme.Light ? Color.Black : Color.White, TextFormatFlags.NoPrefix);
        }
        var label = new FileLabel { Bitmap = bmp, Width = w, Height = h };
        _fileLabels[key] = label; return label;
    }

    private ModernContextMenuStrip CreateMenu(ToolStripItem[] items, bool showImageMargin = false)
    {
        var menu = new ModernContextMenuStrip { Renderer = _menuRenderer, Font = _menuFont, ShowImageMargin = showImageMargin };
        menu.Items.AddRange(items);
        return menu;
    }

    private void ShowWindowMenu(Point location, IntPtr hwnd)
    {
        var entry = _wm?.GetEntries().FirstOrDefault(x => x.Hwnd == hwnd);
        var titleItem = new ToolStripMenuItem(Lang.Get("Actions")) { Enabled = false };
        var pinItem = new ToolStripMenuItem(entry?.IsPinned == true ? Lang.Get("Unpin") : Lang.Get("Pin"), null, (s, e) => { if (entry != null) { entry.IsPinned = !entry.IsPinned; ScheduleSave(); Invalidate(); } });
        var minItem = new ToolStripMenuItem(Lang.Get("Minimize"), null, (s, e) => { _wm?.MinimizeWindow(hwnd); });
        var closeItem = new ToolStripMenuItem(Lang.Get("Close"), null, (s, e) => { _wm?.CloseWindow(hwnd); });
        var focusItem = new ToolStripMenuItem(Lang.Get("Maximize"), null, (s, e) => { StartZoomToWindow(hwnd, true); });
        
        var menu = CreateMenu(new ToolStripItem[] { titleItem, new ToolStripSeparator(), focusItem, pinItem, minItem, closeItem });
        menu.Show(this, location);
    }

    private void ShowMultiWindowMenu(Point location)
    {
        var titleItem = new ToolStripMenuItem($"{Lang.Get("Align")} ({_selectedHwnds.Count})") { Enabled = false };
        var leftItem = new ToolStripMenuItem(Lang.Get("Left"), null, (s, e) => AlignSelectedWindows("left"));
        var rightItem = new ToolStripMenuItem(Lang.Get("Right"), null, (s, e) => AlignSelectedWindows("right"));
        var topItem = new ToolStripMenuItem(Lang.Get("Top"), null, (s, e) => AlignSelectedWindows("top"));
        var bottomItem = new ToolStripMenuItem(Lang.Get("Bottom"), null, (s, e) => AlignSelectedWindows("bottom"));
        var centerHItem = new ToolStripMenuItem(Lang.Get("CenterH"), null, (s, e) => AlignSelectedWindows("center_h"));
        var centerVItem = new ToolStripMenuItem(Lang.Get("CenterV"), null, (s, e) => AlignSelectedWindows("center_v"));
        
        var menu = CreateMenu(new ToolStripItem[] { titleItem, new ToolStripSeparator(), leftItem, rightItem, topItem, bottomItem, new ToolStripSeparator(), centerHItem, centerVItem });
        menu.Show(this, location);
    }

    private void ShowFileMenu(Point location, DroppedFile file)
    {
        var openItem = new ToolStripMenuItem(Lang.Get("OpenFile"), null, (s, e) => OpenDroppedFile(file));
        var copyPathItem = new ToolStripMenuItem(Lang.Get("CopyPath"), null, (s, e) => { try { Clipboard.SetText(file.Path); } catch { } });
        var openTerminal = new ToolStripMenuItem(Lang.Get("OpenTerminal"), null, (s, e) => { try { string dir = File.Exists(file.Path) ? Path.GetDirectoryName(file.Path) : file.Path; if (dir != null) Process.Start(new ProcessStartInfo("cmd.exe", $"/k cd \"{dir}\"") { UseShellExecute = true }); } catch { } });
        var delItem = new ToolStripMenuItem(Lang.Get("Delete"), null, (s, e) => { foreach (var f in _selectedFiles.ToList()) _settings.DroppedFiles.Remove(f); _selectedFiles.Clear(); ScheduleSave(); Invalidate(); });
        
        var menu = CreateMenu(new ToolStripItem[] { openItem, copyPathItem, openTerminal, new ToolStripSeparator(), delItem });
        menu.Show(this, location);
    }

    private void ShowZoneMenu(Point location, WorkspaceZone zone)
    {
        var editItem = new ToolStripMenuItem(Lang.Get("Settings"), null, (s, e) => { using var form = new ZoneEditForm(zone); if (form.ShowDialog() == DialogResult.OK) { int idx = _settings.Zones.IndexOf(zone); _settings.Zones[idx] = form.ResultZone; ScheduleSave(); Invalidate(); } });
        var delItem = new ToolStripMenuItem(Lang.Get("DeleteZone"), null, (s, e) => { _settings.Zones.Remove(zone); ScheduleSave(); Invalidate(); });
        
        var menu = CreateMenu(new ToolStripItem[] { editItem, new ToolStripSeparator(), delItem });
        menu.Show(this, location);
    }

    private void ShowNoteMenu(Point location, StickyNote note)
    {
        var editItem = new ToolStripMenuItem(Lang.Get("Settings"), null, (s, e) => { 
            using var form = new PresentationEditForm(note); 
            if (form.ShowDialog() == DialogResult.OK) 
            { 
                int idx = _settings.Notes.IndexOf(note); 
                if (_settings.Notes[idx].CachedObjects != null)
                {
                    foreach (var obj in _settings.Notes[idx].CachedObjects) obj.CachedBitmap?.Dispose();
                }
                _settings.Notes[idx] = form.ResultNote; 
                ScheduleSave(); Invalidate(); 
            } 
        });
        var delItem = new ToolStripMenuItem(Lang.Get("DeleteNote"), null, (s, e) => { _settings.Notes.Remove(note); ScheduleSave(); Invalidate(); });
        
        var menu = CreateMenu(new ToolStripItem[] { editItem, new ToolStripSeparator(), delItem });
        menu.Show(this, location);
    }

    private void ShowWidgetMenu(Point location, WidgetData widget)
    {
        var editItem = new ToolStripMenuItem(Lang.Get("Settings"), null, (s, e) => { using var form = new WidgetEditForm(widget); if (form.ShowDialog() == DialogResult.OK) { int idx = _settings.Widgets.IndexOf(widget); _settings.Widgets[idx] = form.ResultWidget; ScheduleSave(); Invalidate(); } });
        var delItem = new ToolStripMenuItem(Lang.Get("DeleteWidget"), null, (s, e) => { _settings.Widgets.Remove(widget); ScheduleSave(); Invalidate(); });
        
        var menu = CreateMenu(new ToolStripItem[] { editItem, delItem });
        menu.Show(this, location);
    }

    private void ShowCustomizationMenu(Point location)
    {
        var addWidgetItem = new ToolStripMenuItem(Lang.Get("AddWidget"));
        addWidgetItem.DropDownItems.Add(new ToolStripMenuItem(Lang.Get("Clock"), null, (s, e) => { _settings.Widgets.Add(new WidgetData { Type = "Clock", X = (-_pan.X + 200) / _zoom, Y = (-_pan.Y + 200) / _zoom, W = 200, H = 120 }); ScheduleSave(); Invalidate(); }));
        addWidgetItem.DropDownItems.Add(new ToolStripMenuItem(Lang.Get("Weather"), null, (s, e) => { _settings.Widgets.Add(new WidgetData { Type = "Weather", X = (-_pan.X + 200) / _zoom, Y = (-_pan.Y + 200) / _zoom, W = 200, H = 120 }); ScheduleSave(); Invalidate(); }));
        addWidgetItem.DropDownItems.Add(new ToolStripMenuItem(Lang.Get("System"), null, (s, e) => { _settings.Widgets.Add(new WidgetData { Type = "System", X = (-_pan.X + 200) / _zoom, Y = (-_pan.Y + 350) / _zoom, W = 200, H = 150 }); ScheduleSave(); Invalidate(); }));

        var addNoteItem = new ToolStripMenuItem(Lang.Get("AddNote"), null, (s, e) => { var n = new StickyNote { X = (-_pan.X + 200) / _zoom, Y = (-_pan.Y + 200) / _zoom }; _settings.Notes.Add(n); using var f = new PresentationEditForm(n); if (f.ShowDialog() == DialogResult.OK) { int idx = _settings.Notes.IndexOf(n); _settings.Notes[idx] = f.ResultNote; } ScheduleSave(); Invalidate(); });
        var addZoneItem = new ToolStripMenuItem(Lang.Get("AddZone"), null, (s, e) => { _settings.Zones.Add(new WorkspaceZone { Name = Lang.Get("AddZone"), X = (-_pan.X + 100) / _zoom, Y = (-_pan.Y + 100) / _zoom, W = 600, H = 400 }); ScheduleSave(); Invalidate(); });
        var settingsItem = new ToolStripMenuItem(Lang.Get("Settings"), null, (s, e) => ShowSettings());

        var menu = CreateMenu(new ToolStripItem[] { addWidgetItem, addNoteItem, addZoneItem, new ToolStripSeparator(), settingsItem }, showImageMargin: true);
        menu.Show(this, location);
    }

    private void AlignSelectedWindows(string alignment)
    {
        if (_wm == null || _selectedHwnds.Count < 2) return;
        var rects = _selectedHwnds.Select(h => new { Hwnd = h, Rect = _wm.GetWindowWorldRect(h) }).Where(x => !x.Rect.IsEmpty).ToList();
        if (rects.Count < 2) return;

        float minX = rects.Min(x => x.Rect.X);
        float maxX = rects.Max(x => x.Rect.Right);
        float minY = rects.Min(x => x.Rect.Y);
        float maxY = rects.Max(x => x.Rect.Bottom);
        float centerX = (minX + maxX) / 2f;
        float centerY = (minY + maxY) / 2f;

        foreach (var item in rects)
        {
            float newX = item.Rect.X, newY = item.Rect.Y;
            switch (alignment)
            {
                case "left": newX = minX; break;
                case "right": newX = maxX - item.Rect.Width; break;
                case "top": newY = minY; break;
                case "bottom": newY = maxY - item.Rect.Height; break;
                case "center_h": newX = centerX - item.Rect.Width / 2f; break;
                case "center_v": newY = centerY - item.Rect.Height / 2f; break;
            }
            _wm.MoveWindow(item.Hwnd, newX, newY);
        }
        ScheduleSave(); Invalidate();
    }

    private void ShowCommandPalette()
    {
        var items = new List<(string title, string sub, object tag)>();
        if (_wm != null) { foreach (var e in _wm.GetEntries().Where(x => !x.IsForeground)) items.Add((e.Title, Lang.Get("Windows"), e.Hwnd)); }
        foreach (var f in _settings.DroppedFiles) items.Add((Path.GetFileName(f.Path), Lang.Get("OpenFile"), f));

        using var form = new CommandPaletteForm(items);
        if (form.ShowDialog() == DialogResult.OK && form.SelectedItem != null)
        {
            if (form.SelectedItem is IntPtr hwnd) { _selectedHwnds.Clear(); _selectedHwnds.Add(hwnd); StartZoomToWindow(hwnd, true); }
            else if (form.SelectedItem is DroppedFile file) { _selectedFiles.Clear(); _selectedFiles.Add(file); OpenDroppedFile(file); }
        }
    }

    private void ResetZoomAndPan()
    {
        _pendingActivateHwnd = IntPtr.Zero;
        _targetZoom = 1.0f;
        _targetPan = new PointF(ClientSize.Width / 2f, ClientSize.Height / 2f);
        KickAnimation();
    }

    private void LoadWallpaperFolder(string folder)
    {
        _wallpaperPaths.Clear();
        string[] extensions = { "*.jpg", "*.jpeg", "*.png", "*.bmp" };
        foreach (var ext in extensions) _wallpaperPaths.AddRange(Directory.GetFiles(folder, ext));
        if (_wallpaperPaths.Count > 0)
        {
            _currentWallpaperIndex = 0;
            LoadWallpaperImage(_wallpaperPaths[_currentWallpaperIndex]);
            _settings.WallpaperFolder = folder;
            _slideshowTimer.Stop();
            if (_settings.SlideshowEnabled) _slideshowTimer.Start();
        }
    }

    private void NextWallpaper() { if (_wallpaperPaths.Count == 0) return; _currentWallpaperIndex = (_currentWallpaperIndex + 1) % _wallpaperPaths.Count; LoadWallpaperImage(_wallpaperPaths[_currentWallpaperIndex]); }

    private async void LoadWallpaperImage(string path)
    {
        int gen = ++_wallpaperLoadGeneration;
        try
        {
            int w = ClientSize.Width, h = ClientSize.Height;
            if (w <= 0 || h <= 0) return;
            var mode = _settings.WallpaperMode;
            var bgColor = _settings.BgColor;
            var pathCopy = path;

            var (source, rendered) = await Task.Run(() => LoadAndRenderWallpaper(pathCopy, w, h, mode, bgColor));

            if (gen != _wallpaperLoadGeneration) { source?.Dispose(); rendered?.Dispose(); return; }
            if (IsDisposed || source == null || rendered == null) { source?.Dispose(); rendered?.Dispose(); return; }

            if (_currentWallpaperImg == null)
            {
                _currentWallpaperImg = source;
                _cachedWallpaper?.Dispose();
                _cachedWallpaper = rendered;
                _fadeAlpha = 255;
                Invalidate();
            }
            else
            {
                _nextWallpaperImg?.Dispose();
                _nextWallpaperImg = source;
                _cachedNextWallpaper?.Dispose();
                _cachedNextWallpaper = rendered;
                _fadeAlpha = 0;
                _fadeStartMs = _animClock.ElapsedMilliseconds;
                CaptureStaticContent();
                _fadeInProgress = true;
                _fadeTimer.Start();
            }
        }
        catch (Exception ex) { Logger.Error("LoadWallpaperImage", ex); }
    }

    private static (Bitmap? source, Bitmap? rendered) LoadAndRenderWallpaper(string path, int w, int h, WallpaperMode mode, Color bgColor)
    {
        Bitmap? source = null;
        try
        {
            using var fs = File.OpenRead(path);
            using var tmp = new Bitmap(fs);
            if (tmp.Width <= 0 || tmp.Height <= 0) return (null, null);
            source = new Bitmap(tmp);
            var rendered = RenderWallpaper(source, w, h, mode, bgColor);
            if (rendered == null) { source.Dispose(); return (null, null); }
            return (source, rendered);
        }
        catch (Exception ex)
        {
            Logger.Error("LoadAndRenderWallpaper", ex);
            source?.Dispose();
            return (null, null);
        }
    }

    private static Bitmap? RenderWallpaper(Image img, int width, int height, WallpaperMode mode, Color bgColor)
    {
        try
        {
            if (width <= 0 || height <= 0 || img == null || img.Width <= 0 || img.Height <= 0) return null;
            var bmp = new Bitmap(width, height);
            using var g = Graphics.FromImage(bmp);
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            g.PixelOffsetMode = PixelOffsetMode.HighSpeed;
            g.CompositingQuality = CompositingQuality.HighSpeed;
            g.Clear(bgColor);

            switch (mode)
            {
                case WallpaperMode.Fill:
                    float sf = Math.Max((float)width / img.Width, (float)height / img.Height);
                    int wf = (int)(img.Width * sf), hf = (int)(img.Height * sf);
                    g.DrawImage(img, (width - wf) / 2, (height - hf) / 2, wf, hf);
                    break;
                case WallpaperMode.Fit:
                    float sfit = Math.Min((float)width / img.Width, (float)height / img.Height);
                    int wfit = (int)(img.Width * sfit), hfit = (int)(img.Height * sfit);
                    g.DrawImage(img, (width - wfit) / 2, (height - hfit) / 2, wfit, hfit);
                    break;
                case WallpaperMode.Center:
                    g.DrawImageUnscaled(img, (width - img.Width) / 2, (height - img.Height) / 2);
                    break;
                case WallpaperMode.Stretch:
                    g.DrawImage(img, 0, 0, width, height);
                    break;
                case WallpaperMode.Tile:
                    using (var tb = new TextureBrush(img)) g.FillRectangle(tb, 0, 0, width, height);
                    break;
            }
            return bmp;
        }
        catch (Exception ex)
        {
            Logger.Error("RenderWallpaper", ex);
            return null;
        }
    }

    private async Task RebuildWallpaperCacheAsync()
    {
        int gen = ++_wallpaperRebuildGeneration;
        var curImg = _currentWallpaperImg;
        var nextImg = _nextWallpaperImg;
        if (curImg == null && nextImg == null) return;

        int w = ClientSize.Width, h = ClientSize.Height;
        if (w <= 0 || h <= 0) return;
        var mode = _settings.WallpaperMode;
        var bgColor = _settings.BgColor;

        var (curRendered, nextRendered) = await Task.Run(() => (
            curImg != null ? RenderWallpaper(curImg, w, h, mode, bgColor) : null,
            nextImg != null ? RenderWallpaper(nextImg, w, h, mode, bgColor) : null
        ));

        if (gen != _wallpaperRebuildGeneration || IsDisposed)
        {
            curRendered?.Dispose(); nextRendered?.Dispose();
            return;
        }

        if (curRendered != null) { _cachedWallpaper?.Dispose(); _cachedWallpaper = curRendered; }
        if (nextRendered != null) { _cachedNextWallpaper?.Dispose(); _cachedNextWallpaper = nextRendered; }
        if (!_fadeInProgress) Invalidate();
    }

    private void FadeTimer_Tick(object? sender, EventArgs e)
    {
        double t = (_animClock.ElapsedMilliseconds - _fadeStartMs) / (double)FadeDurationMs;
        if (t >= 1.0)
        {
            _fadeAlpha = 255;
            _fadeInProgress = false;
            _fadeTimer.Stop();
            _currentWallpaperImg?.Dispose(); _currentWallpaperImg = _nextWallpaperImg; _nextWallpaperImg = null;
            _cachedWallpaper?.Dispose(); _cachedWallpaper = _cachedNextWallpaper; _cachedNextWallpaper = null;
            _fadeStaticFrame?.Dispose(); _fadeStaticFrame = null;
        }
        else
        {
            if (t < 0) t = 0;
            float f = (float)(t * t * (3.0 - 2.0 * t));
            _fadeAlpha = (int)Math.Round(255f * f);
        }
        Invalidate();
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == NativeMethods.WM_HOTKEY && m.WParam.ToInt32() == HotkeyIdMinimize)
        {
            IntPtr activeHwnd = NativeMethods.GetForegroundWindow();
            if (activeHwnd != IntPtr.Zero && activeHwnd != this.Handle) _wm?.MinimizeWindow(activeHwnd);
            else if (_selectedHwnds.Count > 0) { foreach (var h in _selectedHwnds) _wm?.MinimizeWindow(h); _selectedHwnds.Clear(); Invalidate(); }
        }
        base.WndProc(ref m);
    }

    private void ShowSettings()
    {
        try
        {
            var backup = _settings.Clone();
            using var form = new SettingsForm(_settings) { TopMost = true, StartPosition = FormStartPosition.CenterScreen };
            form.LivePreviewRequested += (draft) =>
            {
                bool colorChanged = _settings.BgColor != draft.BgColor
                                    || _settings.GridColor != draft.GridColor
                                    || _settings.AxisColor != draft.AxisColor;
                _settings.BgColor = draft.BgColor;
                _settings.GridColor = draft.GridColor;
                _settings.AxisColor = draft.AxisColor;
                if (colorChanged) RebuildThemeResources();
                _settings.ShowGrid = draft.ShowGrid;
                _settings.DotGrid = draft.DotGrid;
                _settings.ShowMinimap = draft.ShowMinimap;
                _settings.ShowHUD = draft.ShowHUD;
                _settings.GridSize = draft.GridSize;
                _settings.TitleBarHeight = draft.TitleBarHeight;
                if (_settings.WallpaperMode != draft.WallpaperMode)
                {
                    _settings.WallpaperMode = draft.WallpaperMode;
                    _ = RebuildWallpaperCacheAsync();
                }
                Invalidate();
            };

            if (form.ShowDialog(this) == DialogResult.OK)
            {
                string oldWallFolder = _settings.WallpaperFolder;
                bool langChanged = _settings.Language != form.Result.Language;

                _settings.CopyFrom(form.Result);
                _settings.Save();

                if (langChanged)
                {
                    Lang.SetLanguage(_settings.Language);
                    this.Text = Lang.Get("AppName");
                    if (_trayIcon != null) _trayIcon.Text = Lang.Get("AppName");
                    Invalidate();
                }

                RegisterGlobalMinimizeHotkey();

                _autoSaveLayoutTimer.Stop();
                _autoSaveLayoutTimer.Interval = Math.Max(5, _settings.AutoSaveLayoutIntervalSeconds) * 1000;
                if (_settings.AutoSaveLayout) _autoSaveLayoutTimer.Start();

                _slideshowTimer.Stop();
                _slideshowTimer.Interval = Math.Max(1, _settings.SlideshowIntervalSeconds) * 1000;
                if (_settings.SlideshowEnabled) _slideshowTimer.Start();

                if (oldWallFolder != _settings.WallpaperFolder && !string.IsNullOrEmpty(_settings.WallpaperFolder) && Directory.Exists(_settings.WallpaperFolder))
                    LoadWallpaperFolder(_settings.WallpaperFolder);

                _titleFont?.Dispose();
                _titleFont = new Font("Segoe UI", _settings.TitleFontSize, FontStyle.Regular, GraphicsUnit.Pixel);
                foreach (var f in _scaledFontCache.Values) f.Dispose(); _scaledFontCache.Clear();
                RebuildThemeResources();
                try { _wm?.Refresh(); } catch { }
                Invalidate();
            }
            else { _settings.CopyFrom(backup); RebuildThemeResources(); Invalidate(); }
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message + "\n\n" + ex.StackTrace, Lang.Get("Error"), MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}