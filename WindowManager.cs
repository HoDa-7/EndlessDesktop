using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Windows.Forms;

namespace EndlessDesktop;

internal sealed class WindowManager
{
    public sealed class Entry
    {
        public IntPtr Hwnd; public IntPtr ThumbId; public RectangleF WorldRect; public string Title = ""; public string ClassName = "";
        public bool IsForeground = false; public Rectangle LastScreenRect; public bool LastVisible; public bool IsThumbnailBroken = false;
        public int BrokenRecoveryAttempts = 0; public bool IsPinned = false; public int Opacity = 255; public int LastOpacity = 255;
    }
    private class SavedWindow { public string Title { get; set; } = ""; public string ClassName { get; set; } = ""; public float X { get; set; } public float Y { get; set; } public float W { get; set; } public float H { get; set; } public bool IsPinned { get; set; } public int Opacity { get; set; } = 255; }

    private readonly IntPtr _canvasHwnd; private readonly List<Entry> _entries = new(); private readonly HashSet<IntPtr> _hwndSet = new();
    private IntPtr _winEventHookObj, _winEventHookSys; private Control _control = null!;
    private readonly string _layoutPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "layout.json");
    private readonly uint _myPid; private readonly CanvasSettings _settings; private HashSet<string> _blacklist;
    private NativeMethods.WinEventDelegate _winEventDelegate = null!;
    private readonly Dictionary<IntPtr, DateTime> _locationDebounce = new(); private const int LocationDebounceMs = 500;
    private List<SavedWindow>? _savedLayoutCache;
    private readonly Dictionary<(uint Pid, long StartTime), string?> _processNameByPid = new();

    public int Count => _entries.Count; public List<Entry> GetEntries() => _entries; public bool HasPendingChanges { get; set; } = false;
    public event Action<IntPtr>? WindowBroughtToForeground;
    public event Action? EntriesChanged;

    private string? GetProcessNameCached(uint pid)
    {
        long startTime;
        string? name;
        try
        {
            using var process = Process.GetProcessById((int)pid);
            startTime = process.StartTime.ToFileTime();
            name = process.ProcessName.ToLowerInvariant();
        }
        catch { return null; }

        var key = (pid, startTime);
        if (_processNameByPid.TryGetValue(key, out var cached)) return cached;
        if (_processNameByPid.Count > 2048) _processNameByPid.Clear();

        _processNameByPid[key] = name;
        return name;
    }

    public WindowManager(IntPtr canvasHwnd, CanvasSettings settings)
    {
        _canvasHwnd = canvasHwnd; _settings = settings; _myPid = (uint)Process.GetCurrentProcess().Id;
        _blacklist = new HashSet<string>(settings.BlacklistedProcesses.Select(p => p.ToLowerInvariant()));
    }

    public void StartHooks(Control control)
    {
        _control = control; _winEventDelegate = new NativeMethods.WinEventDelegate(WinEventProc);
        _winEventHookSys = NativeMethods.SetWinEventHook(NativeMethods.EVENT_SYSTEM_FOREGROUND, NativeMethods.EVENT_SYSTEM_MINIMIZEEND, IntPtr.Zero, _winEventDelegate, 0, 0, NativeMethods.WINEVENT_OUTOFCONTEXT);
        _winEventHookObj = NativeMethods.SetWinEventHook(NativeMethods.EVENT_OBJECT_CREATE, NativeMethods.EVENT_OBJECT_NAMECHANGE, IntPtr.Zero, _winEventDelegate, 0, 0, NativeMethods.WINEVENT_OUTOFCONTEXT);
        Refresh();
    }

    public void StopHooks()
    {
        if (_winEventHookSys != IntPtr.Zero) { NativeMethods.UnhookWinEvent(_winEventHookSys); _winEventHookSys = IntPtr.Zero; }
        if (_winEventHookObj != IntPtr.Zero) { NativeMethods.UnhookWinEvent(_winEventHookObj); _winEventHookObj = IntPtr.Zero; }
        UnregisterAll();
    }

    private void SafeInvoke(Action action)
    {
        try { if (_control == null || _control.IsDisposed || _control.Disposing || !_control.IsHandleCreated) return; if (_control.InvokeRequired) _control.BeginInvoke(action); else action(); } catch { }
    }

    private void WinEventProc(IntPtr hWinEventHook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime)
    {
        if (idObject != 0 || idChild != 0 || hwnd == _canvasHwnd) return;
        switch (eventType)
        {
            case NativeMethods.EVENT_SYSTEM_FOREGROUND: if (_hwndSet.Contains(hwnd)) SafeInvoke(() => WindowBroughtToForeground?.Invoke(hwnd)); break;
            case NativeMethods.EVENT_OBJECT_CREATE: if (!_hwndSet.Contains(hwnd) && IsValidWindow(hwnd)) SafeInvoke(() => AddWindow(hwnd)); break;
            case NativeMethods.EVENT_OBJECT_SHOW:
                if (!_hwndSet.Contains(hwnd))
                {
                    if (IsValidWindow(hwnd)) SafeInvoke(() => AddWindow(hwnd));
                }
                else SafeInvoke(() =>
                {
                    var entry = _entries.FirstOrDefault(e => e.Hwnd == hwnd);
                    if (entry != null && entry.IsForeground)
                    {
                        entry.IsForeground = false; entry.LastScreenRect = Rectangle.Empty; entry.LastVisible = false; entry.LastOpacity = -1;
                        if (entry.ThumbId == IntPtr.Zero && NativeMethods.IsWindow(hwnd)
                            && NativeMethods.DwmRegisterThumbnail(_canvasHwnd, hwnd, out var thumb) == 0)
                            entry.ThumbId = thumb;
                        _control.Invalidate();
                    }
                });
                break;
            case NativeMethods.EVENT_OBJECT_LOCATIONCHANGE:
                if (!_hwndSet.Contains(hwnd))
                {
                    var nowUtc = DateTime.UtcNow;
                    if (_locationDebounce.Count > 512) { var stale = new List<IntPtr>(); foreach (var kv in _locationDebounce) if ((nowUtc - kv.Value).TotalMilliseconds > LocationDebounceMs * 4) stale.Add(kv.Key); foreach (var k in stale) _locationDebounce.Remove(k); if (_locationDebounce.Count > 512) _locationDebounce.Clear(); }
                    if (_locationDebounce.TryGetValue(hwnd, out var last) && (nowUtc - last).TotalMilliseconds < LocationDebounceMs) return;
                    _locationDebounce[hwnd] = nowUtc; if (IsValidWindow(hwnd)) SafeInvoke(() => AddWindow(hwnd));
                } break;
            case NativeMethods.EVENT_OBJECT_HIDE: SafeInvoke(() => { var entry = _entries.FirstOrDefault(e => e.Hwnd == hwnd); if (entry != null) { entry.IsForeground = true; entry.LastVisible = false; _control.Invalidate(); } }); break;
            case NativeMethods.EVENT_OBJECT_DESTROY: SafeInvoke(() => RemoveWindow(hwnd)); break;
            case NativeMethods.EVENT_OBJECT_NAMECHANGE: SafeInvoke(() => { var entry = _entries.FirstOrDefault(e => e.Hwnd == hwnd); if (entry != null) { var sb = new StringBuilder(256); NativeMethods.GetWindowText(hwnd, sb, 256); string newTitle = sb.ToString(); if (entry.Title != newTitle && !string.IsNullOrEmpty(newTitle)) { entry.Title = newTitle; HasPendingChanges = true; EntriesChanged?.Invoke(); _control.Invalidate(); } } }); break;
            case NativeMethods.EVENT_SYSTEM_MINIMIZESTART: case NativeMethods.EVENT_SYSTEM_MINIMIZEEND: SafeInvoke(() => { var entry = _entries.FirstOrDefault(e => e.Hwnd == hwnd); if (entry != null) { entry.IsForeground = false; _control.Invalidate(); } }); break;
        }
    }

    private bool IsValidWindow(IntPtr hwnd)
    {
        try
        {
            if (!NativeMethods.IsWindow(hwnd) || !NativeMethods.IsWindowVisible(hwnd)) return false;
            NativeMethods.GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == _myPid) return false;
            if (hwnd == NativeMethods.GetShellWindow() || hwnd == NativeMethods.GetDesktopWindow()) return false;
            if (NativeMethods.IsIconic(hwnd)) return false;
            long style = NativeMethods.GetWindowLongPtrSafe(hwnd, NativeMethods.GWL_STYLE).ToInt64();
            long exStyle = NativeMethods.GetWindowLongPtrSafe(hwnd, NativeMethods.GWL_EXSTYLE).ToInt64();
            if ((style & NativeMethods.WS_CHILD) != 0) return false;
            bool isToolWindow = (exStyle & NativeMethods.WS_EX_TOOLWINDOW) != 0;
            bool isAppWindow = (exStyle & NativeMethods.WS_EX_APPWINDOW) != 0;
            if (isToolWindow && !isAppWindow) return false;
            if ((exStyle & NativeMethods.WS_EX_NOACTIVATE) != 0 && !isAppWindow) return false;

            var sbClass = new StringBuilder(256); NativeMethods.GetClassName(hwnd, sbClass, 256);
            string className = sbClass.ToString();
            switch (className)
            {
                case "Progman": case "WorkerW": case "Shell_TrayWnd": case "Shell_SecondaryTrayWnd":
                case "MultitaskingViewFrame": case "ForegroundStaging": case "TaskListThumbnailWnd":
                case "TaskSwitcher": case "NotifyIconOverflowWindow": return false;
            }

            if (NativeMethods.DwmGetWindowAttribute(hwnd, NativeMethods.DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0) return false;
            var processName = GetProcessNameCached(pid);
            if (processName == null || _blacklist.Contains(processName)) return false;
            if (!TryGetRealWindowRect(hwnd, out var r)) return false;
            if (r.Width < 50 || r.Height < 50) return false;
            return true;
        }
        catch { return false; }
    }

    private static bool TryGetRealWindowRect(IntPtr hwnd, out NativeMethods.RECT rect)
    {
        if (NativeMethods.DwmGetWindowAttribute(hwnd, NativeMethods.DWMWA_EXTENDED_FRAME_BOUNDS, out rect, System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.RECT>()) == 0 && rect.Width > 0 && rect.Height > 0) return true;
        return NativeMethods.GetWindowRect(hwnd, out rect) && rect.Width > 0 && rect.Height > 0;
    }

    private void AddWindow(IntPtr hwnd)
    {
        try
        {
            if (_hwndSet.Contains(hwnd) || !IsValidWindow(hwnd) || !TryGetRealWindowRect(hwnd, out var r) || r.Width < 50 || r.Height < 50) return;
            if (NativeMethods.DwmRegisterThumbnail(_canvasHwnd, hwnd, out var thumbId) != 0) return;
            var sb = new StringBuilder(256); NativeMethods.GetWindowText(hwnd, sb, 256); string title = sb.ToString(); if (string.IsNullOrEmpty(title)) title = "Без имени";
            var sbCls = new StringBuilder(256); NativeMethods.GetClassName(hwnd, sbCls, 256); string className = sbCls.ToString();
            var savedList = _savedLayoutCache ??= LoadLayoutFromFile();
            var saved = savedList.Find(w => w.Title == title && w.ClassName == className);
            RectangleF rect;
            bool pinned = false; int opacity = 255;
            if (saved != null && saved.W > 50 && saved.H > 50)
            {
                rect = new RectangleF(saved.X, saved.Y, saved.W, saved.H);
                pinned = saved.IsPinned;
                if (saved.Opacity >= 50 && saved.Opacity <= 255) opacity = saved.Opacity;
            }
            else rect = new RectangleF(50 + (_entries.Count % 3) * 400, 50 + (_entries.Count / 3) * 350, r.Width > 0 ? r.Width : _settings.DefaultWindowWidth, r.Height > 0 ? r.Height : _settings.DefaultWindowHeight);
            _entries.Add(new Entry { Hwnd = hwnd, ThumbId = thumbId, WorldRect = rect, Title = title, ClassName = className, IsPinned = pinned, Opacity = opacity });
            _hwndSet.Add(hwnd);
            HasPendingChanges = true;
            EntriesChanged?.Invoke();
            _control.Invalidate();
        }
        catch { }
    }

    private void RemoveWindow(IntPtr hwnd)
    {
        try
        {
            var entry = _entries.FirstOrDefault(e => e.Hwnd == hwnd);
            if (entry != null)
            {
                try { if (entry.ThumbId != IntPtr.Zero) NativeMethods.DwmUnregisterThumbnail(entry.ThumbId); } catch { }
                _entries.Remove(entry); _hwndSet.Remove(hwnd);
                HasPendingChanges = true;
                EntriesChanged?.Invoke();
                _control.Invalidate();
            }
            _locationDebounce.Remove(hwnd);
        }
        catch { }
    }

    public void SaveLayoutBeforeRefresh() { SaveLayout(force: true); }

    public void Refresh()
    {
        try
        {
            SaveLayout(force: true);

            _blacklist = new HashSet<string>(_settings.BlacklistedProcesses.Select(p => p.ToLowerInvariant()));
            foreach (var e in _entries) try { if (e.ThumbId != IntPtr.Zero) NativeMethods.DwmUnregisterThumbnail(e.ThumbId); } catch { }
            _entries.Clear(); _hwndSet.Clear(); _locationDebounce.Clear();
            _savedLayoutCache = null;

            NativeMethods.EnumWindows((hwnd, _) => { if (IsValidWindow(hwnd)) AddWindow(hwnd); return true; }, IntPtr.Zero);
            EntriesChanged?.Invoke();
            _control?.Invalidate();
        }
        catch { }
    }

    public void BringToFront(IntPtr hwnd)
    {
        var entry = _entries.FirstOrDefault(e => e.Hwnd == hwnd);
        if (entry != null && !entry.IsPinned && _entries[_entries.Count - 1] != entry)
        {
            _entries.Remove(entry);
            _entries.Add(entry);
            ReorderThumbnails();
            EntriesChanged?.Invoke();
            _control.Invalidate();
        }
    }

    private void ReorderThumbnails()
    {
        var snapshot = _entries.ToList();
        foreach (var e in snapshot) { try { if (e.ThumbId != IntPtr.Zero) { NativeMethods.DwmUnregisterThumbnail(e.ThumbId); e.ThumbId = IntPtr.Zero; e.LastScreenRect = Rectangle.Empty; e.LastVisible = false; e.LastOpacity = -1; } } catch { } }
        var ordered = new List<Entry>(snapshot.Count);
        foreach (var e in snapshot) if (!e.IsPinned) ordered.Add(e);
        foreach (var e in snapshot) if (e.IsPinned) ordered.Add(e);
        foreach (var e in ordered)
        {
            if (e.IsForeground || e.IsThumbnailBroken) continue;
            if (NativeMethods.IsWindow(e.Hwnd) && NativeMethods.DwmRegisterThumbnail(_canvasHwnd, e.Hwnd, out var thumbId) == 0)
                e.ThumbId = thumbId;
        }
    }

    public void UpdateThumbnails(float zoom, PointF pan, Size screenSize, bool isDragging)
    {
        _thumbnailFrame++;
        bool throttle = isDragging && _settings.ThrottleThumbnailsWhilePanning && _entries.Count > 8;
        bool skipThisFrame = throttle && (_thumbnailFrame & 1) != 0 && _wasDragging;
        _wasDragging = isDragging; if (skipThisFrame) return;

        for (int i = _entries.Count - 1; i >= 0; i--)
        {
            var e = _entries[i]; if (e.ThumbId == IntPtr.Zero) continue;
            try
            {
                if (!NativeMethods.IsWindow(e.Hwnd)) { e.IsThumbnailBroken = true; continue; }
                if (e.IsThumbnailBroken && e.BrokenRecoveryAttempts < 5)
                {
                    e.BrokenRecoveryAttempts++;
                    try { NativeMethods.DwmUnregisterThumbnail(e.ThumbId); } catch { }
                    e.ThumbId = IntPtr.Zero;
                    if (NativeMethods.DwmRegisterThumbnail(_canvasHwnd, e.Hwnd, out var newThumb) == 0)
                    {
                        e.ThumbId = newThumb;
                        e.IsThumbnailBroken = false;
                        e.BrokenRecoveryAttempts = 0;
                    }
                    continue;
                }
                if (e.IsThumbnailBroken && e.BrokenRecoveryAttempts >= 5)
                {
                    try { if (e.ThumbId != IntPtr.Zero) NativeMethods.DwmUnregisterThumbnail(e.ThumbId); } catch { }
                    _entries.RemoveAt(i); _hwndSet.Remove(e.Hwnd); _locationDebounce.Remove(e.Hwnd);
                    HasPendingChanges = true;
                    EntriesChanged?.Invoke();
                    continue;
                }
                int destL = (int)(e.WorldRect.Left * zoom + pan.X), destT = (int)(e.WorldRect.Top * zoom + pan.Y);
                int destW = Math.Max(1, (int)(e.WorldRect.Width * zoom)), destH = Math.Max(1, (int)(e.WorldRect.Height * zoom));
                bool isOffScreen = destL > screenSize.Width + 500 || destT > screenSize.Height + 500 || (destL + destW) < -500 || (destT + destH) < -500;
                bool shouldBeVisible = !e.IsForeground && !isOffScreen;
                var newRect = new Rectangle(destL, destT, destW, destH);
                
                // ОПТИМИЗАЦИЯ: Пропускаем вызовы WinAPI если ничего не поменялось
                if (e.LastScreenRect == newRect && e.LastVisible == shouldBeVisible && e.LastOpacity == e.Opacity) continue;
                
                var props = new NativeMethods.DWM_THUMBNAIL_PROPERTIES
                {
                    dwFlags = NativeMethods.DWM_TNP_RECTDESTINATION | NativeMethods.DWM_TNP_VISIBLE | NativeMethods.DWM_TNP_OPACITY,
                    rcDestination = new NativeMethods.RECT(destL, destT, destL + destW, destT + destH),
                    opacity = (byte)e.Opacity, fVisible = shouldBeVisible, fSourceClientAreaOnly = false
                };
                if (NativeMethods.DwmUpdateThumbnailProperties(e.ThumbId, ref props) != 0) { e.IsThumbnailBroken = true; e.BrokenRecoveryAttempts++; }
                else { e.LastScreenRect = newRect; e.LastVisible = shouldBeVisible; e.LastOpacity = e.Opacity; e.IsThumbnailBroken = false; }
            }
            catch { e.IsThumbnailBroken = true; }
        }
    }
    private int _thumbnailFrame = 0; private bool _wasDragging = false;

    public IntPtr GetWindowAt(Point worldPoint, float zoom, PointF pan, int titleBarHeight)
    {
        for (int pass = 0; pass < 2; pass++)
        {
            bool wantPinned = pass == 0;
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                var e = _entries[i];
                if (e.IsForeground || e.IsThumbnailBroken || e.IsPinned != wantPinned) continue;
                var r = new RectangleF(e.WorldRect.X, e.WorldRect.Y - titleBarHeight, e.WorldRect.Width, e.WorldRect.Height + titleBarHeight);
                if (r.Contains(worldPoint)) return e.Hwnd;
            }
        }
        return IntPtr.Zero;
    }
    
    public RectangleF GetWindowWorldRect(IntPtr hwnd) => _entries.FirstOrDefault(e => e.Hwnd == hwnd)?.WorldRect ?? RectangleF.Empty;
    public void MoveWindow(IntPtr hwnd, float x, float y) { var e = _entries.FirstOrDefault(x => x.Hwnd == hwnd); if (e != null) { e.WorldRect = new RectangleF(x, y, e.WorldRect.Width, e.WorldRect.Height); HasPendingChanges = true; } }
    public void ResizeWindow(IntPtr hwnd, float w, float h) { var e = _entries.FirstOrDefault(x => x.Hwnd == hwnd); if (e != null) { e.WorldRect = new RectangleF(e.WorldRect.X, e.WorldRect.Y, Math.Max(100, w), Math.Max(100, h)); HasPendingChanges = true; } }
    public void CloseWindow(IntPtr hwnd) { if (NativeMethods.IsWindow(hwnd)) NativeMethods.PostMessage(hwnd, NativeMethods.WM_CLOSE, IntPtr.Zero, IntPtr.Zero); }
    public void MinimizeWindow(IntPtr hwnd) { if (NativeMethods.IsWindow(hwnd)) { NativeMethods.PostMessage(hwnd, NativeMethods.WM_SYSCOMMAND, (IntPtr)NativeMethods.SC_MINIMIZE, IntPtr.Zero); var e = _entries.FirstOrDefault(x => x.Hwnd == hwnd); if (e != null) { e.IsForeground = false; _control.Invalidate(); } } }
    public void TogglePin(IntPtr hwnd) { var e = _entries.FirstOrDefault(x => x.Hwnd == hwnd); if (e != null) { e.IsPinned = !e.IsPinned; HasPendingChanges = true; _control.Invalidate(); } }

    public bool ActivateWindow(IntPtr hwnd, float zoom, PointF pan, Size screenSize)
    {
        var e = _entries.FirstOrDefault(x => x.Hwnd == hwnd); if (e == null || !NativeMethods.IsWindow(hwnd)) return false;
        BringToFront(hwnd);
        try { if (e.ThumbId != IntPtr.Zero) NativeMethods.DwmUnregisterThumbnail(e.ThumbId); } catch { }
        e.ThumbId = IntPtr.Zero; e.IsForeground = true; e.LastVisible = false;
        if (NativeMethods.IsIconic(hwnd)) NativeMethods.ShowWindow(hwnd, NativeMethods.SW_RESTORE);
        if (!NativeMethods.IsZoomed(hwnd)) NativeMethods.ShowWindow(hwnd, NativeMethods.SW_MAXIMIZE);
        NativeMethods.BringWindowToTop(hwnd);
        bool ok = NativeMethods.SetForegroundWindow(hwnd);
        if (!ok)
        {
            e.IsForeground = false; e.LastScreenRect = Rectangle.Empty; e.LastVisible = false; e.LastOpacity = -1;
            if (NativeMethods.IsWindow(hwnd) && NativeMethods.DwmRegisterThumbnail(_canvasHwnd, e.Hwnd, out var thumb) == 0)
                e.ThumbId = thumb;
            _control.Invalidate();
        }
        return ok;
    }

    public void ShowAllWindows()
    {
        foreach (var e in _entries)
        {
            if (e.ThumbId == IntPtr.Zero && !e.IsThumbnailBroken && NativeMethods.IsWindow(e.Hwnd))
            {
                if (NativeMethods.DwmRegisterThumbnail(_canvasHwnd, e.Hwnd, out var thumbId) == 0) e.ThumbId = thumbId;
                else e.IsThumbnailBroken = true;
            }
            else if (e.IsThumbnailBroken && NativeMethods.IsWindow(e.Hwnd) && e.BrokenRecoveryAttempts < 5)
            {
                e.BrokenRecoveryAttempts++;
                try { if (e.ThumbId != IntPtr.Zero) NativeMethods.DwmUnregisterThumbnail(e.ThumbId); } catch { }
                e.ThumbId = IntPtr.Zero;
                if (NativeMethods.DwmRegisterThumbnail(_canvasHwnd, e.Hwnd, out var thumbId) == 0)
                {
                    e.ThumbId = thumbId;
                    e.IsThumbnailBroken = false;
                    e.BrokenRecoveryAttempts = 0;
                }
            }
            e.IsForeground = false; e.LastScreenRect = Rectangle.Empty; e.LastVisible = false; e.LastOpacity = -1;
        }
        ReorderThumbnails();
        _control.Invalidate();
    }

    public void UnregisterAll()
    {
        foreach (var e in _entries) try { if (e.ThumbId != IntPtr.Zero) NativeMethods.DwmUnregisterThumbnail(e.ThumbId); } catch { }
        _entries.Clear(); _hwndSet.Clear(); _locationDebounce.Clear(); _processNameByPid.Clear(); _savedLayoutCache = null;
    }

    public void SaveLayout(bool force = false)
    {
        if (_entries.Count == 0) return;
        try
        {
            var list = new List<SavedWindow>();
            foreach (var e in _entries)
                list.Add(new SavedWindow { Title = e.Title, ClassName = e.ClassName, X = e.WorldRect.X, Y = e.WorldRect.Y, W = e.WorldRect.Width, H = e.WorldRect.Height, IsPinned = e.IsPinned, Opacity = e.Opacity });
            var tmp = _layoutPath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(list));
            File.Move(tmp, _layoutPath, overwrite: true);
            HasPendingChanges = false;
            _savedLayoutCache = list;
        }
        catch { }
    }

    private List<SavedWindow> LoadLayoutFromFile() { if (!File.Exists(_layoutPath)) return new List<SavedWindow>(); try { return JsonSerializer.Deserialize<List<SavedWindow>>(File.ReadAllText(_layoutPath)) ?? new(); } catch { return new List<SavedWindow>(); } }
}