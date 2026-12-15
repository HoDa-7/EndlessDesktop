using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace EndlessDesktop;

/// Самопроверка интерфейса без участия пользователя.
/// Запуск: EndlessDesktop.exe --selftest-dialogs
/// Каждый диалог создаётся и размещается на экране, но не показывается; ошибки конструкторов
/// (раньше из-за них не открывались Настройки) печатаются и дают ненулевой код возврата.
internal static class SelfTest
{
    /// Диагностика списка окон: что реально видит менеджер (hwnd, класс, заголовок, состояние превью).
    public static int DumpWindows()
    {
        Application.EnableVisualStyles();
        // Реальное (но невидимое) окно-приёмник: без него DWM отказывается регистрировать превью.
        using var host = new Form { FormBorderStyle = FormBorderStyle.None, ShowInTaskbar = false, Width = 300, Height = 200 };
        host.CreateControl();

        var settings = CanvasSettings.Load();
        settings.BlacklistedProcesses.Clear();
        using var wm = new WindowManager(host.Handle, settings);
        wm.Refresh();

        var all = wm.GetEntries().ToList();
        Console.WriteLine($"TOTAL={all.Count}");
        foreach (var e in all.OrderBy(x => x.ClassName).ThenBy(x => x.Title))
            Console.WriteLine($"{e.ClassName,-42} | {e.Title,-48} | shown={e.Shown,-5} | fg={e.IsForeground,-5} | min={e.IsMinimized,-5} | thumb={(e.ThumbId != IntPtr.Zero)} | {e.RealW}x{e.RealH}");

        var seen = new System.Collections.Generic.HashSet<IntPtr>(all.Select(x => x.Hwnd));
        NativeMethods.EnumWindows((h, _) =>
        {
            if (seen.Contains(h)) return true;
            if (!NativeMethods.IsWindowVisible(h)) return true;
            string cls = NativeMethods.GetClass(h);
            if (cls is not ("CabinetWClass" or "ExploreWClass" or "ApplicationFrameWindow")) return true;
            NativeMethods.TryGetFrameRect(h, out var r);
            Console.WriteLine($"NOT-IN-LIST {cls} | {NativeMethods.GetTitle(h)} | iconic={NativeMethods.IsIconic(h)} | {r.Width}x{r.Height}");
            return true;
        }, IntPtr.Zero);
        return 0;
    }

    /// Замер стоимости кадра: рисует холст в память с реальными окнами, по фазам.
    /// Запуск: EndlessDesktop.exe --bench-frames
    public static int BenchFrames()
    {
        Application.EnableVisualStyles();
        using var host = new Form { FormBorderStyle = FormBorderStyle.None, ShowInTaskbar = false, Width = 300, Height = 200 };
        host.CreateControl();

        var settings = CanvasSettings.Load();
        settings.BlacklistedProcesses.Clear();

        using var wm = new WindowManager(host.Handle, settings);
        wm.Refresh();
        Console.WriteLine($"windows={wm.Count} gpu={settings.UseGpuRenderer}");

        var screen = Screen.PrimaryScreen!.Bounds;
        using var bmp = new Bitmap(Math.Max(640, screen.Width / 2), Math.Max(480, screen.Height / 2));

        // Прогрев: первый кадр всегда дороже (JIT, кэши шрифтов и теней).
        using (var g = Graphics.FromImage(bmp)) DrawSample(g, wm, settings, 0);

        const int frames = 60;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < frames; i++)
        {
            using var g = Graphics.FromImage(bmp);
            DrawSample(g, wm, settings, i * 3);   // имитируем панорамирование
        }
        sw.Stop();

        double perFrame = sw.Elapsed.TotalMilliseconds / frames;
        Console.WriteLine($"frame avg = {perFrame:0.00} ms  (~{(perFrame > 0 ? 1000 / perFrame : 0):0} fps)");
        Console.WriteLine(perFrame <= 16.7 ? "BENCH OK" : "BENCH SLOW");
        return perFrame <= 16.7 ? 0 : 1;
    }

    /// Условная отрисовка «как на холсте»: сетка, тени, плашки и подписи окон.
    private static void DrawSample(Graphics g, WindowManager wm, CanvasSettings settings, int pan)
    {
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using var bg = new SolidBrush(Color.FromArgb(20, 20, 25));
        g.FillRectangle(bg, 0, 0, 1600, 1200);

        using var pen = new Pen(Color.FromArgb(30, 100, 100, 120));
        for (int x = -pan % 100; x < 1600; x += 100) g.DrawLine(pen, x, 0, x, 1200);
        for (int y = 0; y < 1200; y += 100) g.DrawLine(pen, 0, y, 1600, y);

        using var shadow = new CachedShadowRenderer();
        int i = 0;
        foreach (var e in wm.GetEntries())
        {
            var r = new Rectangle(80 + (i % 4) * 360 + pan % 120, 80 + (i / 4) * 240, 300, 190);
            shadow.DrawShadow(g, r, 10, 14, 120);
            shadow.DrawPanel(g, r, 10, Color.FromArgb(230, 32, 32, 40), Color.FromArgb(70, 255, 255, 255));
            using var tb = new SolidBrush(Color.White);
            g.DrawString(e.Title, SystemFonts.DefaultFont, tb, new RectangleF(r.X + 12, r.Y + 10, r.Width - 24, 20));
            i++;
        }
    }

    public static int RunDialogs()
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        int failed = 0;
        var results = new List<string>();

        void Check(string name, Func<Form> create)
        {
            Form? form = null;
            try
            {
                form = create();
                form.CreateControl();
                using (var bmp = new Bitmap(Math.Max(1, form.Width), Math.Max(1, form.Height)))
                using (var g = Graphics.FromImage(bmp))
                    form.DrawToBitmap(bmp, new Rectangle(0, 0, form.Width, form.Height));

                results.Add("OK    " + name);
            }
            catch (Exception ex)
            {
                failed++;
                results.Add("FAIL  " + name + "  →  " + ex.GetType().Name + ": " + ex.Message
                            + "  @ " + (ex.StackTrace ?? "").Split('\n').FirstOrDefault()?.Trim());
            }
            finally
            {
                form?.Dispose();
            }
        }

        AppPaths.Init();
        var settings = CanvasSettings.Load();

        Check("SettingsForm", () => new SettingsForm(settings));
        Check("CommandPaletteForm", () => new CommandPaletteForm(new List<PaletteCommand>
        {
            new("Открыть настройки", "General", () => { }),
            new("Свернуть окно", "Window", () => { }),
            new("Палитра", "Search", () => { })
        }));
        Check("WidgetEditForm", () => new WidgetEditForm(new WidgetData()));
        Check("ZoneEditForm", () => new ZoneEditForm(new WorkspaceZone()));
        Check("ModernColorDialog", () => new ModernColorDialog());
        Check("MessageDialog(Info)", () => new MessageDialog(DialogService.Kind.Info, "Заголовок", "Текст сообщения.", "ОК", null));
        Check("MessageDialog(Confirm)", () => new MessageDialog(DialogService.Kind.Warning, "Вопрос", "Продолжить?", "Да", "Нет"));
        Check("MessageDialog(Error)", () => new MessageDialog(DialogService.Kind.Error, "Ошибка", new string('X', 400), "ОК", null));

        // CSS-темы сообщества: проверяем, что встроенный пример разбирается и значения реально применяются.
        try
        {
            var v = CssTheme.Parse(CssTheme.Example);
            bool ok = v.Loaded
                      && v.Accent.ToArgb() == Color.FromArgb(255, 96, 205, 255).ToArgb()
                      && v.Radius == 7 && v.PlateRadius == 12;
            results.Add(ok ? "OK    CssTheme(example)" : $"FAIL  CssTheme(example) accent={v.Accent} r={v.Radius}/{v.PlateRadius} loaded={v.Loaded}");
            if (!ok) failed++;
        }
        catch (Exception ex)
        {
            failed++;
            results.Add("FAIL  CssTheme(example) → " + ex.Message);
        }

        foreach (var mod in ModCatalog.All.Take(1))
        {
            var id = mod.Id;
            Check("ModEditorForm(" + id + ")", () => new ModEditorForm(id));
        }

        foreach (var line in results) Console.WriteLine(line);
        Console.WriteLine(failed == 0 ? "SELFTEST PASSED" : "SELFTEST FAILED: " + failed);
        return failed == 0 ? 0 : 1;
    }
}
