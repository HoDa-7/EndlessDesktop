using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace EndlessDesktop;

public partial class Form1
{
    private static ToolStripMenuItem MenuItem(string text, Action action)
    {
        var item = new ToolStripMenuItem(text);
        item.Click += (s, e) => action();
        return item;
    }

    /// Виджеты с данными (текст заметок, настройки мода) удаляются/сбрасываются безвозвратно — спрашиваем.
    private bool ConfirmDeleteWidgets(IReadOnlyCollection<WidgetData> widgets)
    {
        if (!widgets.Any(w => w.ModState.Count > 0)) return true;
        return DialogService.Confirm(this, Lang.Get("Warning"),
            Lang.Tr("У виджета есть сохранённые данные (например, текст заметки). Они будут потеряны. Продолжить?",
                    "The widget has saved data (for example, note text). It will be lost. Continue?"),
            DialogService.Kind.Warning);
    }

    private static string DescribeUpdate(ModUpdate u)
    {
        string s = "•  " + u.Name + (u.Version.Length > 0 ? "  v" + u.Version : "");
        if (u.NewRisk != ModRisk.None) s += "   ! " + Lang.Tr("новое: ", "new: ") + ModLoader.Describe(u.NewRisk);
        if (u.LocalEdited) s += "   * " + Lang.Tr("локальные правки будут перезаписаны", "local edits will be overwritten");
        return s;
    }

    private void ShowContextMenu(object? target, Point at)
    {
        var menu = new ModernContextMenuStrip();
        switch (target)
        {
            case WindowManager.Entry win: FillWindowMenu(menu, win); break;
            case WidgetData w: FillWidgetMenu(menu, w); break;
            case WorkspaceZone z: FillZoneMenu(menu, z); break;
            case DroppedFile f: FillFileMenu(menu, f); break;
            default: FillCanvasMenu(menu, at); break;
        }
        menu.Show(this, at);
    }

    private void FillWindowMenu(ContextMenuStrip menu, WindowManager.Entry win)
    {
        menu.Items.Add(MenuItem(Lang.Get("Maximize"), () => OpenWindowWithFlight(win)));
        menu.Items.Add(MenuItem(win.IsPinned ? Lang.Get("Unpin") : Lang.Get("Pin"), () => { _wm.TogglePin(win.Hwnd); ScheduleSave(); }));

        var align = new ToolStripMenuItem(Lang.Get("Align"));
        var view = ViewWorld;
        align.DropDownItems.AddRange(new ToolStripItem[]
        {
            MenuItem(Lang.Get("Left"),    () => Align(win, view.Left, null)),
            MenuItem(Lang.Get("Right"),   () => Align(win, view.Right - win.WorldRect.Width, null)),
            MenuItem(Lang.Get("Top"),     () => Align(win, null, view.Top)),
            MenuItem(Lang.Get("Bottom"),  () => Align(win, null, view.Bottom - win.WorldRect.Height)),
            MenuItem(Lang.Get("CenterH"), () => Align(win, view.Left + (view.Width - win.WorldRect.Width) / 2, null)),
            MenuItem(Lang.Get("CenterV"), () => Align(win, null, view.Top + (view.Height - win.WorldRect.Height) / 2))
        });
        menu.Items.Add(align);
        menu.Items.Add(MenuItem(Lang.Get("Minimize"), () => _wm.MinimizeWindow(win.Hwnd)));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(MenuItem(Lang.Get("Close"), () => _wm.CloseWindow(win.Hwnd)));
    }

    private void Align(WindowManager.Entry win, float? x, float? y)
    {
        _wm.MoveWindow(win.Hwnd, x ?? win.WorldRect.X, y ?? win.WorldRect.Y);
        ScheduleSave();
        KickAnimation();
        Invalidate();
    }

    private void FillWidgetMenu(ContextMenuStrip menu, WidgetData w)
    {
        if (w.IsMod)
        {
            if (ModGuard.HasEditor(w.CachedMod))
                menu.Items.Add(MenuItem(Lang.Get("WidgetSettings"), async () => await EditWidgetAsync(w)));

            if (!string.IsNullOrEmpty(w.ModId))
                menu.Items.Add(MenuItem("Открыть код", () => OpenModEditor(w.ModId)));

            menu.Items.Add(MenuItem(Lang.Get("Reset"), async () =>
            {
                if (!ConfirmDeleteWidgets(new[] { w })) return;
                w.CachedMod = null;
                w.ModState.Clear();
                w.LoadError = null;
                await AttachModsAsync();
                ScheduleSave();
                Invalidate();
            }));

            if (!string.IsNullOrEmpty(w.ModId))
                menu.Items.Add(MenuItem(Lang.Get("Refresh"), async () =>
                {
                    w.CachedMod = null;
                    await ModCatalog.ScanAsync();
                    await AttachModsAsync();
                    Invalidate();
                }));
        }
        else
        {
            menu.Items.Add(MenuItem(Lang.Get("WidgetSettings"), async () => await EditWidgetAsync(w)));
        }

        menu.Items.Add(MenuItem(Lang.Get("Add"), async () =>
        {
            var copy = w.CloneShallow();
            copy.CachedMod = null;
            copy.X += 30;
            copy.Y += 30;
            _settings.Widgets.Add(copy);
            await AttachModsAsync();
            ScheduleSave();
            Invalidate();
        }));

        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(MenuItem(Lang.Get("DeleteWidget"), () =>
        {
            if (!ConfirmDeleteWidgets(new[] { w })) return;
            w.CachedMod = null;
            _settings.Widgets.Remove(w);
            _multi.Remove(w);
            ScheduleSave();
            Invalidate();
        }));
    }

    private void FillZoneMenu(ContextMenuStrip menu, WorkspaceZone z)
    {
        menu.Items.Add(MenuItem(Lang.Get("ZoneSettings"), () => EditZone(z)));
        menu.Items.Add(MenuItem(Lang.Get("DeleteZone"), () => { _settings.Zones.Remove(z); ScheduleSave(); Invalidate(); }));
    }

    private void FillFileMenu(ContextMenuStrip menu, DroppedFile f)
    {
        menu.Items.Add(MenuItem(Lang.Get("OpenFile"), () => OpenFile(f)));
        menu.Items.Add(MenuItem(Lang.Get("ShowInExplorer"), () => { try { Process.Start("explorer.exe", $"/select,\"{f.Path}\""); } catch { } }));
        menu.Items.Add(MenuItem(Lang.Get("CopyPath"), () => { try { Clipboard.SetText(f.Path); } catch { } }));
        menu.Items.Add(MenuItem(Lang.Get("OpenTerminal"), () => OpenTerminal(f.Path)));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(MenuItem(Lang.Get("Delete"), () => { _settings.DroppedFiles.Remove(f); ScheduleSave(); Invalidate(); }));
    }

    private void FillCanvasMenu(ContextMenuStrip menu, Point at)
    {
        menu.Items.Add(BuildAddWidgetMenu(at));
        menu.Items.Add(MenuItem(Lang.Get("AddZone"), () => CreateZoneAt(at)));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(MenuItem(Lang.Get("Marketplace"), () => ShowMarketplace(at)));
        menu.Items.Add(MenuItem(Lang.Tr("Редактор модов", "Mod editor"), () => OpenModEditor(null)));
        menu.Items.Add(MenuItem(Lang.Tr("Обновления модов", "Mod updates"), async () => await CheckModUpdatesAsync()));
        menu.Items.Add(MenuItem(Lang.Tr("Папка модов", "Mods folder"), () => { try { Process.Start("explorer.exe", ModCatalog.Folder); } catch { } }));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(MenuItem(Lang.Get("DrawMode") + " (Ctrl+D)", () => SetDrawMode(!_drawMode)));
        menu.Items.Add(MenuItem(Lang.Get("ZoomFit"), ZoomToFit));
        menu.Items.Add(MenuItem(Lang.Get("SearchPalette"), ShowCommandPalette));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(MenuItem(Lang.Tr("Выбрать папку обоев", "Choose wallpaper folder"), ChooseWallpaperFolder));
        menu.Items.Add(MenuItem(Lang.Get("Settings"), ShowSettings));
    }

    /// Выбор папки обоев из контекстного меню холста: кастомный диалог (TopMost, без системных
    /// хуков — не зависит от того, поверх или под чем он вызван), затем перезагрузка обоев.
    private void ChooseWallpaperFolder()
    {
        string? start = null;
        try { if (Directory.Exists(_settings.WallpaperFolder)) start = _settings.WallpaperFolder; } catch { }
        using var dlg = new FolderPickerDialog(start, this);
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        _settings.WallpaperFolder = dlg.SelectedPath;
        ScheduleSave();
        _wallpaperSig = "";
        _ = RebuildWallpaperAsync();
        Invalidate();
    }

    private ToolStripMenuItem BuildAddWidgetMenu(Point at)
    {
        var root = new ToolStripMenuItem(Lang.Get("AddWidget"));
        var world = ToWorld(at);

        // Все виджеты — это дополнения (моды), включая часы, погоду и систему.
        var mods = ModCatalog.All;
        if (mods.Count > 0)
        {
            foreach (var m in mods)
            {
                var info = m;
                var item = MenuItem(info.Name, async () => await AddModWidgetAsync(info.Id, world));
                if (info.Error != null) { item.Enabled = false; item.Text += "  (" + Lang.Tr("ошибка", "error") + ")"; }
                root.DropDownItems.Add(item);
            }
        }

        root.DropDownItems.Add(new ToolStripSeparator());
        root.DropDownItems.Add(MenuItem(Lang.Tr("Новый мод…", "New mod…"), () => OpenModEditor(null)));
        root.DropDownItems.Add(MenuItem(Lang.Get("Refresh"), async () => { await ModCatalog.ScanAsync(); Invalidate(); }));
        root.DropDownItems.Add(MenuItem(Lang.Get("Marketplace"), () => ShowMarketplace(at)));
        return root;
    }

    private void CreateZoneAt(Point at)
    {
        var world = ToWorld(at);
        var z = new WorkspaceZone { X = world.X, Y = world.Y };
        using var f = new ZoneEditForm(z);
        if (ShowModal(f) == DialogResult.OK) { _settings.Zones.Add(f.ResultZone); ScheduleSave(); }
        Invalidate();
    }

    private async void OpenModEditor(string? focusId)
    {
        using var editor = new ModEditorForm(focusId);
        ShowModal(editor);
        if (!string.IsNullOrEmpty(editor.CreatedModId))
        {
            var world = new PointF(ViewWorld.X + ViewWorld.Width / 2, ViewWorld.Y + ViewWorld.Height / 2);
            await AddModWidgetAsync(editor.CreatedModId, world);
        }
    }

    private bool _checkingUpdates;

    private async Task CheckModUpdatesAsync()
    {
        if (_checkingUpdates) return;
        _checkingUpdates = true;
        try
        {
            Cursor = Cursors.WaitCursor;
            var updates = await ModUpdater.CheckAsync();
            Cursor = Cursors.Default;

            if (updates.Count == 0)
            {
                DialogService.Success(this, Lang.Get("Info"),
                    Lang.Tr("Все установленные моды актуальны.", "All installed mods are up to date."));
                return;
            }

            string list = string.Join(Environment.NewLine, updates.Select(DescribeUpdate));
            bool risky = updates.Any(u => u.NewRisk != ModRisk.None);
            string text = Lang.Tr("Доступны обновления:", "Updates available:") + Environment.NewLine + list
                        + Environment.NewLine + Environment.NewLine
                        + Lang.Tr("Моды выполняются с правами приложения. Обновить сейчас?",
                                  "Mods run with the app's permissions. Update now?");
            if (!DialogService.Confirm(this, Lang.Get("Marketplace"), text,
                    risky ? DialogService.Kind.Warning : DialogService.Kind.Question)) return;

            int done = await ModUpdater.ApplyAsync(updates, this);
            var ids = new HashSet<string>(updates.Select(u => u.Id), StringComparer.OrdinalIgnoreCase);
            foreach (var w in _settings.Widgets)
                if (!string.IsNullOrEmpty(w.ModId) && ids.Contains(w.ModId)) w.CachedMod = null;

            await AttachModsAsync();
            ScheduleSave();
            Invalidate();

            DialogService.Success(this, Lang.Get("Info"), $"{Lang.Tr("Обновлено", "Updated")}: {done}/{updates.Count}");
        }
        catch (Exception ex)
        {
            Logger.Error("CheckModUpdates", ex);
            DialogService.Error(this, Lang.Get("Error"), ex.Message);
        }
        finally
        {
            Cursor = Cursors.Default;
            _checkingUpdates = false;
        }
    }

    private async Task EditWidgetAsync(WidgetData w)
    {
        if (w.IsMod)
        {
            if (w.CachedMod == null) await AttachModsAsync();
            if (ModGuard.TryEdit(w, this)) { ScheduleSave(); Invalidate(); return; }

            DialogService.Info(this, Lang.Get("WidgetSettings"), Lang.Tr("У этого мода нет своих настроек.",
                "This mod has no settings of its own."));
            return;
        }

        using var f = new WidgetEditForm(w);
        if (ShowModal(f) != DialogResult.OK) return;
        int i = _settings.Widgets.IndexOf(w);
        if (i >= 0) _settings.Widgets[i] = f.ResultWidget;
        ScheduleSave();
        Invalidate();
    }

    private void EditZone(WorkspaceZone z)
    {
        using var f = new ZoneEditForm(z);
        if (ShowModal(f) != DialogResult.OK) return;
        int i = _settings.Zones.IndexOf(z);
        if (i >= 0) _settings.Zones[i] = f.ResultZone;
        ScheduleSave();
        Invalidate();
    }

    private async void ShowMarketplace(Point at)
    {
        using var form = new MarketplaceForm();
        if (ShowModal(form) != DialogResult.OK || form.ResultWidget == null) return;

        var w = form.ResultWidget;
        var world = ToWorld(at);
        w.X = world.X - w.W / 2;
        w.Y = world.Y - w.H / 2;
        w.BornTick = Environment.TickCount64;
        _settings.Widgets.Add(w);
        KickAnimation();

        await AttachModsAsync();
        ScheduleSave();
        Invalidate();
    }

    private void ShowCommandPalette()
    {
        string gView = Lang.Tr("Вид", "View");
        string gEdit = Lang.Tr("Создание", "Create");
        string gWindows = Lang.Tr("Окна", "Windows");
        string gWidgets = Lang.Tr("Виджеты", "Widgets");
        string gApp = Lang.Tr("Приложение", "Application");

        var cmds = new List<PaletteCommand>
        {
            new(Lang.Get("ZoomFit"), Lang.Tr("показать всё содержимое", "fit everything on screen"), ZoomToFit)
                { Group = gView, Key = "Ctrl+0", Icon = UiIcon.Expand },
            new(Lang.Get("ToggleGrid"), Lang.Tr("клетчатый фон холста", "toggle the canvas grid"), () =>
                { _settings.ShowGrid = !_settings.ShowGrid; ScheduleSave(); Invalidate(); })
                { Group = gView, Key = "Ctrl+G", Icon = UiIcon.Rect },
            new(Lang.Get("DrawMode"), Lang.Tr("рисование поверх рабочего стола", "draw over the desktop"), () => SetDrawMode(!_drawMode))
                { Group = gView, Key = "Ctrl+D", Icon = UiIcon.Pencil },
            new(Lang.Get("NextBg"), Lang.Tr("следующие обои", "next wallpaper"), NextWallpaper)
                { Group = gView, Key = "Ctrl+N", Icon = UiIcon.Star },
            new(Lang.Tr("Приблизить", "Zoom in"), Lang.Tr("камера ближе к содержимому", "move the camera closer"), () => ZoomBy(1.25f))
                { Group = gView, Icon = UiIcon.Plus },
            new(Lang.Tr("Отдалить", "Zoom out"), Lang.Tr("камера дальше от содержимого", "move the camera away"), () => ZoomBy(1f / 1.25f))
                { Group = gView, Icon = UiIcon.Minus },

            new(Lang.Get("AddZone"), Lang.Tr("прямоугольная область на холсте", "a labelled area on the canvas"), () => CreateZoneAt(ClientCenter))
                { Group = gEdit, Key = "", Icon = UiIcon.Rect },
            new(Lang.Tr("Редактор модов", "Mod editor"), Lang.Tr("создание и правка .cs", "create and edit .cs"), () => OpenModEditor(null))
                { Group = gEdit, Icon = UiIcon.Pencil },
            new(Lang.Get("Marketplace"), Lang.Tr("каталог модов", "mod catalog"), () => ShowMarketplace(ClientCenter))
                { Group = gEdit, Icon = UiIcon.Folder },
            new(Lang.Tr("Обновления модов", "Mod updates"), ModUpdater.ResolveIndexUrl(), async () => await CheckModUpdatesAsync())
                { Group = gEdit, Icon = UiIcon.Refresh },

            new(Lang.Get("Refresh"), Lang.Tr("перечитать окна и моды", "re-read windows and mods"), () => { _wm.Refresh(); _ = InitModsAsync(); _ = RebuildWallpaperAsync(); })
                { Group = gApp, Key = "F5", Icon = UiIcon.Refresh },
            new(Lang.Get("SaveLayout"), Lang.Tr("сохранить раскладку сейчас", "save the layout now"), SaveAll)
                { Group = gApp, Key = "Ctrl+S", Icon = UiIcon.Check },
            new(Lang.Get("Settings"), Lang.Tr("общие, оформление, окна…", "general, appearance, windows…"), ShowSettings)
                { Group = gApp, Icon = UiIcon.Settings },
            new(Lang.Get("Exit"), Lang.Tr("закрыть приложение", "quit the app"), () => { _reallyExit = true; Close(); })
                { Group = gApp, Icon = UiIcon.Close }
        };

        foreach (var m in ModCatalog.All.Where(m => m.Error == null))
        {
            var info = m;
            cmds.Add(new PaletteCommand(info.Name, Lang.Get("AddWidget"),
                async () => await AddModWidgetAsync(info.Id, new PointF(ViewWorld.X + ViewWorld.Width / 2, ViewWorld.Y + ViewWorld.Height / 2)))
                { Group = gWidgets, Icon = UiIcon.Plus });
        }

        foreach (var w in _settings.Widgets)
        {
            var widget = w;
            string name = widget.CachedMod?.Name ?? (widget.IsMod ? widget.ModId : Lang.Get(widget.Type));
            cmds.Add(new PaletteCommand(name, Lang.Get("WidgetSettings"), async () => await EditWidgetAsync(widget))
                { Group = gWidgets, Icon = UiIcon.Settings });
        }

        if (_wm != null)
            foreach (var e in _wm.GetEntries())
            {
                var entry = e;
                cmds.Add(new PaletteCommand(entry.Title, Lang.Get("Maximize"), () => OpenWindowWithFlight(entry))
                    { Group = gWindows, Icon = UiIcon.Open });
            }

        using var f = new CommandPaletteForm(cmds);
        ShowModal(f);
    }

    /// Плавное изменение масштаба камеры (то же, что колесо мыши, но с клавиатуры/из палитры).
    private void ZoomBy(float factor)
    {
        var center = new PointF((ClientSize.Width / 2f - _pan.X) / _zoom, (ClientSize.Height / 2f - _pan.Y) / _zoom);
        float z = Math.Clamp(_targetZoom * factor, UiConstants.ZoomEpsilon, UiConstants.ZoomMax);
        _targetZoom = z;
        _targetPan = new PointF(ClientSize.Width / 2f - center.X * z, ClientSize.Height / 2f - center.Y * z);
        KickAnimation();
        ScheduleSave();
    }

    private async void ShowSettings()
    {
        // Клон должен содержать ТЕКУЩИЙ вид, а не тот, что был при последнем сохранении.
        _settings.Zoom = _targetZoom; _settings.PanX = _targetPan.X; _settings.PanY = _targetPan.Y;
        var backup = _settings.Clone();
        using var form = new SettingsForm(_settings);
        form.LivePreviewRequested += OnLivePreview;

        if (ShowModal(form) == DialogResult.OK)
        {
            _settings.CopyFrom(form.Result);
            _settings.Save();
            Lang.SetLanguage(_settings.Language);
            ApplyCssTheme();
            RebuildThemeResources();
            UnregisterHotkeys();
            RegisterHotkeys();
            ApplySlideshowSettings();
            ApplyAutoSaveSettings();
            ApplyTopMost();
            _wm.Refresh();
            _wallpaperSig = "";
            _ = RebuildWallpaperAsync();
            _multi.Clear(); _hover = null;   // CopyFrom пересоздал объекты виджетов — старые ссылки недействительны
            await AttachModsAsync();         // повторный ScanAsync не нужен: каталог модов от настроек не зависит
        }
        else
        {
            _settings.CopyFrom(backup);
            _multi.Clear(); _hover = null;
            RebuildThemeResources();
            _wallpaperSig = "";
            _ = RebuildWallpaperAsync();
        }

        form.LivePreviewRequested -= OnLivePreview;
        KickAnimation();
        Invalidate();
    }

    private void OnLivePreview(CanvasSettings d)
    {
        _settings.BgColor = d.BgColor;
        _settings.GridColor = d.GridColor;
        _settings.AxisColor = d.AxisColor;
        _settings.ShowGrid = d.ShowGrid;
        _settings.DotGrid = d.DotGrid;
        _settings.GridSize = d.GridSize;
        _settings.ShowHUD = d.ShowHUD;
        _settings.ShowMinimap = d.ShowMinimap;
        _settings.ShowFileLabels = d.ShowFileLabels;
        _settings.ShowWindowTitleBar = d.ShowWindowTitleBar;
        _settings.ShowWindowTitleText = d.ShowWindowTitleText;
        _settings.TitleBarHeight = d.TitleBarHeight;
        _settings.TitleFontSize = d.TitleFontSize;
        _settings.ShowWidgetShadow = d.ShowWidgetShadow;
        _settings.WidgetOpacity = d.WidgetOpacity;
        _settings.WidgetCornerRadius = d.WidgetCornerRadius;
        _settings.Theme = d.Theme;
        _settings.AnimationSpeed = d.AnimationSpeed;
        _settings.UseGpuRenderer = d.UseGpuRenderer;
        _settings.ApplyRuntimeConfig();

        RebuildThemeResources();
        _wallpaperSig = "";
        _ = RebuildWallpaperAsync();
        KickAnimation();
        Invalidate();
    }
}
