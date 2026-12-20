using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace EndlessDesktop;

public partial class Form1 : Form
{
    // ═══════════════════════════════════════════════════════════
    //  Константы и типы
    // ═══════════════════════════════════════════════════════════

    private const float ResizeGrip = 14f;
    private const int HotkeyId = 0xED01;
    private const int PaletteHotkeyId = 0xED02;   // Ctrl+Alt+K — палитра команд, даже если фокус у другого окна

    private enum DragMode
    {
        None, Pan, MoveWindow, ResizeWindow, MoveWidget, ResizeWidget,
        MoveZone, ResizeZone, MoveFile, Draw, Erase, PaintSlider, Minimap, Marquee, MoveHud
    }

    // ═══════════════════════════════════════════════════════════
    //  Состояние
    // ═══════════════════════════════════════════════════════════

    private readonly CanvasSettings _settings;
    private WindowManager _wm = null!;

    // Кадровый цикл работает в простое приложения (Application.Idle): пока в очереди есть ввод — кадры не рисуются,
    // поэтому анимация не может перегрузить интерфейс. Темп кадров задаёт вертикальная синхронизация (DwmFlush).
    private readonly ManualResetEventSlim _frameWanted = new(false);
    private bool _idleHooked;
    private bool _painted;
    private bool _dwmFlushUnreliable;
    private System.Windows.Forms.Timer? _safeTimer;
    private readonly object _frameTimerLock = new();
 private System.Threading.Timer? _frameTimer;
    private long _lastErrorLogTick;
    private readonly System.Windows.Forms.Timer _widgetTimer = new() { Interval = 1000 };
    private readonly System.Windows.Forms.Timer _slideshowTimer = new() { Interval = 10000 };
    private readonly System.Windows.Forms.Timer _autoSaveTimer = new() { Interval = 30000 };
    private readonly System.Windows.Forms.Timer _saveDebounce = new() { Interval = 600 };
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private double _lastFrame;

    private float _zoom = 1f, _targetZoom = 1f;
    private PointF _pan, _targetPan, _panVelocity;

    private DragMode _drag;
    private object? _dragTarget, _hover;
    private PointF _dragWorld, _dragOffset, _dragSize;
    private float _dragAspect;
    /// Границы мира, зафиксированные в момент начала перетаскивания. Прилипание к краям
    /// идёт по ним, а не по текущему виду камеры — иначе объект «прилипает» к экрану и
    /// VISUALLY замирает относительно камеры при перетаскивании к краю вида.
    private RectangleF _dragSnapBounds;
    private Point _lastMouse, _marqueeStart;
    private Rectangle _marquee;
    private long _lastMoveTick, _lastHoverTick;
    private bool _spaceHeld, _drawMode;
    private StrokeData? _stroke;
    private readonly HashSet<object> _multi = new();
    private readonly List<(PointF A, PointF B)> _snapGuides = new();

    private Bitmap? _wallpaper, _wallpaperPrev;
    private float _fade = 1f;
    private bool _fading;
    private string _wallpaperSig = "";
    private List<string> _wallpaperFiles = new();
    private int _wallpaperIndex;
    private readonly SemaphoreSlim _wallpaperGate = new(1, 1);
    private int _wallpaperJob;

    private NotifyIcon? _tray;
    private bool _reallyExit, _trayHintShown, _hiddenForFullscreen;

    private Rectangle _hudRect;
    private PointF _hudDragOffset;
    private readonly AnimTable _anim = new();
    private float _frameDt = 1f / 60f;
    /// Тики RenderLoop (камера/анимация) — счётчик для диагностики частоты анимации.
    private long _tickCount;
    private bool _inTray;
    private int _modalDepth;
    private Point _cursorPos;

    // Наведение на части окна (плашка, кнопки, угол) и плавный полёт камеры.
    private EntryPart _hoverPart;
    private bool _flightActive;
    private double _flightStart;
    private float _flightDur = 0.6f, _fz0, _fz1;
    private PointF _fc0, _fc1;
    private IntPtr _pendingOpen;

    private readonly Dictionary<string, Icon> _fileIcons = new();
    private readonly Dictionary<string, WindowManager.Entry> _entryByTitle = new();
    private bool _entryCacheDirty = true;

    public CanvasSettings Settings => _settings;
    public WindowManager Windows => _wm;
    public bool DrawMode => _drawMode;

    // ═══════════════════════════════════════════════════════════
    //  Конструктор
    // ═══════════════════════════════════════════════════════════

    public Form1()
    {
        _settings = CanvasSettings.Load();

        Text = Lang.Get("AppName");
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        // Холст занимает рабочую область (без панели задач) и не имеет кнопки на панели задач.
        ShowInTaskbar = false;
        WindowState = FormWindowState.Normal;
        Bounds = Screen.PrimaryScreen!.WorkingArea;
        KeyPreview = true;
        AllowDrop = true;
        BackColor = _settings.BgColor;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint
               | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);

        _zoom = _targetZoom = _settings.Zoom;
        _pan = _targetPan = new PointF(_settings.PanX, _settings.PanY);
        ApplyCssTheme();
        RebuildThemeResources();

        _widgetTimer.Tick += OnWidgetTick;
        _slideshowTimer.Tick += (s, e) => NextWallpaper();
        _autoSaveTimer.Tick += (s, e) => { if (_settings.AutoSaveLayout) SaveAll(); };
        _saveDebounce.Tick += (s, e) => { _saveDebounce.Stop(); SaveAll(); };

        Load += OnLoad;
        FormClosing += OnClosing;
        Activated += (s, e) => { _wm?.ShowAllWindows(); KickAnimation(); Invalidate(); };
        MouseDown += OnMouseDown;
        MouseMove += OnMouseMove;
        MouseUp += OnMouseUp;
        MouseWheel += OnMouseWheel;
        MouseDoubleClick += OnMouseDoubleClick;
        KeyDown += OnKeyDown;
        KeyUp += OnKeyUp;
        DragEnter += OnDragEnter;
        DragDrop += OnDragDrop;
        Resize += (s, e) =>
        {
            // @media (min-width/max-width) считается по размеру окна, а не по монитору.
            Css.CssSkin.SetViewport(ClientSize.Width, ClientSize.Height);
            _ = RebuildWallpaperAsync();
            Invalidate();
        };
        CssTheme.MediaChanged += OnCssMediaChanged;
    }

    /// Контекст @media сменился (окно изменило размер): Sx уже пересобран — обновляем кисти и кисти-текст.
    private void OnCssMediaChanged()
    {
        if (IsDisposed || !IsHandleCreated) return;
        if (InvokeRequired) { BeginInvoke(new Action(OnCssMediaChanged)); return; }
        RebuildThemeResources();
        KickAnimation();
        Invalidate();
    }

    // ═══════════════════════════════════════════════════════════
    //  Жизненный цикл
    // ═══════════════════════════════════════════════════════════

    private async void OnLoad(object? sender, EventArgs e)
    {
        NativeMethods.timeBeginPeriod(1);
        StartVsync();
        SystemEvents.DisplaySettingsChanged += OnDisplayChanged;

        _wm = new WindowManager(Handle, _settings);
        _wm.EntriesChanged += () => { _entryCacheDirty = true; KickAnimation(); Invalidate(); };
        _wm.WindowBroughtToForeground += h => { _entryCacheDirty = true; Invalidate(); };
        _wm.ExternalActivation += OnExternalActivation;
        _wm.StartHooks(this);

        BuildTray();
        RegisterHotkeys();
        HardwareMonitor.Start();
        ModCatalog.Changed += OnModCatalogChanged;
        ApplyTopMost();

        _ = RebuildWallpaperAsync();
        _widgetTimer.Start();
        ApplySlideshowSettings();
        ApplyAutoSaveSettings();

        bool bench = Environment.GetCommandLineArgs().Skip(1).Contains("--bench", StringComparer.OrdinalIgnoreCase);
        Logger.Log($"[OnLoad] StartMinimizedToTray={_settings.StartMinimizedToTray} bench={bench}");
        if (_settings.StartMinimizedToTray && !bench) { Hide(); _inTray = true; }
        // --bench: диагностика (замеры DWM) — холст всегда на переднем плане, чтобы синтетический ввод
        // попадал в EndlessDesktop, а не в окно под ним.
        if (bench) { ShowFromTray(); BringToFront(); Activate(); Logger.Log("[OnLoad] bench: холст выведен на передний план"); }

        KickAnimation();
        await InitModsAsync();
        _ = AutoCheckModsAsync();
    }

    private void OnClosing(object? sender, FormClosingEventArgs e)
    {
        if (_settings.ExitToTray && !_reallyExit && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
            _inTray = true;
            if (!_trayHintShown)
            {
                _trayHintShown = true;
                _tray?.ShowBalloonTip(1500, Lang.Get("AppName"), Lang.Get("TrayMinimized"), ToolTipIcon.Info);
            }
            return;
        }

        ModCatalog.Changed -= OnModCatalogChanged;
        SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
        SaveAll();
        UnregisterHotkeys();
        StopVsync();
        _widgetTimer.Stop(); _slideshowTimer.Stop();
        _autoSaveTimer.Stop(); _saveDebounce.Stop();

        foreach (var w in _settings.Widgets) w.CachedMod = null;
        _wm?.StopHooks();
        HardwareMonitor.Stop();

        // Наблюдатель за темой обязан быть остановлен: иначе FileSystemWatcher и его таймер
        // переживут форму и будут держать обработчики.
        if (_themeWatcher != null) { _themeWatcher.Dispose(); _themeWatcher = null; }

        DisposeGraphics();
        if (_tray != null) { _tray.Visible = false; _tray.Dispose(); }
        NativeMethods.timeEndPeriod(1);
    }

    // ═══════════════════════════════════════════════════════════
    //  Моды
    // ═══════════════════════════════════════════════════════════

    private void OnModCatalogChanged()
    {
        // Событие приходит из фоновых продолжений; к закрытому окну BeginInvoke бросал бы исключение.
        if (IsDisposed || !IsHandleCreated) return;
        try { BeginInvoke(new Action(Invalidate)); }
        catch (InvalidOperationException) { }
    }

    private async Task InitModsAsync()
    {
        ModCatalog.EnsureFolder();
        await ModCatalog.ScanAsync();
        await AttachModsAsync();
    }

    private async Task AttachModsAsync()
    {
        bool changed = false;

        // Копия списка: пока идут await, пользователь может добавить/удалить виджет —
        // перечисление «живого» списка падало с «Collection was modified».
        foreach (var w in _settings.Widgets.ToList())
        {
            if (!w.IsMod || w.CachedMod != null) continue;

            IWidgetMod? mod = null;
            if (!string.IsNullOrEmpty(w.ModId)) mod = await ModCatalog.CreateAsync(w.ModId);
            if (mod == null && !string.IsNullOrEmpty(w.CustomModCode))
                mod = await ModLoader.CompileAsync(w.CustomModCode, showErrors: false);

            if (mod == null)
            {
                var info = string.IsNullOrEmpty(w.ModId) ? null : ModCatalog.Find(w.ModId);
                w.LoadError = info?.Error ?? Lang.Get("CompileError");
                continue;
            }

            if (w.CachedMod != null) continue;   // пока ждали, мод уже подключил параллельный вызов
            w.CachedMod = mod;
            w.LoadError = null;
            if (w.W < 60) w.W = 220;
            if (w.H < 40) w.H = 150;
            changed = true;
        }
        if (changed && !IsDisposed) Invalidate();
    }

    private async Task AddModWidgetAsync(string modId, PointF world)
    {
        var w = ModCatalog.CreateWidget(modId, world.X, world.Y);
        w.X -= w.W / 2; w.Y -= w.H / 2;
        w.BornTick = Environment.TickCount64;   // плавное появление
        _settings.Widgets.Add(w);
        KickAnimation();
        await AttachModsAsync();
        ScheduleSave();
        Invalidate();
    }

    /// Тихая проверка обновлений при старте (включается в Настройки → Моды).
    /// Ничего не устанавливает — только подсказывает в трее.
    private async Task AutoCheckModsAsync()
    {
        try
        {
            var updates = await ModUpdater.AutoCheckAsync();
            if (updates.Count == 0 || IsDisposed) return;

            string names = string.Join(", ", updates.Take(3).Select(u => u.Name)) + (updates.Count > 3 ? "…" : "");
            _tray?.ShowBalloonTip(6000, Lang.Get("Marketplace"),
                Lang.Tr($"Доступны обновления модов ({updates.Count}): {names}\nПКМ по холсту → «Обновления модов».",
                        $"Mod updates available ({updates.Count}): {names}\nRight-click the canvas → \"Mod updates\"."),
                ToolTipIcon.Info);
        }
        catch (Exception ex) { Logger.Error("AutoCheckMods", ex); }
    }

    private void OnWidgetTick(object? sender, EventArgs e)
    {
        CheckFullscreen();

        foreach (var w in _settings.Widgets)
        {
            if (w.CachedMod == null) continue;
            try { w.CachedMod.Update(); }
            catch (Exception ex) { Logger.Error("Mod.Update " + w.ModId, ex); }
        }
        _anim.Prune(IsAnimKeyAlive);
        if (!_fading) Invalidate();
    }

    // ═══════════════════════════════════════════════════════════
    //  Анимация
    // ═══════════════════════════════════════════════════════════

    private void StartVsync()
    {
        if (_idleHooked) return;
        _idleHooked = true;

        // Аварийный режим: если создать файл %AppData%\EndlessDesktop\safe-mode.txt, кадры будут идти от обычного таймера
        // (как в самой первой версии) — на случай, если на конкретном компьютере цикл по vsync ведёт себя плохо.
        if (File.Exists(Path.Combine(AppPaths.Root, "safe-mode.txt")))
        {
            _safeTimer = new System.Windows.Forms.Timer { Interval = 16 };
            _safeTimer.Tick += (s, e) =>
            {
                if (!_frameWanted.IsSet || IsDisposed || _inRenderLoop) return;
                try { RenderLoop(); }
                catch (Exception ex) { LogFrameError("RenderLoop(safe)", ex); _frameWanted.Reset(); }
            };
            _safeTimer.Start();
            Logger.Log("Кадровый цикл: аварийный режим (safe-mode.txt)");
            return;
        }
        // Кадры идут от таймера с высоким разрешением, который ПИЩЕТ WM_PAINT (приоритет 0, всегда
        // диспетчеризуется, не подавляется DoEvents). Это единственный надёжный способ гнать кадровый
        // цикл во время жеста: Application.Idle срабатывает только когда очередь пуста, а при непрерывном
        // движении мыши очередь забита WM_MOUSEMOVE/WM_MOUSEWHEEL — Idle не приходит, WM_TIMER (низкий
        // приоритет) тоже голодает. Отсюда «прилипают» DWM-превью и телепорт после отпускания.
        StartFrameTimer();
        Application.Idle += OnIdleFrame;
    }

    private void StopVsync()
    {
        if (_safeTimer != null) { _safeTimer.Stop(); _safeTimer.Dispose(); _safeTimer = null; }
        else if (_idleHooked) Application.Idle -= OnIdleFrame;
        StopFrameTimer();
        _idleHooked = false;
        _frameWanted.Reset();
    }

    // Высокорезкий таймер кадров: пинает WM_PAINT, чтобы цикл рисования крутился даже при забитой
    // очереди ввода. Запускается на время жеста/полёта, глушится, когда всё успокоилось.
    private void StartFrameTimer()
    {
        lock (_frameTimerLock)
        {
            _frameTimer ??= new System.Threading.Timer(OnFrameTimerTick, null, Timeout.Infinite, Timeout.Infinite);
            _frameTimer.Change(8, 8);
        }
    }

    private void StopFrameTimer()
    {
        lock (_frameTimerLock) { _frameTimer?.Change(Timeout.Infinite, Timeout.Infinite); }
    }

    private void OnFrameTimerTick(object? state)
    {
        // Тик приходит из пула потоков: маршалим в UI-поток и тянем кадр НАПРЯМУЮ (RenderLoop сам
        // обновляет DWM-превью через FlushNow и перерисовывает холст). BeginInvoke — приоритетная
        // очередь, WM_MOUSEMOVE её не переполняет, поэтому кадр идёт даже при непрерывном движении мыши.
        if (IsDisposed || !IsHandleCreated) return;
        // Кадры нужны только пока идёт анимация/жест/полёт — иначе не будим UI Thread лишний раз.
        if (_drag == DragMode.None && !_flightActive && !_frameWanted.IsSet) { StopFrameTimer(); return; }
        try { BeginInvoke(new Action(RenderFrame)); } catch { }
    }

    // Защита от реентранции: DoEvents внутри RenderLoop диспетчеризует отложенные BeginInvoke(RenderFrame);
    // без флага RenderFrame входил бы в RenderLoop рекурсивно - стек переполнялся (0xC00000FD).
    private bool _inRenderLoop;

    private void RenderFrame()
    {
        if (IsDisposed || !IsHandleCreated) return;
        if (_inRenderLoop) return;
        if (_drag == DragMode.None && !_flightActive && !_frameWanted.IsSet) { StopFrameTimer(); return; }
        try { RenderLoop(); }
        catch (Exception ex) { LogFrameError("RenderLoop(frame)", ex); }
    }

    private void OnIdleFrame(object? sender, EventArgs e)
    {
        // Раньше цикл уступал дорогу ЛЮБОМУ сообщению в очереди: при непрерывном движении мыши кадры
        // не рисовались вообще, и перетаскивание шло рывками (24 курсорных события → 0 кадров).
        // Теперь кадр рисуется всегда, а очередь разбирается между кадрами и внутри RenderLoop.
        while (_frameWanted.IsSet && !IsDisposed && IsHandleCreated)
        {
            _inRenderLoop = true;
            try { RenderLoop(); }
            catch (Exception ex)
            {
                LogFrameError("RenderLoop", ex);
                _frameWanted.Reset();   // сбой в кадре не должен превращаться в бесконечный цикл
                return;
            }
            finally { _inRenderLoop = false; }

            if (!_frameWanted.IsSet) break;

            bool painted = _painted;
            _painted = false;
            // Ждём следующий кадр композитора (vsync) — анимация синхронна монитору.
            if (painted && !_dwmFlushUnreliable)
            {
                long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                int hr = NativeMethods.DwmFlush();
                double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                if (hr != 0 || ms > 150) _dwmFlushUnreliable = true;   // композитор не отвечает как нужно — дальше без ожидания
            }

            // Нижний предел длительности кадра убран: он добавлял до 5 мс к каждому кадру.
            // Вместо сна — короткий разбор очереди, чтобы ввод не ждал конца анимации.
            if (_frameWanted.IsSet) System.Windows.Forms.Application.DoEvents();
        }
    }

    /// Пишет ошибку кадра в лог не чаще раза в две секунды (иначе лог и диск становились бы «узким местом»).
    private void LogFrameError(string where, Exception ex)
    {
        long now = Environment.TickCount64;
        if (now - _lastErrorLogTick < 2000) return;
        _lastErrorLogTick = now;
        Logger.Error(where, ex);
    }

    /// Запускает кадровый цикл (если он ещё не идёт). Вызывать только из потока интерфейса.
    private void KickAnimation()
    {
        if (!IsHandleCreated || IsDisposed || _frameWanted.IsSet) return;
        _lastFrame = _clock.Elapsed.TotalSeconds;
        _frameWanted.Set();
        // Во время жеста Application.Idle не срабатывает (очередь забита вводом), поэтому кадры
        // должен тянуть высокорезкий таймер — иначе превью «прилипают» к камере и телепортируются после отпускания.
        // Кадры нужны и когда камера «догоняет» цель (_targetZoom/_targetPan отличаются от
        // _zoom/_pan): иначе при зуме Application.Idle не срабатывает под WM_MOUSEWHEEL, кадры
        // не идут, превью стоят на месте и «догоняют» после отпускания.
        if (_drag != DragMode.None || _flightActive || _targetZoom != _zoom || _targetPan != _pan) StartFrameTimer();
    }

    // ─────────── полёт камеры ───────────

    private void CancelFlight()
    {
        _flightActive = false;
        _pendingOpen = IntPtr.Zero;
    }

    /// Плавно переносит камеру так, чтобы мировая точка `center` оказалась в центре экрана при масштабе `zoom`.
    private void StartFlight(float zoom, PointF center, IntPtr openWhenDone)
    {
        _fz0 = Math.Max(0.0001f, _zoom);
        _fz1 = UiConstants.SafeZoom(zoom);
        _fc0 = new PointF((ClientSize.Width / 2f - _pan.X) / _fz0, (ClientSize.Height / 2f - _pan.Y) / _fz0);
        _fc1 = center;
        _panVelocity = PointF.Empty;

        // Длительность растёт с расстоянием и изменением масштаба, скорость — из настроек (FlightSpeed).
        float dist = MathF.Sqrt((_fc1.X - _fc0.X) * (_fc1.X - _fc0.X) + (_fc1.Y - _fc0.Y) * (_fc1.Y - _fc0.Y)) * _fz1;
        float far = Math.Clamp(dist / Math.Max(400f, ClientSize.Width), 0f, 2f);
        float zoomJump = MathF.Abs(MathF.Log(_fz1 / _fz0));
        float speed = Math.Clamp(_settings.FlightSpeed, 1f, 20f) / 6f;
        _flightDur = Math.Clamp((0.38f + 0.16f * far + 0.10f * zoomJump) / speed, 0.18f, 1.4f);

        _flightStart = _clock.Elapsed.TotalSeconds;
        _flightActive = true;
        _pendingOpen = openWhenDone;
        KickAnimation();
    }

    private void FinishFlight()
    {
        _zoom = _targetZoom = _fz1;
        _pan = _targetPan = new PointF(ClientSize.Width / 2f - _fc1.X * _fz1, ClientSize.Height / 2f - _fc1.Y * _fz1);
        _flightActive = false;

        var hwnd = _pendingOpen;
        _pendingOpen = IntPtr.Zero;
        if (hwnd != IntPtr.Zero) OpenRealWindow(hwnd);
    }

    /// Открывает реальное окно ровно поверх его превью: тот же размер и то же положение на экране.
    private void OpenRealWindow(IntPtr hwnd)
    {
        if (_wm == null) return;
        var entry = _wm.GetEntries().FirstOrDefault(x => x.Hwnd == hwnd);
        if (entry == null) return;
        var local = WindowManager.ScreenRect(entry, _zoom, _pan);
        var origin = PointToScreen(Point.Empty);
        _wm.ActivateWindowAt(hwnd, new Rectangle(local.X + origin.X, local.Y + origin.Y, local.Width, local.Height));
        Invalidate();
    }

    /// Камера подлетает к окну; реальное окно открывается только когда камера долетела.
    /// Масштаб подбирается так, чтобы окно на экране было своего настоящего размера (если помещается).
    private void OpenWindowWithFlight(WindowManager.Entry e)
    {
        if (_wm == null) return;
        if (!e.Shown) { _wm.ActivateWindow(e.Hwnd, _zoom, _pan, ClientSize); return; }

        var real = _wm.RealSizeOf(e.Hwnd);
        float ww = Math.Max(1f, e.WorldRect.Width), wh = Math.Max(1f, e.WorldRect.Height);
        float zReal = real.Width / ww;                                  // ширина на экране == реальная ширина окна
        float zFit = MathF.Min(ClientSize.Width * 0.96f / ww, ClientSize.Height * 0.94f / wh);
        // Никогда не приближаем сильнее 1:1 — иначе окно открывалось БОЛЬШЕ своего реального размера
        // (это и был баг «окно увеличивается при открытии»).
        float z = MathF.Min(1f, MathF.Min(zReal, zFit));

        var center = new PointF(e.WorldRect.X + ww / 2f, e.WorldRect.Y + wh / 2f);
        _wm.BringToFront(e.Hwnd);
        _multi.Clear();
        StartFlight(z, center, e.Hwnd);
    }

    /// Окно включили снаружи (панель задач, Alt+Tab): подлетаем камерой к нему на нашем рабочем столе,
    /// как если бы пользователь нажал «Открыть» на плашке. Само окно уже открыто системой.
    private void OnExternalActivation(IntPtr hwnd)
    {
        if (_wm == null || _inTray || !Visible || IsDisposed) return;
        var e = _wm.GetEntries().FirstOrDefault(x => x.Hwnd == hwnd);
        if (e == null) return;

        // Окно уже показано системой — оставляем его как есть, но камера должна приехать к нему целиком.
        float ww = Math.Max(1f, e.WorldRect.Width), wh = Math.Max(1f, e.WorldRect.Height);
        float zFit = MathF.Min(ClientSize.Width * 0.94f / ww, ClientSize.Height * 0.92f / wh);
        float z = MathF.Min(_zoom * 1.6f + 0.15f, zFit);
        // Если окно уже видно достаточно крупно, камеру не дёргаем — только подстраиваем под экран.
        if (zFit <= _zoom) z = _zoom;

        var center = new PointF(e.WorldRect.X + ww / 2f, e.WorldRect.Y + wh / 2f);
        StartFlight(z, center, IntPtr.Zero);
        KickAnimation();
        Invalidate();
    }

    private void RenderLoop()
    {
        double now = _clock.Elapsed.TotalSeconds;
        float dt = Math.Clamp((float)(now - _lastFrame), 0.001f, 0.05f);
        _lastFrame = now;
        _frameDt = dt;
        _tickCount++;

        bool animating = false;

        if (_flightActive)
        {
            float t = (float)((now - _flightStart) / _flightDur);
            float k = Ease.InOutCubic(t);
            float z = _fz0 * MathF.Pow(_fz1 / _fz0, k);        // масштаб меняется равномерно «по ощущению» (в логарифме)
            var c = new PointF(Ease.Lerp(_fc0.X, _fc1.X, k), Ease.Lerp(_fc0.Y, _fc1.Y, k));
            _zoom = _targetZoom = z;
            _pan = _targetPan = new PointF(ClientSize.Width / 2f - c.X * z, ClientSize.Height / 2f - c.Y * z);
            animating = true;
            if (t >= 1f) FinishFlight();
        }
        else
        {
            if (_drag != DragMode.Pan && _panVelocity != PointF.Empty)
            {
                _targetPan = new PointF(_targetPan.X + _panVelocity.X * dt, _targetPan.Y + _panVelocity.Y * dt);
                float decay = MathF.Exp(-6f * dt);
                _panVelocity = new PointF(_panVelocity.X * decay, _panVelocity.Y * decay);
                if (Math.Abs(_panVelocity.X) < 4 && Math.Abs(_panVelocity.Y) < 4) _panVelocity = PointF.Empty;
            }

            float k = 1f - MathF.Exp(-_settings.AnimationSpeed * 1.2f * dt);
            float dz = _targetZoom - _zoom, dx = _targetPan.X - _pan.X, dy = _targetPan.Y - _pan.Y;
            _zoom += dz * k;
            _pan = new PointF(_pan.X + dx * k, _pan.Y + dy * k);

            animating = Math.Abs(dz) > 0.0005f || Math.Abs(dx) > 0.2f || Math.Abs(dy) > 0.2f || _panVelocity != PointF.Empty;
            if (Math.Abs(dz) <= 0.0005f) _zoom = _targetZoom;
            if (Math.Abs(dx) <= 0.2f && Math.Abs(dy) <= 0.2f) _pan = _targetPan;
        }

        if (_fading)
        {
            _fade += dt / 0.35f;
            if (_fade >= 1f) { _fade = 1f; _fading = false; _wallpaperPrev?.Dispose(); _wallpaperPrev = null; }
            animating = true;
        }

        // DWM-превью обновляет ТОЛЬКО OnPaint (единственный писатель rcDestination, живая камера).
        // Здесь — лишь обновление кэша геометрии превью (для hit-testing/сохранений) и диагностика.
        // FlushNow/ApplyThumb из RenderLoop убраны: между Sync-вызовами они перетирали dest
        // кэшем WindowManager — два писателя в очереди давали дрожь и отставание превью.
        bool dragging = _drag is DragMode.Pan or DragMode.MoveWindow or DragMode.ResizeWindow;
        bool thumbAnimating = false;
        if (_wm != null)
        {
            _wm.UpdateThumbnails(_zoom, _pan, ClientSize, dragging);
            _wm.LogSyncDiagnostics();   // счётчики SyncThumbnailsToCamera и последний HRESULT (sampling)
            _wm.ReportTickRate(_tickCount);   // частота тиков анимации — сравнить с частотой колеса/WM_PAINT
        }

        // Очередь ввода разбирается ДО отрисовки: движение мыши применяется к панораме в этом же кадре.
        // Реентрантность запрещена: DoEvents диспетчеризует и отложенные BeginInvoke(RenderFrame),
        // а RenderFrame зовёт RenderLoop снова - без защиты получалась неограниченная рекурсия
        // (stack overflow 0xC00000FD через несколько секунд анимации).
        if (NativeMethods.HasPendingMessage() && !_inRenderLoop)
        {
            _inRenderLoop = true;
            try { System.Windows.Forms.Application.DoEvents(); }
            finally { _inRenderLoop = false; }
        }

        Invalidate();
        Update();

        if (animating || thumbAnimating || _anim.Busy || _drag != DragMode.None || _flightActive || _pendingOpen != IntPtr.Zero) return;
        _frameWanted.Reset();
    }

    // ═══════════════════════════════════════════════════════════
    //  Координаты
    // ═══════════════════════════════════════════════════════════

    private PointF ToWorld(Point p) => new((p.X - _pan.X) / _zoom, (p.Y - _pan.Y) / _zoom);
    private PointF ToWorld(PointF p) => new((p.X - _pan.X) / _zoom, (p.Y - _pan.Y) / _zoom);
    private RectangleF ToScreen(RectangleF w) => new(w.X * _zoom + _pan.X, w.Y * _zoom + _pan.Y, w.Width * _zoom, w.Height * _zoom);
    private RectangleF ViewWorld => new(-_pan.X / _zoom, -_pan.Y / _zoom, ClientSize.Width / _zoom, ClientSize.Height / _zoom);

    private static bool InGrip(RectangleF r, PointF w, float t)
        => w.X >= r.Right - t && w.X <= r.Right && w.Y >= r.Bottom - t && w.Y <= r.Bottom;

    private void ZoomToFit()
    {
        var b = ContentBounds();
        if (b.IsEmpty) { ResetView(); return; }
        float m = _settings.ZoomToFitMargin;
        float z = (float)Math.Min((ClientSize.Width - m * 2) / b.Width, (ClientSize.Height - m * 2) / b.Height);
        StartFlight(z, new PointF(b.X + b.Width / 2, b.Y + b.Height / 2), IntPtr.Zero);   // плавный «пролёт» вместо рывка
        ScheduleSave();
    }

    private void ResetView()
    {
        StartFlight(1f, new PointF(ClientSize.Width / 2f, ClientSize.Height / 2f), IntPtr.Zero);   // центр экрана при pan = 0
        ScheduleSave();
    }

    private RectangleF ContentBounds()
    {
        float l = float.MaxValue, t = float.MaxValue, r = float.MinValue, b = float.MinValue;
        bool any = false;
        void Add(RectangleF x) { any = true; l = Math.Min(l, x.Left); t = Math.Min(t, x.Top); r = Math.Max(r, x.Right); b = Math.Max(b, x.Bottom); }

        if (_wm != null) foreach (var e in _wm.GetEntries()) if (e.Shown) Add(e.WorldRect);
        foreach (var w in _settings.Widgets) Add(new RectangleF(w.X, w.Y, w.W, w.H));
        foreach (var z in _settings.Zones) Add(new RectangleF(z.X, z.Y, z.W, z.H));
        foreach (var f in _settings.DroppedFiles) Add(new RectangleF(f.X, f.Y, 64, 64));

        return any ? RectangleF.FromLTRB(l, t, r, b) : RectangleF.Empty;
    }

    // ═══════════════════════════════════════════════════════════
    //  Обои
    // ═══════════════════════════════════════════════════════════

    private async Task RebuildWallpaperAsync()
    {
        string folder = _settings.WallpaperFolder;
        int w = Math.Max(1, ClientSize.Width), h = Math.Max(1, ClientSize.Height);
        var mode = _settings.WallpaperMode;
        var bg = _settings.BgColor;
        int wanted = _wallpaperIndex;

        string sig = $"{w}x{h}|{folder}|{mode}|{wanted}|{_settings.BgColorArgb}";
        if (sig == _wallpaperSig) return;
        _wallpaperSig = sig;
        int job = Interlocked.Increment(ref _wallpaperJob);

        await _wallpaperGate.WaitAsync();
        try
        {
            // Пока ждали очередь, мог появиться более свежий запрос — устаревший не выполняем
            // (раньше медленная старая картинка могла прийти позже новой и перезаписать её).
            if (IsDisposed || job != Volatile.Read(ref _wallpaperJob)) return;

            var result = await Task.Run(() => BuildWallpaper(folder, wanted, w, h, mode, bg));   // и чтение папки, и декодирование — в фоне
            if (IsDisposed || !IsHandleCreated || job != Volatile.Read(ref _wallpaperJob)) { result.Bitmap?.Dispose(); return; }

            _wallpaperFiles = result.Files;
            _wallpaperIndex = result.Index;
            if (result.Bitmap == null && result.Files.Count > 0) _wallpaperSig = "";   // файл не прочитался — повторим при следующем запросе
            SetWallpaper(result.Bitmap);
        }
        catch (Exception ex) { Logger.Error("Wallpaper", ex); _wallpaperSig = ""; }
        finally { _wallpaperGate.Release(); }
    }

    private static bool IsImageFile(string f)
        => f.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase)
        || f.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase)
        || f.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
        || f.EndsWith(".bmp", StringComparison.OrdinalIgnoreCase);

    private static (List<string> Files, int Index, Bitmap? Bitmap) BuildWallpaper(
        string folder, int index, int w, int h, WallpaperMode mode, Color bg)
    {
        var files = new List<string>();
        try
        {
            if (!string.IsNullOrEmpty(folder) && Directory.Exists(folder))
                files = Directory.EnumerateFiles(folder).Where(IsImageFile)
                                 .OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
        }
        catch (Exception ex) { Logger.Error("Wallpaper.List", ex); }

        if (files.Count == 0) return (files, 0, null);
        index = Math.Clamp(index, 0, files.Count - 1);
        return (files, index, LoadWallpaper(files[index], w, h, mode, bg));
    }

    private void SetWallpaper(Bitmap? bmp)
    {
        _wallpaperPrev?.Dispose();
        _wallpaperPrev = _wallpaper;
        _wallpaper = bmp;
        _fade = 0f;
        _fading = _wallpaperPrev != null && bmp != null;
        if (!_fading) { _wallpaperPrev?.Dispose(); _wallpaperPrev = null; _fade = 1f; }
        KickAnimation();
        Invalidate();
    }

    private static Bitmap? LoadWallpaper(string path, int w, int h, WallpaperMode mode, Color bg)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            using var img = Image.FromStream(fs, false, false);
            var bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            using var g = Graphics.FromImage(bmp);
            g.Clear(bg);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            float iw = img.Width, ih = img.Height;
            if (iw <= 0 || ih <= 0) return bmp;

            switch (mode)
            {
                case WallpaperMode.Fill:
                { float s = Math.Max(w / iw, h / ih); g.DrawImage(img, (w - iw * s) / 2, (h - ih * s) / 2, iw * s, ih * s); break; }
                case WallpaperMode.Fit:
                { float s = Math.Min(w / iw, h / ih); g.DrawImage(img, (w - iw * s) / 2, (h - ih * s) / 2, iw * s, ih * s); break; }
                case WallpaperMode.Center: g.DrawImage(img, (w - iw) / 2, (h - ih) / 2, iw, ih); break;
                case WallpaperMode.Stretch: g.DrawImage(img, 0, 0, w, h); break;
                case WallpaperMode.Tile:
                    for (int y = 0; y < h; y += (int)ih)
                        for (int x = 0; x < w; x += (int)iw) g.DrawImage(img, x, y, iw, ih);
                    break;
            }
            return bmp;
        }
        catch (Exception ex) { Logger.Error("LoadWallpaper", ex); return null; }
    }

    private void NextWallpaper()
    {
        if (_wallpaperFiles.Count == 0) return;
        _wallpaperIndex = (_wallpaperIndex + 1) % _wallpaperFiles.Count;
        _wallpaperSig = "";
        _ = RebuildWallpaperAsync();
    }

    private void ApplySlideshowSettings()
    {
        _slideshowTimer.Stop();
        if (!_settings.SlideshowEnabled) return;
        _slideshowTimer.Interval = Math.Max(1, _settings.SlideshowIntervalSeconds) * 1000;
        _slideshowTimer.Start();
    }

    private void ApplyAutoSaveSettings()
    {
        _autoSaveTimer.Stop();
        if (!_settings.AutoSaveLayout) return;
        _autoSaveTimer.Interval = Math.Max(5, _settings.AutoSaveLayoutIntervalSeconds) * 1000;
        _autoSaveTimer.Start();
    }

    // ═══════════════════════════════════════════════════════════
    //  Полноэкранное приложение поверх холста
    // ═══════════════════════════════════════════════════════════

    private void CheckFullscreen()
    {
        if (_reallyExit || _inTray || _modalDepth > 0) return;
        IntPtr fg = NativeMethods.GetForegroundWindow();
        bool full = false;
        if (fg != IntPtr.Zero && fg != Handle && NativeMethods.IsWindowVisible(fg))
        {
            string cls = NativeMethods.GetClass(fg);
            bool shell = cls is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd";
            if (!shell && NativeMethods.GetWindowRect(fg, out var r))
            {
                var mon = Screen.FromHandle(Handle).Bounds;
                full = r.Left <= mon.Left && r.Top <= mon.Top && r.Right >= mon.Right && r.Bottom >= mon.Bottom;
            }
        }
        if (full && !_hiddenForFullscreen) { _hiddenForFullscreen = true; Visible = false; }
        else if (!full && _hiddenForFullscreen) { _hiddenForFullscreen = false; Visible = true; }
    }

    // ═══════════════════════════════════════════════════════════
    //  Хоткеи
    // ═══════════════════════════════════════════════════════════

    private void RegisterHotkeys()
    {
        if (!IsHandleCreated) return;
        uint mods = NativeMethods.MOD_NOREPEAT;
        var k = _settings.MinimizeKey;
        if ((k & Keys.Control) != 0) mods |= NativeMethods.MOD_CONTROL;
        if ((k & Keys.Shift) != 0) mods |= NativeMethods.MOD_SHIFT;
        if ((k & Keys.Alt) != 0) mods |= NativeMethods.MOD_ALT;
        if (!NativeMethods.RegisterHotKey(Handle, HotkeyId, mods, (uint)(k & Keys.KeyCode)))
            Logger.Log("RegisterHotKey не удалось (сочетание занято другим приложением?): " + k);

        if (!NativeMethods.RegisterHotKey(Handle, PaletteHotkeyId, NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT | NativeMethods.MOD_NOREPEAT, (uint)Keys.K))
            Logger.Log("RegisterHotKey Ctrl+Alt+K не удалось");
    }

    private void UnregisterHotkeys()
    {
        if (!IsHandleCreated) return;
        NativeMethods.UnregisterHotKey(Handle, HotkeyId);
        NativeMethods.UnregisterHotKey(Handle, PaletteHotkeyId);
    }

    /// Выводит холст на передний план (из трея или из-под открытого окна).
    private void BringCanvasForward()
    {
        if (_inTray || !Visible) ShowFromTray();
        FitToWorkArea();
        BringToFront();
        NativeMethods.SetForegroundWindow(Handle);
        Activate();
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == NativeMethods.WM_HOTKEY && m.WParam.ToInt32() == PaletteHotkeyId)
        {
            BeginInvoke(new Action(() => { BringCanvasForward(); ShowCommandPalette(); }));
            return;
        }
        if (m.Msg == NativeMethods.WM_HOTKEY && m.WParam.ToInt32() == HotkeyId)
        {
            IntPtr fg = NativeMethods.GetForegroundWindow();
            if (fg != IntPtr.Zero && fg != Handle) _wm?.MinimizeWindow(fg);
            return;
        }
        // Панель задач переместили или изменили (автоскрытие и т.п.) — подгоняем холст под рабочую область.
        if (m.Msg == 0x001A /* WM_SETTINGCHANGE */ && m.WParam.ToInt64() == 0x002F /* SPI_SETWORKAREA */)
            BeginInvoke(new Action(FitToWorkArea));
        base.WndProc(ref m);
    }

    private void OnDisplayChanged(object? sender, EventArgs e)
    {
        if (!IsDisposed && IsHandleCreated) BeginInvoke(new Action(FitToWorkArea));
    }

    /// Холст занимает рабочую область монитора — панель задач остаётся видимой и доступной.
    private void FitToWorkArea()
    {
        if (IsDisposed || _inTray) return;
        if (WindowState != FormWindowState.Normal) WindowState = FormWindowState.Normal;
        var wa = Screen.FromHandle(Handle).WorkingArea;
        if (Bounds != wa) Bounds = wa;
    }

    /// «Поверх всех окон»: включает/снимает TOPMOST у холста и, при желании, у открытых с него окон.
    /// Вызывается при старте и после закрытия Настроек.
    private void ApplyTopMost()
    {
        if (!IsHandleCreated || IsDisposed) return;
        try { TopMost = _settings.AlwaysOnTop; } catch { }
        _wm?.ApplyTopMostToOpened(_settings.OpenedWindowsOnTop);
        if (_settings.AlwaysOnTop) FitToWorkArea();
    }

    /// Темы сообщества: CSS-файл из %AppData%\EndlessDesktop\themes меняет цвета, радиусы и отступы.
    private void ApplyCssTheme()
    {
        CssTheme.WriteExampleIfMissing();
        var values = CssTheme.Load(_settings.CssThemeName);
        Sx.ApplyTheme(values);
        LogThemeDiagnostics(values);
        WatchCssTheme();
    }

    /// Ошибки и предупреждения темы пишутся в лог с позицией файл:строка:колонка.
    private static void LogThemeDiagnostics(CssTheme.Values values)
    {
        foreach (var d in values.Diagnostics)
            Logger.Log(d.ToString());
    }

    private Css.CssThemeWatcher? _themeWatcher;

    /// Маршалит действие в поток UI: watcher приходит с пула потоков.
    private void Ui(Action action)
    {
        if (IsDisposed || !IsHandleCreated) return;
        try
        {
            if (InvokeRequired) BeginInvoke(action);
            else action();
        }
        catch (Exception ex) { Logger.Error("Form1.Ui", ex); }
    }

    /// Live-reload: правка .css применяется без перезапуска (debounce внутри watcher'а).
    private void WatchCssTheme()
    {
        _themeWatcher ??= CreateThemeWatcher();
        _themeWatcher?.Watch(_settings.CssThemeName);
    }

    private Css.CssThemeWatcher CreateThemeWatcher()
    {
        var watcher = new Css.CssThemeWatcher();
        watcher.ThemeChanged += name => Ui(() =>
        {
            if (IsDisposed) return;
            // Перезагружаем именно выбранную тему; имя из события может быть "theme.json".
            var values = CssTheme.Load(_settings.CssThemeName);
            Sx.ApplyTheme(values);
            LogThemeDiagnostics(values);
            RebuildThemeResources();
            _wallpaperSig = "";
            _ = RebuildWallpaperAsync();
            KickAnimation();
            Invalidate();
        });
        watcher.WatcherError += ex => Logger.Error("CssThemeWatcher", ex);
        return watcher;
    }

    /// Единая точка показа диалогов: холст гарантированно виден, диалог по центру рабочей области, всегда поверх.
    /// Любое исключение при создании/показе записывается в лог и показывается сообщением — диалог не «пропадает молча».
    private DialogResult ShowModal(Form dialog)
    {
        _modalDepth++;
        try
        {
            if (_inTray || !Visible) ShowFromTray();
            _hiddenForFullscreen = false;

            var wa = Screen.FromHandle(Handle).WorkingArea;
            dialog.StartPosition = FormStartPosition.Manual;
            dialog.Location = new Point(wa.X + Math.Max(0, (wa.Width - dialog.Width) / 2),
                                        wa.Y + Math.Max(0, (wa.Height - dialog.Height) / 2));
            dialog.TopMost = true;
            dialog.ShowInTaskbar = false;

            return dialog.ShowDialog(this);
        }
        catch (Exception ex)
        {
            Logger.Error("ShowModal " + dialog.GetType().Name, ex);
            DialogService.Error(this, Lang.Get("Error"), ex.Message);
            return DialogResult.Cancel;
        }
        finally { _modalDepth--; }
    }

    // ═══════════════════════════════════════════════════════════
    //  Трей и сохранение
    // ═══════════════════════════════════════════════════════════

    private void BuildTray()
    {
        Icon icon;
        try { icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? SystemIcons.Application; }
        catch { icon = SystemIcons.Application; }

        var menu = new ModernContextMenuStrip();
        menu.Items.Add(MenuItem(Lang.Get("Open"), ShowFromTray));
        menu.Items.Add(MenuItem(Lang.Get("Marketplace"), () => ShowMarketplace(ClientCenter)));   // ShowMarketplace сам вернёт окно из трея
        menu.Items.Add(MenuItem(Lang.Get("Settings"), ShowSettings));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(MenuItem(Lang.Get("Exit"), () => { _reallyExit = true; Close(); }));

        _tray = new NotifyIcon { Icon = icon, Text = Lang.Get("AppName"), Visible = true, ContextMenuStrip = menu };
        _tray.DoubleClick += (s, e) => ShowFromTray();
    }

    private Point ClientCenter => new(ClientSize.Width / 2, ClientSize.Height / 2);

    private void ShowFromTray()
    {
        _inTray = false;
        Show();
        Visible = true;
        FitToWorkArea();
        Activate();
        _hiddenForFullscreen = false;
        _wm?.ShowAllWindows();
        KickAnimation();
        Invalidate();
    }

    private void SaveAll()
    {
        _settings.Zoom = _targetZoom;
        _settings.PanX = _targetPan.X;
        _settings.PanY = _targetPan.Y;
        _settings.Save();
        _wm?.SaveLayout();
    }

    private void ScheduleSave() { _saveDebounce.Stop(); _saveDebounce.Start(); }
}
