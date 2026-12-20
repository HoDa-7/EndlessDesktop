using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace EndlessDesktop;

public partial class Form1
{
    // ═══════════════════════════════════════════════════════════
    //  Хит-тест: порядок = обратный порядок отрисовки
    // ═══════════════════════════════════════════════════════════

    private object? HitTest(Point screen) => HitTest(screen, out _);

    /// Возвращает объект под курсором и часть окна (кнопка, плашка, угол). Окна проверяются в экранных
    /// координатах теми же прямоугольниками, что и отрисовка.
    private object? HitTest(Point screen, out EntryPart part)
    {
        var (win, wp) = HitWindow(screen);
        part = wp;
        if (win != null) return win;

        var world = ToWorld(screen);
        var file = _settings.DroppedFiles.LastOrDefault(f => new RectangleF(f.X, f.Y, 64, 64).Contains(world));
        if (file != null) return file;

        var widget = _settings.Widgets.LastOrDefault(w => new RectangleF(w.X, w.Y, w.W, w.H).Contains(world));
        if (widget != null) return widget;

        // зона — фон, поэтому проверяется последней
        return _settings.Zones.LastOrDefault(z => new RectangleF(z.X, z.Y, z.W, z.H).Contains(world));
    }

    /// Нажатие на кнопку плашки окна.
    private void WindowButton(WindowManager.Entry e, EntryPart part)
    {
        if (_wm == null) return;
        switch (part)
        {
            case EntryPart.Pin: _wm.TogglePin(e.Hwnd); ScheduleSave(); break;
            case EntryPart.Open: OpenWindowWithFlight(e); break;
            case EntryPart.Close: _wm.CloseWindow(e.Hwnd); break;
        }
        KickAnimation();
        Invalidate();
    }

    // ═══════════════════════════════════════════════════════════
    //  Мышь
    // ═══════════════════════════════════════════════════════════

    private void OnMouseDown(object? sender, MouseEventArgs e)
    {
        Focus();
        CancelFlight();   // любое действие пользователя отменяет полёт камеры к окну
        _lastMouse = e.Location;
        _marqueeStart = e.Location;
        _lastMoveTick = Environment.TickCount64;
        _panVelocity = PointF.Empty;
        _snapGuides.Clear();
        _cursorPos = e.Location;

        var world = ToWorld(e.Location);

        if (e.Button == MouseButtons.Middle || (_spaceHeld && e.Button == MouseButtons.Left))
        { BeginPan(); return; }

        // Панель рисования и само рисование — раньше всего остального.
        if (PaintPanelMouseDown(e)) return;
        if (_drawMode)
        {
            if (e.Button is MouseButtons.Left or MouseButtons.Right) PaintMouseDown(e);
            return;
        }

        UpdateHover(e.Location, force: true);   // кнопки плашки существуют только пока окно «под наведением»

        if (e.Button == MouseButtons.Right) { ShowContextMenu(HitTest(e.Location), e.Location); return; }
        if (e.Button != MouseButtons.Left) return;

        // Панели холста (миникарта, HUD, панель рисования) забирают клик ПЕРВЫМИ и никогда не
        // перекрываются окнами: иначе клик по панели «проваливался» в мир под ней.
        if (_settings.ShowMinimap && MinimapRect.Contains(e.Location))
        { _drag = DragMode.Minimap; NavigateMinimap(e.Location); Capture = true; return; }

        if (_settings.ShowHUD && !_hudRect.IsEmpty && _hudRect.Contains(e.Location))
        { _drag = DragMode.MoveHud; Capture = true; return; }

        var target = HitTest(e.Location, out var part);
        _dragTarget = target;
        _dragWorld = world;
        float grip = ResizeGrip / _zoom;

        // Alt + файл → вынести наружу
        if (target is DroppedFile df && (ModifierKeys & Keys.Alt) != 0 && File.Exists(df.Path))
        {
            try { DoDragDrop(new DataObject(DataFormats.FileDrop, new[] { df.Path }), DragDropEffects.Copy); } catch { }
            return;
        }

        if (target is WindowManager.Entry btnWin && part is EntryPart.Pin or EntryPart.Open or EntryPart.Close)
        { WindowButton(btnWin, part); return; }

        switch (target)
        {
            case WindowManager.Entry win when part == EntryPart.Grip:
                _drag = DragMode.ResizeWindow;
                _dragSize = new PointF(win.WorldRect.Width, win.WorldRect.Height);
                _dragAspect = win.AspectRatio;
                break;

            case WindowManager.Entry win:
                UpdateMultiSelection(win);
                _drag = DragMode.MoveWindow;
                _dragOffset = new PointF(world.X - win.WorldRect.X, world.Y - win.WorldRect.Y);
                _wm.BringToFront(win.Hwnd);
                break;

            case WidgetData w when InGrip(new RectangleF(w.X, w.Y, w.W, w.H), world, grip):
                _drag = DragMode.ResizeWidget;
                _dragSize = new PointF(w.W, w.H);
                break;

            case WidgetData w:
                UpdateMultiSelection(w);
                _drag = DragMode.MoveWidget;
                _dragOffset = new PointF(world.X - w.X, world.Y - w.Y);
                break;

            case WorkspaceZone z when InGrip(new RectangleF(z.X, z.Y, z.W, z.H), world, grip):
                _drag = DragMode.ResizeZone;
                _dragSize = new PointF(z.W, z.H);
                break;

            case WorkspaceZone z when world.Y - z.Y < 40 / _zoom:
                _drag = DragMode.MoveZone;
                _dragOffset = new PointF(world.X - z.X, world.Y - z.Y);
                break;

            case DroppedFile f:
                UpdateMultiSelection(f);
                _drag = DragMode.MoveFile;
                _dragOffset = new PointF(world.X - f.X, world.Y - f.Y);
                break;

            default:
                if ((ModifierKeys & Keys.Control) != 0)
                { _drag = DragMode.Marquee; _marquee = new Rectangle(e.Location, Size.Empty); }
                else { _multi.Clear(); BeginPan(); return; }
                break;
        }

        // Фиксируем границы мира для прилипания к краям ОДИН раз на начало перетаскивания.
        // Иначе SnapToScreen привязывал бы объект к текущему виду камеры, и при перетаскивании
        // к краю экрана объект «замерзал» относительно камеры вместо движения в мире.
        _dragSnapBounds = _settings.SnapToScreen ? ContentBounds() : RectangleF.Empty;

        Capture = true;
        KickAnimation();
        Invalidate();
    }

    private void BeginPan()
    {
        CancelFlight();
        _targetZoom = _zoom; _targetPan = _pan;
        KickAnimation();
        _drag = DragMode.Pan;
        Cursor = Cursors.SizeAll;
        Capture = true;
        KickAnimation();
    }

    private void UpdateMultiSelection(object target)
    {
        if ((ModifierKeys & (Keys.Control | Keys.Shift)) != 0)
        { if (!_multi.Remove(target)) _multi.Add(target); }
        else if (!_multi.Contains(target)) { _multi.Clear(); _multi.Add(target); }
    }

    private void OnMouseMove(object? sender, MouseEventArgs e)
    {
        var world = ToWorld(e.Location);
        long now = Environment.TickCount64;
        float dt = Math.Max(0.004f, (now - _lastMoveTick) / 1000f);
        _cursorPos = e.Location;

        if (_drawMode && _drag == DragMode.None) { UpdatePaintHover(e.Location); Invalidate(); }

        switch (_drag)
        {
            case DragMode.PaintSlider: UpdatePaintSlider(e.Location); return;

            case DragMode.Draw or DragMode.Erase:
                PaintMouseMove(e.Location);
                return;

            case DragMode.Pan:
                float dx = e.X - _lastMouse.X, dy = e.Y - _lastMouse.Y;
                _pan = new PointF(_pan.X + dx, _pan.Y + dy);
                _targetPan = _pan;
                _panVelocity = new PointF(dx / dt, dy / dt);
                _lastMouse = e.Location; _lastMoveTick = now;
                // DWM НЕ обновляем здесь: единственный писатель превью — OnPaint (живая камера),
                // чтобы не было двух писателей rcDestination в очереди (дрожь). UpdateWindow
                // форсирует WM_PAINT сразу — превью идут кадр в кадр с холстом без лага очереди.
                Invalidate();
                Update();
                return;

            case DragMode.Minimap: NavigateMinimap(e.Location); return;

            case DragMode.MoveHud:
                _hudDragOffset.X += e.X - _lastMouse.X;
                _hudDragOffset.Y += e.Y - _lastMouse.Y;
                _lastMouse = e.Location;
                Invalidate();
                return;

            case DragMode.Marquee:
                _marquee = new Rectangle(Math.Min(_marqueeStart.X, e.X), Math.Min(_marqueeStart.Y, e.Y),
                                         Math.Abs(e.X - _marqueeStart.X), Math.Abs(e.Y - _marqueeStart.Y));
                Invalidate();
                return;

        }

        if (_drag != DragMode.None && _dragTarget != null)
        {
            _snapGuides.Clear();
            switch (_drag)
            {
                case DragMode.MoveWindow when _dragTarget is WindowManager.Entry win:
                    var p = SnapPosition(new PointF(world.X - _dragOffset.X, world.Y - _dragOffset.Y), win.WorldRect.Size, win);
                    var delta = new PointF(p.X - win.WorldRect.X, p.Y - win.WorldRect.Y);
                    if (_multi.Contains(win) && _multi.Count > 1)
                        foreach (var o in _multi.OfType<WindowManager.Entry>())
                            _wm.MoveWindow(o.Hwnd, o.WorldRect.X + delta.X, o.WorldRect.Y + delta.Y);
                    else _wm.MoveWindow(win.Hwnd, p.X, p.Y);
                    break;

                case DragMode.ResizeWindow when _dragTarget is WindowManager.Entry rw:
                    // Без искусственного минимума: держим только «> 0» (деление на aspect ниже).
                    float nw = Math.Max(1f, _dragSize.X + world.X - _dragWorld.X);
                    _wm.ResizeWindow(rw.Hwnd, nw, nw / Math.Max(0.05f, _dragAspect));
                    break;

                case DragMode.MoveWidget when _dragTarget is WidgetData w:
                    var wp = SnapPosition(new PointF(world.X - _dragOffset.X, world.Y - _dragOffset.Y), new SizeF(w.W, w.H), w);
                    MoveSelectedWidgets(wp.X - w.X, wp.Y - w.Y, w);
                    break;

                case DragMode.ResizeWidget when _dragTarget is WidgetData w:
                    w.W = Math.Max(1f, _dragSize.X + world.X - _dragWorld.X);
                    w.H = Math.Max(1f, _dragSize.Y + world.Y - _dragWorld.Y);
                    break;

                case DragMode.MoveZone when _dragTarget is WorkspaceZone z:
                    z.X = world.X - _dragOffset.X; z.Y = world.Y - _dragOffset.Y;
                    break;

                case DragMode.ResizeZone when _dragTarget is WorkspaceZone z:
                    z.W = Math.Max(1f, _dragSize.X + world.X - _dragWorld.X);
                    z.H = Math.Max(1f, _dragSize.Y + world.Y - _dragWorld.Y);
                    break;

                case DragMode.MoveFile when _dragTarget is DroppedFile f:
                    var fp = SnapPosition(new PointF(world.X - _dragOffset.X, world.Y - _dragOffset.Y), new SizeF(64, 64), f);
                    var fd = new PointF(fp.X - f.X, fp.Y - f.Y);
                    if (_multi.Contains(f) && _multi.Count > 1)
                        foreach (var o in _multi.OfType<DroppedFile>()) { o.X += fd.X; o.Y += fd.Y; }
                    else { f.X = fp.X; f.Y = fp.Y; }
                    break;
            }
            KickAnimation();
            Invalidate();
            return;
        }

        _lastMouse = e.Location;
        _lastMoveTick = now;
        if (!_drawMode) UpdateHover(e.Location);
    }

    private void MoveSelectedWidgets(float dx, float dy, WidgetData anchor)
    {
        if (_multi.Contains(anchor) && _multi.Count > 1)
            foreach (var o in _multi.OfType<WidgetData>()) { o.X += dx; o.Y += dy; }
        else { anchor.X += dx; anchor.Y += dy; }
    }

    private void OnMouseUp(object? sender, MouseEventArgs e)
    {
        if (_drag == DragMode.Marquee && _marquee.Width > 3 && _marquee.Height > 3)
        {
            var wr = new RectangleF(ToWorld(_marquee.Location), new SizeF(_marquee.Width / _zoom, _marquee.Height / _zoom));
            if (_wm != null)
                foreach (var en in _wm.GetEntries())
                    if (en.Shown && wr.IntersectsWith(en.WorldRect)) _multi.Add(en);
            foreach (var w in _settings.Widgets) if (wr.IntersectsWith(new RectangleF(w.X, w.Y, w.W, w.H))) _multi.Add(w);
            foreach (var f in _settings.DroppedFiles) if (wr.IntersectsWith(new RectangleF(f.X, f.Y, 64, 64))) _multi.Add(f);
        }

        if (_drag == DragMode.MoveHud)
        {
            _settings.HudX += _hudDragOffset.X;
            _settings.HudY += _hudDragOffset.Y;
            _hudDragOffset = PointF.Empty;
            ScheduleSave();
        }

        if (_drag is DragMode.Draw or DragMode.Erase) PaintMouseUp();
        if (_drag == DragMode.PaintSlider) ScheduleSave();

        if (_drag is DragMode.MoveWindow or DragMode.ResizeWindow or DragMode.MoveWidget or DragMode.ResizeWidget
            or DragMode.MoveZone or DragMode.ResizeZone or DragMode.MoveFile) ScheduleSave();

        if (_drag != DragMode.Pan) _panVelocity = PointF.Empty;
        _drag = DragMode.None;
        _dragTarget = null;
        _snapGuides.Clear();
        Capture = false;
        Cursor = _drawMode ? Cursors.Cross : Cursors.Default;
        KickAnimation();
        Invalidate();
    }

    private void OnMouseWheel(object? sender, MouseEventArgs e)
    {
        CancelFlight();
        var world = ToWorld(e.Location);

        if (!_drawMode && ModifierKeys == Keys.Control && HitTest(e.Location) is WindowManager.Entry win)
        {
            // Прозрачность: 0..255 без искусственного «не ниже 50» — окно можно сделать совсем прозрачным.
            win.Opacity = Math.Clamp(win.Opacity + (e.Delta > 0 ? 15 : -15), 0, 255);
            _wm.HasPendingChanges = true;   // иначе раскладка с новой прозрачностью не сохранялась
            KickAnimation();
            ScheduleSave();
            return;
        }

        // Потолок ZoomMax: без него ливень колеса разгоняет _targetZoom в ±Infinity, и
        // геометрия (сетка, ScreenRect) уходит в бесконечность — GDI+ DrawLine бросает
        // OverflowException, холст падает в OnPaint.
        _targetZoom = Math.Clamp(_targetZoom * MathF.Exp(e.Delta * 0.0012f), UiConstants.ZoomEpsilon, UiConstants.ZoomMax);
        _targetPan = new PointF(e.X - world.X * _targetZoom, e.Y - world.Y * _targetZoom);
        // Во время ливня колеса тики анимации голодают: BeginInvoke(RenderFrame) из таймера
        // встаёт в хвост за потоком WM_MOUSEWHEEL (замер: 1–2 Гц вместо 60) — _zoom замирает
        // и «догоняет» цель рывками после отпускания. Поэтому камеру ведём ПРЯМО здесь,
        // событие за событием (аналог пан-пути: live-камера в обработчике ввода) — превью
        // и холст идут синхронно с колесом. Плавность догоняющего сглаживания (_zoom →
        // _targetZoom в RenderLoop) сохраняется для хвоста после отпускания.
        _zoom = _targetZoom;
        _pan = _targetPan;
        // DWM НЕ обновляем здесь: единственный писатель превью — OnPaint. Синхронный Sync из
        // обработчика колеса писал dest от ЦЕЛИ, пока RenderLoop между тиками перетирал dest
        // кэшем — два источника в очереди давали дрожь. UpdateWindow форсирует WM_PAINT сразу,
        // не дожидаясь очереди под потоком WM_MOUSEWHEEL.
        Invalidate();
        Update();
        KickAnimation();
        ScheduleSave();
    }

    private async void OnMouseDoubleClick(object? sender, MouseEventArgs e)
    {
        if (_drawMode) return;
        var target = HitTest(e.Location, out var part);
        if (part is EntryPart.Pin or EntryPart.Open or EntryPart.Close) return;   // кнопка уже сработала по первому клику

        switch (target)
        {
            case WindowManager.Entry win:
                OpenWindowWithFlight(win);
                break;
            case WidgetData w: await EditWidgetAsync(w); break;
            case WorkspaceZone z: EditZone(z); break;
            case DroppedFile f: OpenFile(f); break;
            default: ResetView(); break;
        }
    }

    private void UpdateHover(Point screen, bool force = false)
    {
        long now = Environment.TickCount64;
        if (!force && now - _lastHoverTick < 12) return;
        _lastHoverTick = now;

        var prev = _hover;
        var prevPart = _hoverPart;
        var world = ToWorld(screen);
        _hover = HitTest(screen, out _hoverPart);

        if (_spaceHeld) Cursor = Cursors.SizeAll;
        else
        {
            Cursor = Cursors.Default;
            float grip = ResizeGrip / _zoom;
            if (_hover is WindowManager.Entry)
                Cursor = _hoverPart switch
                {
                    EntryPart.Grip => Cursors.SizeNWSE,
                    EntryPart.Close or EntryPart.Open or EntryPart.Pin => Cursors.Hand,
                    EntryPart.Plate => Cursors.SizeAll,
                    _ => Cursors.Hand
                };
            else if (_hover is WidgetData wd) Cursor = InGrip(new RectangleF(wd.X, wd.Y, wd.W, wd.H), world, grip) ? Cursors.SizeNWSE : Cursors.Hand;
            else if (_hover is WorkspaceZone z)
            {
                var r = new RectangleF(z.X, z.Y, z.W, z.H);
                if (InGrip(r, world, grip)) Cursor = Cursors.SizeNWSE;
                else if (world.Y - z.Y < 40 / _zoom) Cursor = Cursors.Hand;
            }
            else if (_hover != null) Cursor = Cursors.Hand;
        }

        if (!ReferenceEquals(prev, _hover) || prevPart != _hoverPart) { KickAnimation(); Invalidate(); }
    }

    // ═══════════════════════════════════════════════════════════
    //  Прилипание
    // ═══════════════════════════════════════════════════════════

    private PointF SnapPosition(PointF pos, SizeF size, object? exclude)
    {
        float tol = _settings.SnapTolerance / _zoom;

        if (_settings.SnapToGrid)
        {
            float g = _settings.GridSize;
            pos = new PointF(MathF.Round(pos.X / g) * g, MathF.Round(pos.Y / g) * g);
        }

        if (_settings.SnapToWindows && _wm != null)
            foreach (var e in _wm.GetEntries())
            {
                if (ReferenceEquals(e, exclude) || !e.Shown) continue;
                var r = e.WorldRect;
                if (Math.Abs(pos.X - r.Right) < tol) { pos.X = r.Right; AddGuide(r.Right, r.Top, r.Right, r.Bottom); }
                if (Math.Abs(pos.X + size.Width - r.Left) < tol) { pos.X = r.Left - size.Width; AddGuide(r.Left, r.Top, r.Left, r.Bottom); }
                if (Math.Abs(pos.Y - r.Bottom) < tol) { pos.Y = r.Bottom; AddGuide(r.Left, r.Bottom, r.Right, r.Bottom); }
                if (Math.Abs(pos.Y + size.Height - r.Top) < tol) { pos.Y = r.Top - size.Height; AddGuide(r.Left, r.Top, r.Right, r.Top); }
                if (Math.Abs(pos.X - r.Left) < tol) { pos.X = r.Left; AddGuide(r.Left, r.Top, r.Left, r.Bottom); }
                if (Math.Abs(pos.Y - r.Top) < tol) { pos.Y = r.Top; AddGuide(r.Left, r.Top, r.Right, r.Top); }
            }

        if (_settings.SnapToScreen && !_dragSnapBounds.IsEmpty)
        {
            // Границы зафиксированы в начале перетаскивания (см. OnMouseDown) — мир, а не вид камеры.
            var v = _dragSnapBounds;
            if (Math.Abs(pos.X - v.Left) < tol) pos.X = v.Left;
            if (Math.Abs(pos.Y - v.Top) < tol) pos.Y = v.Top;
            if (Math.Abs(pos.X + size.Width - v.Right) < tol) pos.X = v.Right - size.Width;
            if (Math.Abs(pos.Y + size.Height - v.Bottom) < tol) pos.Y = v.Bottom - size.Height;
        }

        return pos;
    }

    private void AddGuide(float x1, float y1, float x2, float y2)
    {
        if (_snapGuides.Count > 24) return;
        _snapGuides.Add((new PointF(x1, y1), new PointF(x2, y2)));
    }

    // ═══════════════════════════════════════════════════════════
    //  Клавиатура
    // ═══════════════════════════════════════════════════════════

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Space) { _spaceHeld = true; Cursor = Cursors.SizeAll; e.Handled = true; return; }

        if (e.KeyCode == Keys.Escape)
        {
            CancelFlight();
            SetDrawMode(false);
            _multi.Clear();
            _drag = DragMode.None; Capture = false;
            Cursor = Cursors.Default;
            Invalidate();
            e.Handled = true;
            return;
        }

        if (PaintKeyDown(e)) { e.Handled = true; return; }

        if (Matches(e, _settings.ToggleGridKey)) { _settings.ShowGrid = !_settings.ShowGrid; ScheduleSave(); Invalidate(); e.Handled = true; return; }
        if (Matches(e, _settings.ZoomToFitAllKey)) { ZoomToFit(); e.Handled = true; return; }
        if (Matches(e, _settings.NextWallpaperKey)) { NextWallpaper(); e.Handled = true; return; }
        if (Matches(e, _settings.SaveLayoutKey)) { SaveAll(); e.Handled = true; return; }
        if (Matches(e, _settings.SearchKey)) { ShowCommandPalette(); e.Handled = true; return; }
        if (Matches(e, _settings.RefreshKey)) { _wm.Refresh(); _ = InitModsAsync(); _ = RebuildWallpaperAsync(); e.Handled = true; return; }

        if (e.Control && e.KeyCode == Keys.D)
        { SetDrawMode(!_drawMode); e.Handled = true; return; }

        if (e.KeyCode == Keys.Delete) { DeleteSelection(); e.Handled = true; return; }

        if (e.Control && e.KeyCode == Keys.Enter && _hover is WindowManager.Entry win)
        { OpenWindowWithFlight(win); e.Handled = true; }
    }

    private void OnKeyUp(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode != Keys.Space) return;
        _spaceHeld = false;
        Cursor = _drawMode ? Cursors.Cross : Cursors.Default;
    }

    private static bool Matches(KeyEventArgs e, Keys k)
        => e.KeyCode == (k & Keys.KeyCode)
        && e.Control == ((k & Keys.Control) != 0)
        && e.Shift == ((k & Keys.Shift) != 0)
        && e.Alt == ((k & Keys.Alt) != 0);

    private void DeleteSelection()
    {
        var targets = _multi.Count > 0 ? _multi.ToList() : new List<object>();
        if (targets.Count == 0 && _hover != null) targets.Add(_hover);
        if (!ConfirmDeleteWidgets(targets.OfType<WidgetData>().ToList())) return;

        bool any = false;
        foreach (var o in targets)
            switch (o)
            {
                case DroppedFile f: _settings.DroppedFiles.Remove(f); any = true; break;
                case WidgetData w: w.CachedMod = null; _settings.Widgets.Remove(w); any = true; break;
                case WorkspaceZone z: _settings.Zones.Remove(z); any = true; break;
            }

        _multi.Clear();
        _hover = null;
        if (any) { ScheduleSave(); Invalidate(); }
    }

    // ═══════════════════════════════════════════════════════════
    //  Drag & Drop файлов
    // ═══════════════════════════════════════════════════════════

    private void OnDragEnter(object? sender, DragEventArgs e)
    {
        if (e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy;
    }

    private void OnDragDrop(object? sender, DragEventArgs e)
    {
        if (e.Data?.GetData(DataFormats.FileDrop) is not string[] files) return;
        var world = ToWorld(PointToClient(new Point(e.X, e.Y)));
        int i = 0;
        foreach (var path in files)
        {
            _settings.DroppedFiles.Add(new DroppedFile { Path = path, X = world.X + (i % 5) * 80, Y = world.Y + (i / 5) * 90 });
            i++;
        }
        ScheduleSave();
        Invalidate();
    }

    private static readonly HashSet<string> RiskyExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe", ".bat", ".cmd", ".ps1", ".msi", ".lnk", ".vbs", ".vbe", ".js", ".jse", ".wsf",
        ".hta", ".jar", ".scr", ".com", ".reg", ".msc", ".cpl"
    };

    private void OpenFile(DroppedFile f)
    {
        try
        {
            if (_settings.FileDropAction == DropAction.OpenFolder)
            { Process.Start("explorer.exe", $"/select,\"{f.Path}\""); return; }

            string ext = Path.GetExtension(f.Path).ToLowerInvariant();
            if (_settings.ConfirmBeforeRunExe && RiskyExtensions.Contains(ext))
                if (!DialogService.Confirm(this, Lang.Get("Warning"),
                        $"{Lang.Get("ConfirmRunExe")}\n\n{f.Path}", DialogService.Kind.Warning)) return;

            Process.Start(new ProcessStartInfo(f.Path) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            DialogService.Error(this, Lang.Get("Error"), $"{Lang.Get("ErrorOpenFile")} {ex.Message}");
        }
    }

    private static void OpenTerminal(string path)
    {
        string dir = Directory.Exists(path) ? path : Path.GetDirectoryName(path) ?? "";
        // Путь вида C:\ в кавычках заканчивался на \" и ломал разбор аргументов — удваиваем слэш.
        string arg = dir.EndsWith('\\') ? dir + "\\" : dir;
        try { Process.Start(new ProcessStartInfo("wt.exe", $"-d \"{arg}\"") { UseShellExecute = true }); }
        catch { try { Process.Start(new ProcessStartInfo("cmd.exe", $"/K cd /d \"{arg}\"") { UseShellExecute = true }); } catch { } }
    }
}
