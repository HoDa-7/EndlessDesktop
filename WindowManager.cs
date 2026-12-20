using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows.Forms;

namespace EndlessDesktop;

/// Живые превью окон (DWM), их мировые координаты, синхронизация с реальными
/// окнами и «открытие» окна с холста в его собственном соотношении сторон.
public sealed class WindowManager : IDisposable
{
    // ══════════════════════════════════════════════════════════
    //  Модель
    // ══════════════════════════════════════════════════════════

    public sealed class Entry
    {
        public IntPtr Hwnd;
        public IntPtr ThumbId;
        public RectangleF WorldRect;
        public string Title = "";
        public string ClassName = "";

        /// Соотношение сторон реального окна (W/H). Превью всегда ему соответствует.
        public float AspectRatio = 16f / 9f;

        public bool IsForeground;
        public bool IsPinned;
        public int Opacity = 255;

        public Rectangle LastScreenRect;
        public bool LastVisible;
        public int LastOpacity = -1;
        public bool IsThumbnailBroken;
        public int BrokenRecoveryAttempts;
        public long NextRecoveryTick;
        public bool Dirty = true;

        public int RealW, RealH;
        public long LastSyncTick;

        /// Реальное окно свёрнуто: превью, тень и кнопки не рисуются, пока его не развернули.
        public bool IsMinimized;

        /// Превью сейчас реально показано (зарегистрировано в DWM и не скрыто).
        public bool ThumbVisible;

        /// Момент появления на холсте — для плавной анимации.
        public long BornTick = Environment.TickCount64;

        /// Невидимые рамки окна Windows (тень для изменения размера): слева/сверху/справа/снизу.
        public int InsetL, InsetT, InsetR, InsetB;
        public bool InsetsKnown;

        public string LayoutKey => ClassName + "|" + Title;

        /// Стабильный идентификатор окна для раскладки. HWND уникален в пределах сеанса,
        /// поэтому два проводника «Загрузки» больше не схлопываются в одну запись.
        public string LayoutId = "";

        /// Дополнительный стабильный ключ: переживает пересоздание HWND (после перезапуска приложения).
        public string Uuid = "";

        /// Порядковый номер окна среди окон с тем же классом и заголовком (0 — первое).
        /// Нужен, чтобы два проводника «Загрузки» не занимали ОДНО И ТО ЖЕ место на холсте
        /// (раньше второе окно полностью перекрывало первое, и казалось, что «показан только один»).
        public int DuplicateIndex;

        public string LayoutKeyWithIndex => LayoutKey + "#" + DuplicateIndex;

        /// Окно показано на холсте: не свёрнуто и не открыто «по-настоящему» поверх холста.
        public bool Shown => !IsForeground && !IsMinimized;
    }

    /// Запись раскладки. Публичная, чтобы SelfTest проверял слияние на реальном типе.
    public sealed class SavedWindow
    {
        /// Стабильный ключ записи. Для живого окна это HWND (уникален в сеансе),
        /// поэтому несколько проводников с одинаковым заголовком сохраняются отдельно.
        public string Id { get; set; } = "";
        public string Title { get; set; } = "";
        public string ClassName { get; set; } = "";
        public float X { get; set; }
        public float Y { get; set; }
        public float W { get; set; }
        public float H { get; set; }
        public float Aspect { get; set; }
        public bool IsPinned { get; set; }
        public int Opacity { get; set; } = 255;
        public int Index { get; set; }
        /// Пользовательское имя окна, если задано (переживает смену HWND при перезапуске).
        public string Uuid { get; set; } = "";
    }

    // ══════════════════════════════════════════════════════════
    //  Поля
    // ══════════════════════════════════════════════════════════

    private const int SyncThrottleMs = 150;
    private const int SpawnDebounceMs = 500;
    private const int IdleFramesToSleep = 10;

    private readonly IntPtr _canvasHwnd;
    private readonly CanvasSettings _settings;
    private readonly uint _myPid;
    private readonly string _layoutPath;

    private readonly List<Entry> _entries = new();
    private readonly HashSet<IntPtr> _hwndSet = new();
    private readonly List<IntPtr> _hooks = new();
    private readonly Dictionary<IntPtr, long> _spawnDebounce = new();
    private readonly Dictionary<uint, (long Tick, string? Name)> _procCache = new();

    /// Записи раскладки, уже занятые окнами в этом сеансе: две записи с одинаковым Id
    /// не должны достаться двум окнам (иначе окна вставали друг на друга).
    private readonly HashSet<string> _claimedLayoutIds = new();

    private static string IdOf(SavedWindow? w, string fallback = "")
        => w is null ? fallback : (w.Id.Length > 0 ? w.Id : w.Uuid);

    private Control _control = null!;
    private NativeMethods.WinEventDelegate? _hookProc;
    private HashSet<string> _blacklist;
    private List<SavedWindow>? _layoutCache;

    private System.Windows.Forms.Timer? _thumbTimer;
    private float _zoom = 1f;
    private PointF _pan;
    private Size _screen;
    private bool _dragging, _wasDragging, _viewDirty = true;
    private int _frame, _idleFrames;

    /// Пока Form1 сама обновляет превью в каждом кадре (FlushNow), отдельный таймер не нужен:
    /// два независимых цикла давали расхождение «холст уже уехал — окна ещё нет».
    private bool _drivenByCanvas;

    public int Count => _entries.Count;
    public bool HasPendingChanges { get; set; }
    public IReadOnlyList<Entry> GetEntries() => _entries;
    public event Action<IntPtr>? WindowBroughtToForeground;
    public event Action? EntriesChanged;

    /// Окно активировали снаружи (панель задач, Alt+Tab, клик по окну) — камера должна подлететь к нему.
    public event Action<IntPtr>? ExternalActivation;

    /// Пока Form1 сама открывает окно с холста, событие фокуса не считается «внешним».
    private IntPtr _selfActivating;

    public WindowManager(IntPtr canvasHwnd, CanvasSettings settings)
    {
        AppPaths.Init();
        _canvasHwnd = canvasHwnd;
        _settings = settings;
        _myPid = (uint)Environment.ProcessId;
        _layoutPath = AppPaths.Layout;
        _blacklist = settings.BlacklistedProcesses.Select(p => p.ToLowerInvariant()).ToHashSet();
    }

    // ══════════════════════════════════════════════════════════
    //  Хуки и таймер
    // ══════════════════════════════════════════════════════════

    public void StartHooks(Control control)
    {
        _control = control;
        _drivenByCanvas = true;
        _hookProc = OnWinEvent;

        Hook(NativeMethods.EVENT_SYSTEM_FOREGROUND, NativeMethods.EVENT_SYSTEM_FOREGROUND);
        Hook(NativeMethods.EVENT_SYSTEM_MINIMIZESTART, NativeMethods.EVENT_SYSTEM_MINIMIZEEND);
        Hook(NativeMethods.EVENT_OBJECT_CREATE, NativeMethods.EVENT_OBJECT_CREATE);
        Hook(NativeMethods.EVENT_OBJECT_SHOW, NativeMethods.EVENT_OBJECT_SHOW);
        Hook(NativeMethods.EVENT_OBJECT_HIDE, NativeMethods.EVENT_OBJECT_HIDE);
        Hook(NativeMethods.EVENT_OBJECT_DESTROY, NativeMethods.EVENT_OBJECT_DESTROY);
        Hook(NativeMethods.EVENT_OBJECT_NAMECHANGE, NativeMethods.EVENT_OBJECT_NAMECHANGE);
        Hook(NativeMethods.EVENT_OBJECT_LOCATIONCHANGE, NativeMethods.EVENT_OBJECT_LOCATIONCHANGE);

        Refresh();
        Wake();
    }

    private void Hook(uint min, uint max)
    {
        var h = NativeMethods.SetWinEventHook(min, max, IntPtr.Zero, _hookProc!, 0, 0,
            NativeMethods.WINEVENT_OUTOFCONTEXT | NativeMethods.WINEVENT_SKIPOWNPROCESS);
        if (h != IntPtr.Zero) _hooks.Add(h);
    }

    public void StopHooks()
    {
        foreach (var h in _hooks) try { NativeMethods.UnhookWinEvent(h); } catch { }
        _hooks.Clear();
        _thumbTimer?.Stop();
        _thumbTimer?.Dispose();
        _thumbTimer = null;
        UnregisterAll();
    }

    public void Dispose() => StopHooks();

    private void Ui(Action a)
    {
        try
        {
            if (_control is not { IsHandleCreated: true } || _control.IsDisposed) return;
            if (_control.InvokeRequired) _control.BeginInvoke(a); else a();
        }
        catch { }
    }

    private void Wake()
    {
        _idleFrames = 0;
        if (_drivenByCanvas) return;
        if (_thumbTimer != null && !_thumbTimer.Enabled) _thumbTimer.Start();
    }

    private void MarkAllDirty()
    {
        foreach (var e in _entries) e.Dirty = true;
        Wake();
    }

    // ══════════════════════════════════════════════════════════
    //  События системы
    // ══════════════════════════════════════════════════════════

    private void OnWinEvent(IntPtr hook, uint evt, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
    {
        if (idObject != 0 || idChild != 0 || hwnd == IntPtr.Zero || hwnd == _canvasHwnd) return;

        switch (evt)
        {
            case NativeMethods.EVENT_SYSTEM_FOREGROUND:
                Ui(() =>
                {
                    foreach (var e in _entries) e.IsForeground = e.Hwnd == hwnd;

                    // Пользователь включил окно не с холста (панель задач, Alt+Tab): просим камеру подлететь.
                    if (hwnd != _canvasHwnd && hwnd != _selfActivating)
                    {
                        _selfActivating = IntPtr.Zero;
                        var target = Find(hwnd);
                        if (target != null) ExternalActivation?.Invoke(hwnd);
                    }

                    MarkAllDirty();
                    if (_hwndSet.Contains(hwnd)) WindowBroughtToForeground?.Invoke(hwnd);
                    EntriesChanged?.Invoke();
                    _control?.Invalidate();
                });
                break;

            case NativeMethods.EVENT_OBJECT_CREATE:
            case NativeMethods.EVENT_OBJECT_SHOW:
                Ui(() =>
                {
                    if (!_hwndSet.Contains(hwnd)) { TryAdd(hwnd); return; }
                    var e = Find(hwnd);
                    if (e == null) return;
                    e.IsForeground = false;
                    e.IsThumbnailBroken = false;
                    e.BrokenRecoveryAttempts = 0;
                    e.NextRecoveryTick = 0;
                    EnsureThumb(e);
                    MarkAllDirty();
                    _control?.Invalidate();
                });
                break;

            case NativeMethods.EVENT_OBJECT_HIDE:
                Ui(() =>
                {
                    var e = Find(hwnd);
                    if (e == null) return;
                    e.IsForeground = true;
                    e.Dirty = true;
                    Wake();
                    _control?.Invalidate();
                });
                break;

            case NativeMethods.EVENT_OBJECT_DESTROY:
                Ui(() => Remove(hwnd));
                break;

            case NativeMethods.EVENT_OBJECT_NAMECHANGE:
                Ui(() =>
                {
                    var e = Find(hwnd);
                    if (e == null) return;
                    string t = NativeMethods.GetTitle(hwnd);
                    if (t.Length == 0 || t == e.Title) return;
                    e.Title = t;
                    HasPendingChanges = true;
                    EntriesChanged?.Invoke();
                    _control?.Invalidate();
                });
                break;

            case NativeMethods.EVENT_SYSTEM_MINIMIZESTART:
            case NativeMethods.EVENT_SYSTEM_MINIMIZEEND:
                bool minimizing = evt == NativeMethods.EVENT_SYSTEM_MINIMIZESTART;
                Ui(() =>
                {
                    var e = Find(hwnd);
                    if (e == null) return;
                    e.IsMinimized = minimizing;
                    if (!minimizing) e.BornTick = Environment.TickCount64;   // плавное появление после разворачивания
                    e.IsForeground = false;
                    e.LastVisible = !minimizing;
                    e.Dirty = true;
                    Wake();
                    _control?.Invalidate();
                });
                break;

            case NativeMethods.EVENT_OBJECT_LOCATIONCHANGE:
                if (_hwndSet.Contains(hwnd)) { Ui(() => SyncRealSize(hwnd)); return; }
                long now = Environment.TickCount64;
                if (_spawnDebounce.TryGetValue(hwnd, out var last) && now - last < SpawnDebounceMs) return;
                if (_spawnDebounce.Count > 512) _spawnDebounce.Clear();
                _spawnDebounce[hwnd] = now;
                Ui(() => TryAdd(hwnd));
                break;
        }
    }

    private Entry? Find(IntPtr h) => _entries.FirstOrDefault(e => e.Hwnd == h);

    // ══════════════════════════════════════════════════════════
    //  Валидация и добавление
    // ══════════════════════════════════════════════════════════

    private string? ProcessName(uint pid)
    {
        long now = Environment.TickCount64;
        if (_procCache.TryGetValue(pid, out var c) && now - c.Tick < 30_000) return c.Name;
        string? name = null;
        try { using var p = Process.GetProcessById((int)pid); name = p.ProcessName.ToLowerInvariant(); } catch { }
        if (_procCache.Count > 2048) _procCache.Clear();
        _procCache[pid] = (now, name);
        return name;
    }

    private bool IsValidWindow(IntPtr h)
    {
        try
        {
            if (!NativeMethods.IsWindow(h) || !NativeMethods.IsWindowVisible(h)) return false;
            if (h == NativeMethods.GetShellWindow() || h == NativeMethods.GetDesktopWindow()) return false;

            // Свёрнутые окна РАНЬШЕ отсеивались полностью — из-за этого «несколько проводников,
            // а виден только один»: свёрнутые исчезали с холста навсегда. Теперь окно остаётся
            // в списке (превью не рисуется, пока оно свёрнуто) и возвращается при разворачивании.
            if (NativeMethods.IsIconic(h) && !HasAppWindowStyle(h)) return false;

            NativeMethods.GetWindowThreadProcessId(h, out uint pid);
            if (pid == _myPid) return false;

            long style = NativeMethods.GetWindowLongPtrSafe(h, NativeMethods.GWL_STYLE).ToInt64();
            long ex = NativeMethods.GetWindowLongPtrSafe(h, NativeMethods.GWL_EXSTYLE).ToInt64();
            if ((style & NativeMethods.WS_CHILD) != 0) return false;
            bool app = (ex & NativeMethods.WS_EX_APPWINDOW) != 0;
            if ((ex & NativeMethods.WS_EX_TOOLWINDOW) != 0 && !app) return false;
            if ((ex & NativeMethods.WS_EX_NOACTIVATE) != 0 && !app) return false;

            if (NativeMethods.GetClass(h) is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd"
                or "MultitaskingViewFrame" or "ForegroundStaging" or "TaskListThumbnailWnd"
                or "TaskSwitcher" or "NotifyIconOverflowWindow") return false;

            if (NativeMethods.DwmGetWindowAttribute(h, NativeMethods.DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0) return false;

            var proc = ProcessName(pid);
            if (proc == null || _blacklist.Contains(proc)) return false;

            // У свёрнутого окна рамка может быть «свёрнутой» — размер проверяем только для видимых.
            if (!NativeMethods.TryGetFrameRect(h, out var r)) return false;
            if (!NativeMethods.IsIconic(h) && (r.Width < 50 || r.Height < 50)) return false;
            return true;
        }
        catch { return false; }
    }

    /// Окно приложения верхнего уровня (есть в панели задач) — такие полезно держать на холсте
    /// даже свёрнутыми, чтобы они не пропадали из виду.
    private static bool HasAppWindowStyle(IntPtr h)
    {
        long ex = NativeMethods.GetWindowLongPtrSafe(h, NativeMethods.GWL_EXSTYLE).ToInt64();
        return (ex & NativeMethods.WS_EX_APPWINDOW) != 0;
    }

    private void TryAdd(IntPtr h)
    {
        try
        {
            if (_hwndSet.Contains(h) || !IsValidWindow(h)) return;
            if (!NativeMethods.TryGetFrameRect(h, out var r)) return;
            // У свёрнутого окна настоящий размер ещё неизвестен — берём запомненный или разумный по умолчанию,
            // иначе превью нулевого размера «схлопывалось».
            if (r.Width < 50 || r.Height < 50)
            {
                if (!NativeMethods.GetWindowRect(h, out r) || r.Width < 50 || r.Height < 50)
                    r = new NativeMethods.RECT(0, 0, 800, 600);
            }
            if (NativeMethods.DwmRegisterThumbnail(_canvasHwnd, h, out var thumb) != 0) return;

            string title = NativeMethods.GetTitle(h);
            if (title.Length == 0) title = "—";
            string cls = NativeMethods.GetClass(h);
            float aspect = r.Height > 0 ? (float)r.Width / r.Height : 16f / 9f;

            // Окна с одинаковыми классом и заголовком (два проводника «Загрузки», два документа)
            // получают РАЗНЫЕ места: раньше оба читали одну запись раскладки и ложились друг на друга.
            int dup = _entries.Count(e => e.ClassName == cls && e.Title == title);
            string layoutId = "hwnd:" + h.ToString("X");
            // Uuid переживает перезапуск: HWND меняется, а класс/заголовок/номер дубликата — нет.
            string uuid = cls + "|" + title + "#" + dup;

            _layoutCache ??= LoadLayout();
            // Сначала точное совпадение по HWND (в пределах сеанса), затем — по стабильному Uuid.
            var saved = _layoutCache.Find(w => w.Id == layoutId && !_claimedLayoutIds.Contains(w.Id))
                        ?? _layoutCache.Find(w => w.Id.Length == 0 && w.Uuid.Length > 0
                                                   && w.Uuid == uuid && !_claimedLayoutIds.Contains(IdOf(w)));

            RectangleF world;
            bool pinned = false;
            int opacity = 255;

            if (saved != null && saved.W > 50 && saved.H > 50)
            {
                // Сохраняем ОБА размера: раньше высота пересчитывалась из ширины, и окно «прыгало»
                // при любой смене пропорций (свёрнутое окно отдавало другую рамку).
                float sw = saved.W > 1f ? saved.W : 1f;
                float sh = saved.H > 1f ? saved.H : sw / aspect;
                world = new RectangleF(saved.X, saved.Y, sw, sh);
                pinned = saved.IsPinned;
                if (saved.Opacity is >= 0 and <= 255) opacity = saved.Opacity;
            }
            else
            {
                world = FindFreeSpot(r.Width, r.Height);
                // Свободное место не должно совпасть с уже стоящим окном того же заголовка.
                while (_entries.Any(e => e.WorldRect.IntersectsWith(RectangleF.Inflate(world, 8f, 8f))))
                    world = new RectangleF(world.X + world.Width + 40f, world.Y, world.Width, world.Height);
            }
            _claimedLayoutIds.Add(IdOf(saved, layoutId));

            var entry = new Entry
            {
                Hwnd = h, ThumbId = thumb, WorldRect = world, Title = title, ClassName = cls,
                AspectRatio = aspect, IsPinned = pinned, Opacity = opacity,
                RealW = r.Width, RealH = r.Height,
                DuplicateIndex = dup,
                LayoutId = layoutId,
                Uuid = uuid,
                IsMinimized = NativeMethods.IsIconic(h),
                BornTick = Environment.TickCount64
            };

            _entries.Add(entry);
            _hwndSet.Add(h);
            Reorder();
            HasPendingChanges = true;
            EntriesChanged?.Invoke();
            MarkAllDirty();
            _control?.Invalidate();
        }
        catch (Exception ex) { Logger.Error("WindowManager.TryAdd", ex); }
    }

    /// Ищет свободное место на холсте для нового окна (раньше новые окна ложились стопкой друг на друга).
    private RectangleF FindFreeSpot(float w, float h)
    {
        const float step = 60f, gap = 24f;
        for (float y = 50; y < 6000; y += step)
            for (float x = 50; x < 8000; x += step)
            {
                var cand = new RectangleF(x, y, w, h);
                var inflated = RectangleF.Inflate(cand, gap, gap);
                bool free = true;
                foreach (var o in _entries)
                    if (o.Shown && o.WorldRect.IntersectsWith(inflated)) { free = false; break; }
                if (free) return cand;
            }
        return new RectangleF(50, 50, w, h);
    }

    private void Remove(IntPtr h)
    {
        var e = Find(h);
        if (e == null) return;
        SafeUnregister(e);
        _entries.Remove(e);
        _hwndSet.Remove(h);
        _spawnDebounce.Remove(h);
        HasPendingChanges = true;
        EntriesChanged?.Invoke();
        Wake();
        _control?.Invalidate();
    }

    private static void SafeUnregister(Entry e)
    {
        try { if (e.ThumbId != IntPtr.Zero) NativeMethods.DwmUnregisterThumbnail(e.ThumbId); } catch { }
        e.ThumbId = IntPtr.Zero;
    }

    private void EnsureThumb(Entry e)
    {
        if (e.ThumbId != IntPtr.Zero || !NativeMethods.IsWindow(e.Hwnd)) return;
        if (NativeMethods.DwmRegisterThumbnail(_canvasHwnd, e.Hwnd, out var t) == 0)
        { e.ThumbId = t; e.Dirty = true; e.IsThumbnailBroken = false; }
    }

    // ══════════════════════════════════════════════════════════
    //  Реальное окно → холст
    // ══════════════════════════════════════════════════════════

    private void SyncRealSize(IntPtr h)
    {
        var e = Find(h);
        if (e == null) return;

        long now = Environment.TickCount64;
        if (now - e.LastSyncTick < SyncThrottleMs) return;
        e.LastSyncTick = now;

        if (NativeMethods.IsIconic(h) || NativeMethods.IsZoomed(h)) return;
        if (!NativeMethods.TryGetFrameRect(h, out var r) || r.Width < 50 || r.Height < 50) return;
        if (Math.Abs(r.Width - e.RealW) < 2 && Math.Abs(r.Height - e.RealH) < 2) return;

        // Масштаб превью, который выбрал пользователь, сохраняется: раньше при любом изменении размера
        // реального окна превью «прыгало» обратно к масштабу 1:1.
        float scale = e.RealW > 0 ? e.WorldRect.Width / e.RealW : 1f;
        if (scale < 0.02f || scale > 20f) scale = 1f;

        e.RealW = r.Width;
        e.RealH = r.Height;
        e.AspectRatio = (float)r.Width / r.Height;

        float cx = e.WorldRect.X + e.WorldRect.Width / 2f;
        float cy = e.WorldRect.Y + e.WorldRect.Height / 2f;
        float nw = r.Width * scale, nh = r.Height * scale;
        e.WorldRect = new RectangleF(cx - nw / 2f, cy - nh / 2f, nw, nh);
        e.InsetsKnown = false;   // пересчитать невидимые границы при следующем применении

        e.Dirty = true;
        HasPendingChanges = true;
        EntriesChanged?.Invoke();
        Wake();
        _control?.Invalidate();
    }

    // ══════════════════════════════════════════════════════════
    //  Превью: собственный таймер, не зависит от RenderLoop формы
    // ══════════════════════════════════════════════════════════

    public void UpdateThumbnails(float zoom, PointF pan, Size screenSize, bool isDragging)
    {
        if (Math.Abs(zoom - _zoom) > 0.0001f || Math.Abs(pan.X - _pan.X) > 0.05f
            || Math.Abs(pan.Y - _pan.Y) > 0.05f || screenSize != _screen)
        {
            _zoom = zoom; _pan = pan; _screen = screenSize;
            _viewDirty = true;
            MarkAllDirty();
        }
        _dragging = isDragging;
        Wake();
    }

    /// Применяет все накопленные изменения превью СРАЗУ, в том же кадре, что и отрисовка холста.
    /// Раньше превью обновлялись отдельным таймером и отставали от холста — окна «оставались на месте».
    /// Возвращает true, если какая-то анимация появления ещё идёт (нужен следующий кадр).
    public bool FlushNow()
    {
        if (_viewDirty) { foreach (var e in _entries) e.Dirty = true; _viewDirty = false; }

        // Свёрнутые окна перестали быть «видимыми» — сбрасываем DWM-превью один раз,
        // иначе их последняя картинка могла остаться на холсте.
        bool animating = false;
        long now = Environment.TickCount64;
        for (int i = _entries.Count - 1; i >= 0; i--)
        {
            var e = _entries[i];
            if (!NativeMethods.IsWindow(e.Hwnd)) { Remove(e.Hwnd); continue; }
            if (e.IsMinimized && e.ThumbVisible) { e.Dirty = true; }
            if (e.ThumbId == IntPtr.Zero)
            {
                if (e.BrokenRecoveryAttempts >= 8 || now < e.NextRecoveryTick) continue;
                e.BrokenRecoveryAttempts++;
                e.NextRecoveryTick = now + Math.Min(8000, 400 * e.BrokenRecoveryAttempts);
                EnsureThumb(e);
                continue;
            }
            if (e.Dirty) ApplyThumb(e);
            if (now - e.BornTick < AppearMs) animating = true;
        }
        return animating;
    }

    private void PumpThumbnails()
    {
        if (_drivenByCanvas) return;   // кадр холста уже всё обновил
        _frame++;
        // Троттлинг отключён намеренно: пропуск каждого второго кадра — ровно то «отставание окон»,
        // на которое жаловались. Современные машины спокойно обновляют 10–20 превью за кадр.
        bool throttle = false;
        bool skip = throttle && (_frame & 1) != 0 && _wasDragging;
        _wasDragging = _dragging;
        if (skip) return;

        bool animating = FlushNow();
        if (animating || _dragging) _idleFrames = 0;
        else if (++_idleFrames >= IdleFramesToSleep) _thumbTimer?.Stop();
    }

    /// float → int без переполнения: при огромных координатах (окно «улетело» далеко за холст)
    /// приведение (int) давало мусор, и превью показывалось в случайных местах.
    private static int ToPx(float v) => (int)Math.Clamp(v, -100_000f, 100_000f);

    private const int AppearMs = 280;

    /// Единственное место, где считается экранный прямоугольник превью.
    /// Ширина берётся из мирового прямоугольника, а высота — строго из пропорций реального окна,
    /// поэтому содержимое окна не сжимается ни при каком масштабе, а тень/рамка/плашка совпадают с превью до пикселя.
    public static Rectangle ScreenRect(Entry e, float zoom, PointF pan)
    {
        float aspect = e.RealW > 0 && e.RealH > 0 ? (float)e.RealW / e.RealH : (e.AspectRatio > 0.05f ? e.AspectRatio : 16f / 9f);
        int w = Math.Max(1, ToPx(MathF.Round(e.WorldRect.Width * zoom)));
        int h = Math.Max(1, ToPx(MathF.Round(w / aspect)));
        int x = ToPx(MathF.Round(e.WorldRect.X * zoom + pan.X));
        int y = ToPx(MathF.Round(e.WorldRect.Y * zoom + pan.Y));
        return new Rectangle(x, y, w, h);
    }

    private void UpdateInsets(Entry e)
    {
        e.InsetL = e.InsetT = e.InsetR = e.InsetB = 0;
        e.InsetsKnown = true;
        if (NativeMethods.GetWindowRect(e.Hwnd, out var wr) && NativeMethods.TryGetFrameRect(e.Hwnd, out var fr))
        {
            e.InsetL = Math.Clamp(fr.Left - wr.Left, 0, 64);
            e.InsetT = Math.Clamp(fr.Top - wr.Top, 0, 64);
            e.InsetR = Math.Clamp(wr.Right - fr.Right, 0, 64);
            e.InsetB = Math.Clamp(wr.Bottom - fr.Bottom, 0, 64);
        }
    }

    /// Плавная синхронизация всех превью с камерой. Вызывается СИНХРОННО из UI-потока прямо
    /// из OnMouseMove (Pan) и OnPaint — то есть в том же сообщении, которое сдвинуло камеру,
    /// а не из хвоста очереди кадрового цикла. ВАЖНО: принимает ЖИВУЮ камеру формы (zoom, pan),
    /// а не кэш WindowManager: кэш обновляет только RenderLoop, который под потоком WM_MOUSEMOVE
    /// встаёт в очередь хвостом и отстаёт на кадры — из-за этого dest не менялся, ApplyThumb
    /// всегда уходил в ранний выход, applied=0, и превью «прыгали» только после остановки мыши.
    /// camera=«live» обновляет и кэш, чтобы RenderLoop/FlushNow не переписали результат старой камерой.
    /// Возвращает число фактически применённых обновлений.
    public int SyncThumbnailsToCamera(string origin, float zoom, PointF pan, string camera = "cache")
    {
        if (_entries.Count == 0) return 0;
        if (camera == "live") { _zoom = zoom; _pan = pan; }
        _syncCalls++;
        _syncOriginCalls.TryGetValue(origin, out long c);
        _syncOriginCalls[origin] = c + 1;
        long now = Environment.TickCount64;
        int applied = 0;
        for (int i = _entries.Count - 1; i >= 0; i--)
        {
            var e = _entries[i];
            if (!NativeMethods.IsWindow(e.Hwnd)) { Remove(e.Hwnd); continue; }
            if (e.ThumbId == IntPtr.Zero)
            {
                if (e.BrokenRecoveryAttempts >= 8 || now < e.NextRecoveryTick) continue;
                e.BrokenRecoveryAttempts++;
                e.NextRecoveryTick = now + Math.Min(8000, 400 * e.BrokenRecoveryAttempts);
                EnsureThumb(e);
                continue;
            }
            e.Dirty = true;   // каждый вызов обязан пересчитать rcDestination из текущей камеры
            var moved = ApplyThumb(e, origin);
            if (moved.HasValue) { applied++; if (moved.Value.Left + moved.Value.Right + moved.Value.Top + moved.Value.Bottom > 0) _anyDestMoved = Rectangle.Union(_anyDestMoved, moved.Value); }
            // Появление (прозрачность) — тоже движение rcDestination по кадрам; здесь не обрабатываем.
        }
        _syncApplied += applied;
        // ШАГ 1 диагностики: DwmFlush полностью отключён (живая камера уже починена — настоящая
        // причина «прыжков» устранена без принудительного flush). Блок ниже оставлен закомментированным,
        // чтобы вернуть его на шагах 2–4, если без flush станет хуже.
        // if ((origin == "pan" || origin == "paint") && applied > 0)
        // {
        //     long ft = Environment.TickCount64;
        //     bool movedEnough = _flushCount == 0 ||
        //         (Math.Abs(_lastDwmFlushApplied.X - _anyDestMoved.X) >= 1 &&
        //          Math.Abs(_lastDwmFlushApplied.Y - _anyDestMoved.Y) >= 1);
        //     if (ft - _lastDwmFlushTick >= 8 && movedEnough)
        //     {
        //         NativeMethods.DwmFlush();
        //         _lastDwmFlushTick = ft;
        //         _lastDwmFlushApplied = _anyDestMoved;
        //         _flushCount++;
        //     }
        //     _anyDestMoved = Rectangle.Empty;
        // }
        _anyDestMoved = Rectangle.Empty;
        return applied;
    }

    private bool ApplyThumb(Entry e) => ApplyThumb(e, "loop").HasValue;

    /// Возвращает Some(dest), если DwmUpdateThumbnailProperties реально вызван (и dest изменился),
    /// None — если сработал ранний выход («ничего не изменилось») или превью отсутствует.
    private Rectangle? ApplyThumb(Entry e, string origin)
    {
        bool minimized = NativeMethods.IsIconic(e.Hwnd);
        e.IsMinimized = minimized;
        if (!minimized && !e.InsetsKnown) UpdateInsets(e);

        var dest = ScreenRect(e, _zoom, _pan);
        bool offscreen = dest.Left > _screen.Width + 500 || dest.Top > _screen.Height + 500
                      || dest.Right < -500 || dest.Bottom < -500;
        bool visible = !e.IsForeground && !offscreen && !minimized;
        e.ThumbVisible = visible;

        // Плавное появление (прозрачность растёт от 0 до заданной).
        long age = Environment.TickCount64 - e.BornTick;
        float appear = age >= AppearMs ? 1f : Ease.OutCubic(age / (float)AppearMs);
        int opacity = (int)Math.Clamp(e.Opacity * appear, 0, 255);

        if (dest == e.LastScreenRect && visible == e.LastVisible && opacity == e.LastOpacity)
        { e.Dirty = appear < 1f; return null; }

        var props = new NativeMethods.DWM_THUMBNAIL_PROPERTIES
        {
            dwFlags = NativeMethods.DWM_TNP_RECTDESTINATION | NativeMethods.DWM_TNP_VISIBLE | NativeMethods.DWM_TNP_OPACITY,
            rcDestination = new NativeMethods.RECT(dest.Left, dest.Top, dest.Right, dest.Bottom),
            opacity = (byte)opacity,
            fVisible = visible,
            fSourceClientAreaOnly = false
        };

        // Берём только видимую рамку окна — без невидимых границ изменения размера.
        // Без этого исходник (рамка + невидимые поля) растягивался под пропорции видимой рамки.
        if (!minimized && (e.InsetL | e.InsetT | e.InsetR | e.InsetB) > 0
            && NativeMethods.GetWindowRect(e.Hwnd, out var wr))
        {
            int sw = wr.Width - e.InsetL - e.InsetR, sh = wr.Height - e.InsetT - e.InsetB;
            if (sw > 8 && sh > 8)
            {
                props.dwFlags |= NativeMethods.DWM_TNP_RECTSOURCE;
                props.rcSource = new NativeMethods.RECT(e.InsetL, e.InsetT, e.InsetL + sw, e.InsetT + sh);
            }
        }

        int hr = NativeMethods.DwmUpdateThumbnailProperties(e.ThumbId, ref props);
        if (hr == 0)
        {
            e.LastScreenRect = dest; e.LastVisible = visible; e.LastOpacity = opacity;
            e.IsThumbnailBroken = false; e.BrokenRecoveryAttempts = 0; e.NextRecoveryTick = 0;
            e.Dirty = appear < 1f;
            return dest;
        }

        // HRESULT не глотаем: DWM отказывает (RDP, выключена композиция, невалидный ThumbId) —
        // это ровно тот случай, который надо увидеть в логе, а не считать «цикл голодает».
        LogThumbHr(hr, origin, dest);
        e.IsThumbnailBroken = true;
        e.BrokenRecoveryAttempts++;
        e.NextRecoveryTick = Environment.TickCount64 + Math.Min(8000, 400 * e.BrokenRecoveryAttempts);
        SafeUnregister(e);
        return dest;
    }

    // — Диагностика: счётчики вызовов SyncThumbnailsToCamera и HRESULT DwmUpdateThumbnailProperties.
    private long _syncCalls, _syncApplied, _syncLastLogTick;
    private long _lastDwmFlushTick;
    private Rectangle _lastDwmFlushApplied;
    private Rectangle _anyDestMoved;
    private int _flushCount;
    private readonly Dictionary<string, long> _syncOriginCalls = new();
    private long _hrLastLogTick;
    private int _hrLastValue;

    private static string HName(int hr) => hr switch
    {
        unchecked((int)0x80070057) => "E_INVALIDARG",
        unchecked((int)0x80070006) => "E_HANDLE",
        unchecked((int)0x80263001) => "DWM_E_COMPOSITIONDISABLED",
        unchecked((int)0x80263002) => "DWM_E_NO_REDIRECTION_AVAILABLE",
        _ => "0x" + ((uint)hr).ToString("X8")
    };

    /// Печатает HRESULT каждого вызова DwmUpdateThumbnailProperties с sampling'ом:
    /// при повторяющихся ошибках — раз в секунду, чтобы не забить лог под непрерывный drag.
    private void LogThumbHr(int hr, string origin, Rectangle dest)
    {
        long now = Environment.TickCount64;
        bool changed = hr != _hrLastValue;
        if (!changed && now - _hrLastLogTick < 1000) return;
        _hrLastValue = hr; _hrLastLogTick = now;
        Logger.Log($"[DWM] DwmUpdateThumbnailProperties hr={HName(hr)} (0x{(uint)hr:X8}) src={origin} dest=({dest.Left},{dest.Top},{dest.Width}x{dest.Height}) calls={_syncCalls} applied={_syncApplied}");
    }

    /// Счётчики: вызовы SyncThumbnailsToCamera по источникам, успехи ApplyThumb.
    /// Пишется раз в 2 секунды, только если с прошлого лога что-то происходило.
    public void LogSyncDiagnostics()
    {
        long now = Environment.TickCount64;
        if (now - _syncLastLogTick < 2000 || _syncCalls == 0) return;
        _syncLastLogTick = now;
        _syncOriginCalls.TryGetValue("pan", out long pan);
        _syncOriginCalls.TryGetValue("paint", out long paint);
        _syncOriginCalls.TryGetValue("zoom", out long zoom);
        _syncOriginCalls.TryGetValue("wheel", out long wheel);
        Logger.Log($"[DWM] Sync calls={_syncCalls} (pan={pan}, paint={paint}, zoom={zoom}, wheel={wheel}) applied={_syncApplied} hrLast={HName(_hrLastValue)} (0x{(uint)_hrLastValue:X8})");
    }

    // — Частота тиков RenderLoop (камера/анимация): пишется раз в 2 секунды вместе с Sync-диагностикой.
    private long _tickRateLastTick;
    private long _tickRateLastCount;

    /// Считает тики RenderLoop за 2 секунды и печатает частоту (тиков/сек) для сравнения
    /// с частотой колеса (~10–20 событий/с) и WM_PAINT. Вызывается из RenderLoop.
    public void ReportTickRate(long tickCount)
    {
        long now = Environment.TickCount64;
if (_tickRateLastTick == 0) { _tickRateLastTick = now; _tickRateLastCount = tickCount; return; } // первый вызов: интервал от запуска неинформативен
if (now - _tickRateLastTick < 2000) return;
long delta = tickCount - _tickRateLastCount;
        double secs = (now - _tickRateLastTick) / 1000.0;
        _tickRateLastTick = now;
        _tickRateLastCount = tickCount;
        if (delta == 0) return;
        Logger.Log($"[DWM] Anim ticks={delta} in {secs:0.0}s ({delta / secs:0.0} Hz)");
    }

    // ══════════════════════════════════════════════════════════
    //  Геометрия и порядок
    // ══════════════════════════════════════════════════════════

    private void Reorder()
    {
        var ordered = _entries.Where(e => !e.IsPinned).Concat(_entries.Where(e => e.IsPinned)).ToList();
        _entries.Clear();
        _entries.AddRange(ordered);
    }

    public void BringToFront(IntPtr hwnd)
    {
        var e = Find(hwnd);
        if (e == null || e.IsPinned || _entries.Count == 0 || _entries[^1] == e) return;
        _entries.Remove(e);
        _entries.Add(e);
        Reorder();
        EntriesChanged?.Invoke();
        MarkAllDirty();
        _control?.Invalidate();
    }

    public RectangleF GetWindowWorldRect(IntPtr hwnd) => Find(hwnd)?.WorldRect ?? RectangleF.Empty;

    /// Открытые «по-настоящему» (IsForeground) окна поднимаются поверх остальных окон системы.
    /// Снятие флага возвращает обычный порядок.
    public void ApplyTopMostToOpened(bool onTop)
    {
        foreach (var e in _entries)
        {
            if (!e.IsForeground || !NativeMethods.IsWindow(e.Hwnd)) continue;
            NativeMethods.SetWindowPos(e.Hwnd, onTop ? NativeMethods.HWND_TOPMOST : NativeMethods.HWND_NOTOPMOST,
                0, 0, 0, 0, NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
        }
    }

    public IntPtr GetWindowAt(Point worldPoint, float zoom, PointF pan, int titleBarHeight)
    {
        float titleWorld = titleBarHeight > 0 ? titleBarHeight / UiConstants.ZoomDivisor(zoom) : 0f;
        for (int pass = 0; pass < 2; pass++)
        {
            bool pinned = pass == 0;
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                var e = _entries[i];
                if (!e.Shown || e.IsPinned != pinned) continue;
                var r = new RectangleF(e.WorldRect.X, e.WorldRect.Y - titleWorld, e.WorldRect.Width, e.WorldRect.Height + titleWorld);
                if (r.Contains(worldPoint)) return e.Hwnd;
            }
        }
        return IntPtr.Zero;
    }

    public void MoveWindow(IntPtr hwnd, float x, float y)
    {
        var e = Find(hwnd);
        if (e == null) return;
        e.WorldRect = new RectangleF(x, y, e.WorldRect.Width, e.WorldRect.Height);
        e.Dirty = true;
        HasPendingChanges = true;
        Wake();
    }

    /// Размер превью меняется строго в соотношении реального окна.
    public void ResizeWindow(IntPtr hwnd, float w, float h)
    {
        var e = Find(hwnd);
        if (e == null) return;
        float aspect = e.AspectRatio > 0.05f ? e.AspectRatio : 16f / 9f;
        // Искусственного минимума нет: держим только инвариант «> 0» и пропорции реального окна.
        float nw = w > 1f ? w : 1f;
        float nh = nw / aspect;
        if (!(nh > 1f)) { nh = 1f; nw = nh * aspect; }
        e.WorldRect = new RectangleF(e.WorldRect.X, e.WorldRect.Y, nw, nh);
        e.Dirty = true;
        HasPendingChanges = true;
        Wake();
    }

    // ══════════════════════════════════════════════════════════
    //  Действия над окнами
    // ══════════════════════════════════════════════════════════

    public void CloseWindow(IntPtr hwnd)
    {
        if (NativeMethods.IsWindow(hwnd)) NativeMethods.PostMessage(hwnd, NativeMethods.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
    }

    public void MinimizeWindow(IntPtr hwnd)
    {
        if (!NativeMethods.IsWindow(hwnd)) return;
        NativeMethods.PostMessage(hwnd, NativeMethods.WM_SYSCOMMAND, (IntPtr)NativeMethods.SC_MINIMIZE, IntPtr.Zero);
        var e = Find(hwnd);
        if (e == null) return;
        e.IsForeground = false;
        e.Dirty = true;
        Wake();
        _control?.Invalidate();
    }

    public void TogglePin(IntPtr hwnd)
    {
        var e = Find(hwnd);
        if (e == null) return;
        e.IsPinned = !e.IsPinned;
        NativeMethods.SetWindowPos(hwnd, e.IsPinned ? NativeMethods.HWND_TOPMOST : NativeMethods.HWND_NOTOPMOST,
            0, 0, 0, 0, NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
        Reorder();
        HasPendingChanges = true;
        MarkAllDirty();
        EntriesChanged?.Invoke();
        _control?.Invalidate();
    }

    private static bool ForceForeground(IntPtr hwnd)
    {
        if (NativeMethods.GetForegroundWindow() == hwnd) return true;
        uint fgThread = NativeMethods.GetWindowThreadProcessId(NativeMethods.GetForegroundWindow(), out _);
        uint target = NativeMethods.GetWindowThreadProcessId(hwnd, out _);
        uint cur = NativeMethods.GetCurrentThreadId();
        bool a1 = false, a2 = false;
        try
        {
            if (fgThread != 0 && fgThread != cur) a1 = NativeMethods.AttachThreadInput(cur, fgThread, true);
            if (target != 0 && target != cur) a2 = NativeMethods.AttachThreadInput(cur, target, true);
            NativeMethods.BringWindowToTop(hwnd);
            return NativeMethods.SetForegroundWindow(hwnd);
        }
        finally
        {
            if (a1) NativeMethods.AttachThreadInput(cur, fgThread, false);
            if (a2) NativeMethods.AttachThreadInput(cur, target, false);
        }
    }

    /// Открывает реальное окно ровно там, где сейчас его превью (размер и положение совпадают).
    public bool ActivateWindow(IntPtr hwnd, float zoom, PointF pan, Size screenSize)
    {
        var e = Find(hwnd);
        if (e == null) return false;
        Point origin = _control is { IsHandleCreated: true } ? _control.PointToScreen(Point.Empty) : Point.Empty;
        var r = ScreenRect(e, zoom, pan);
        return ActivateWindowAt(hwnd, new Rectangle(r.X + origin.X, r.Y + origin.Y, r.Width, r.Height));
    }

    /// frame — желаемая ВИДИМАЯ рамка окна в экранных координатах. Если она больше рабочей области,
    /// окно уменьшается с сохранением пропорций. Невидимые границы Windows учитываются.
    public bool ActivateWindowAt(IntPtr hwnd, Rectangle frame)
    {
        var e = Find(hwnd);
        if (e == null || !NativeMethods.IsWindow(hwnd)) return false;

        _selfActivating = hwnd;   // фокус от нас: камеру двигать не нужно
        BringToFront(hwnd);

        var work = NativeMethods.WorkAreaOf(frame);
        int w = Math.Max(1, frame.Width), h = Math.Max(1, frame.Height);
        if (w > work.Width || h > work.Height)
        {
            float k = Math.Min(work.Width / (float)w, work.Height / (float)h);
            w = Math.Max(1, (int)(w * k));
            h = Math.Max(1, (int)(h * k));
        }
        int x = Math.Clamp(frame.X + (frame.Width - w) / 2, work.Left, Math.Max(work.Left, work.Right - w));
        int y = Math.Clamp(frame.Y + (frame.Height - h) / 2, work.Top, Math.Max(work.Top, work.Bottom - h));

        SafeUnregister(e);
        e.IsForeground = true;
        e.LastVisible = false;
        e.LastOpacity = -1;

        // Развёрнутое/свёрнутое окно сначала восстанавливаем, иначе SetWindowPos игнорируется
        // (окно остаётся maximized, а превью и «настоящее» окно расходятся).
        if (NativeMethods.IsIconic(hwnd) || NativeMethods.IsZoomed(hwnd))
        {
            NativeMethods.ShowWindow(hwnd, NativeMethods.SW_RESTORE);
            // Даём системе применить восстановление: иначе границы ниже читаются ещё «развёрнутыми»,
            // и невидимые поля окна считаются по maximized-рамке — окно при открытии «раздувалось».
            NativeMethods.GetWindowRect(hwnd, out _);
        }
        e.IsMinimized = false;

        UpdateInsets(e);   // после восстановления границы окна уже корректны

        // Окно становится обычным: снимаем maximized-состояние, чтобы кадр не «подпрыгнул».
        if (NativeMethods.IsZoomed(hwnd)) NativeMethods.ShowWindow(hwnd, NativeMethods.SW_RESTORE);

        // Кнопки «не увеличиваться»: открываем окно ровно того размера, который просили.
        // Раньше SW_RESTORE на развёрнутом окне возвращало его к «нормальному» размеру,
        // из-за чего казалось, что окно само увеличилось.
        IntPtr insertAfter = _settings.OpenedWindowsOnTop ? NativeMethods.HWND_TOPMOST : NativeMethods.HWND_TOP;
        NativeMethods.SetWindowPos(hwnd, insertAfter,
            x - e.InsetL, y - e.InsetT, w + e.InsetL + e.InsetR, h + e.InsetT + e.InsetB,
            NativeMethods.SWP_SHOWWINDOW | NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_ASYNCWINDOWPOS);

        bool ok = ForceForeground(hwnd);

        if (NativeMethods.TryGetFrameRect(hwnd, out var nr) && nr.Height > 0)
        {
            e.RealW = nr.Width; e.RealH = nr.Height;
            e.AspectRatio = (float)nr.Width / nr.Height;
        }

        if (!ok)
        {
            e.IsForeground = false;
            EnsureThumb(e);
            MarkAllDirty();
            _control?.Invalidate();
        }
        else Wake();

        return ok;
    }

    /// Какого размера будет окно на экране, если открыть его «как есть» (1:1) в рабочей области.
    public Size RealSizeOf(IntPtr hwnd)
    {
        var e = Find(hwnd);
        return e == null ? Size.Empty : new Size(Math.Max(1, e.RealW), Math.Max(1, e.RealH));
    }

    public void ShowAllWindows()
    {
        IntPtr fg = NativeMethods.GetForegroundWindow();
        foreach (var e in _entries)
        {
            e.IsForeground = e.Hwnd == fg;
            if (!e.IsForeground) EnsureThumb(e);
            e.LastScreenRect = Rectangle.Empty;
            e.LastVisible = false;
            e.LastOpacity = -1;
            e.Dirty = true;
        }
        Reorder();
        Wake();
        _control?.Invalidate();
    }

    // ══════════════════════════════════════════════════════════
    //  Обновление списка и layout (%AppData%)
    // ══════════════════════════════════════════════════════════

    public void SaveLayoutBeforeRefresh() => SaveLayout(true);

    public void Refresh()
    {
        try
        {
            SaveLayout(true);
            _blacklist = _settings.BlacklistedProcesses.Select(p => p.ToLowerInvariant()).ToHashSet();
            foreach (var e in _entries) SafeUnregister(e);
            _entries.Clear();
            _hwndSet.Clear();
            _spawnDebounce.Clear();
            _layoutCache = null;
            _claimedLayoutIds.Clear();

            NativeMethods.EnumWindows((h, _) => { TryAdd(h); return true; }, IntPtr.Zero);
            EntriesChanged?.Invoke();
            MarkAllDirty();
            _control?.Invalidate();
        }
        catch (Exception ex) { Logger.Error("WindowManager.Refresh", ex); }
    }

    public void UnregisterAll()
    {
        foreach (var e in _entries) SafeUnregister(e);
        _entries.Clear();
        _hwndSet.Clear();
        _spawnDebounce.Clear();
        _procCache.Clear();
        _layoutCache = null;
        _claimedLayoutIds.Clear();
    }

    public void SaveLayout(bool force = false)
    {
        if (_entries.Count == 0) return;   // не затираем запомненные позиции, когда окон нет
        if (!force && !HasPendingChanges) return;   // параметр force раньше ничего не делал: файл переписывался каждые 0,6 с
        try
        {
            var live = _entries.Select(e => new SavedWindow
            {
                Id = e.LayoutId, Uuid = e.Uuid,
                Title = e.Title, ClassName = e.ClassName,
                X = e.WorldRect.X, Y = e.WorldRect.Y, W = e.WorldRect.Width, H = e.WorldRect.Height,
                Aspect = e.AspectRatio, IsPinned = e.IsPinned, Opacity = e.Opacity, Index = e.DuplicateIndex
            }).ToList();

            _layoutCache ??= LoadLayout();
            var list = MergeLayout(live, _layoutCache);

            if (File.Exists(_layoutPath)) File.Copy(_layoutPath, AppPaths.LayoutBak, overwrite: true);
            string tmp = _layoutPath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(list, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(tmp, _layoutPath, overwrite: true);

            _layoutCache = list;
            HasPendingChanges = false;
        }
        catch (Exception ex) { Logger.Error("WindowManager.SaveLayout", ex); }
    }

    /// Сливает живые записи раскладки с историей закрытых окон.
    /// Ключ — HWND/UUID (не ClassName|Title), поэтому несколько проводников с одинаковым
    /// заголовком сохраняются отдельно. Число записей не ограничивается.
    public static List<SavedWindow> MergeLayout(List<SavedWindow> live, List<SavedWindow> history)
    {
        var list = new List<SavedWindow>(live);
        var seen = new HashSet<string>(live.Select(KeyOf));
        foreach (var old in history)
        {
            string key = KeyOf(old);
            if (key.Length == 0) continue;   // запись без идентификатора бесполезна
            if (seen.Add(key)) list.Add(old);
        }
        return list;
    }

    private static string KeyOf(SavedWindow w) => w.Id.Length > 0 ? w.Id : w.Uuid;

    private List<SavedWindow> LoadLayout()
    {
        try
        {
            if (File.Exists(_layoutPath))
                return JsonSerializer.Deserialize<List<SavedWindow>>(File.ReadAllText(_layoutPath)) ?? new();
            if (File.Exists(AppPaths.LayoutBak))
                return JsonSerializer.Deserialize<List<SavedWindow>>(File.ReadAllText(AppPaths.LayoutBak)) ?? new();
        }
        catch (Exception ex) { Logger.Error("WindowManager.LoadLayout", ex); }
        return new();
    }
}
