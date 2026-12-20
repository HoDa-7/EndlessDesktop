using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace EndlessDesktop;

/// Самопроверка интерфейса без участия пользователя.
/// Запуск: EndlessDesktop.exe --selftest-dialogs
/// Каждый диалог создаётся и размещается на экране, но не показывается; ошибки конструкторов
/// (раньше из-за них не открывались Настройки) печатаются и дают ненулевой код возврата.
internal static class SelfTest
{
    /// Консоль Windows по умолчанию в OEM-кодировке — кириллица в отчётах превращалась в «кракозябры».
    private static void EnsureUtf8Console()
    {
        try { Console.OutputEncoding = System.Text.Encoding.UTF8; } catch { }
    }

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
        EnsureUtf8Console();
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
        Check("FolderPickerDialog", () => new FolderPickerDialog(null, null));
        Check("TextInputDialog", () => new TextInputDialog(null, "Заголовок", "ОК", ""));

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

        // Переключение вкладок Настроек: каждый таб щёлкается RoundButton'ом, как мышью (реальный
        // путь Click -> ShowSection(Tag)). Форма реально показывается (消息-петля, событие Shown,
        // fade-анимация). Вотчдог роняет процесс, если UI-поток завис > 8с.
        {
            var form = new SettingsForm(CanvasSettings.Load());
            var nav = new List<RoundButton>();
            void Collect(Control c)
            {
                foreach (Control ch in c.Controls)
                {
                    if (ch is RoundButton rb && rb.Tag is string) nav.Add(rb);
                    Collect(ch);
                }
            }
            Collect(form);

            var watchdog = new System.Threading.Timer(_ =>
            {
                Console.WriteLine("TAB-HANG watchdog fired (UI thread stuck > 8s)");
                Environment.Exit(2);
            }, null, 8000, System.Threading.Timeout.Infinite);

            try
            {
                form.Show();
                Application.DoEvents();
                if (nav.Count == 0)
                    throw new Exception("nav buttons not found");

                foreach (var b in nav)
                {
                    var key = (string)b.Tag!;
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    // Реальный путь: щелчок по кнопке -> ShowSection((string)Tag).
                    typeof(Control).GetMethod("OnClick", System.Reflection.BindingFlags.Instance
                        | System.Reflection.BindingFlags.NonPublic)?.Invoke(b, new object[] { EventArgs.Empty });
                    // Прокручиваем петлю, чтобы фоновые задачи (ScanAsync) успели отработать.
                    for (int i = 0; i < 20; i++) Application.DoEvents();
                    sw.Stop();
                    Console.WriteLine($"  tab '{key}' switched in {sw.ElapsedMilliseconds} ms");
                }
                results.Add("OK    SettingsForm tab switching");
            }
            catch (Exception ex)
            {
                failed++;
                results.Add("FAIL  SettingsForm tab switching  →  " + ex.GetType().Name + ": " + ex.Message);
            }
            finally
            {
                watchdog.Dispose();
                try { form.Close(); } catch { }
                form.Dispose();
            }
        }

        foreach (var line in results) Console.WriteLine(line);
        Console.WriteLine(failed == 0 ? "SELFTEST PASSED" : "SELFTEST FAILED: " + failed);
        return failed == 0 ? 0 : 1;
    }

    /// Запуск: EndlessDesktop.exe --screenshots [папка]
    /// Скриншоты вкладок Настроек в PNG (по умолчанию docs/screenshots/). Реальный путь:
    /// Show() -> событие Load -> ShowSection, щелчок RoundButton'ом (OnClick -> Tag -> ShowSection),
    /// как мышью. Форма показывается на секунду (реальная видимость), затем снимок DrawToBitmap.
    public static int RunSettingsShots(string? dirArg = null)
    {
        EnsureUtf8Console();
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        string outDir = dirArg ?? Path.Combine(AppPaths.Root, "docs", "screenshots");
        Directory.CreateDirectory(outDir);

        // Текущая тема пользователя: как у живого приложения, а не дефолт из кода.
        Lang.SetLanguage("ru");

        var settings = CanvasSettings.Load();
        int failed = 0;

        var form = new SettingsForm(settings);
        var nav = new List<RoundButton>();
        void Collect(Control c)
        {
            foreach (Control ch in c.Controls)
            {
                if (ch is RoundButton rb && rb.Tag is string) nav.Add(rb);
                Collect(ch);
            }
        }
        Collect(form);
        if (nav.Count == 0)
        {
            Console.WriteLine("FAIL nav buttons not found");
            return 1;
        }

        try
        {
            form.Show();
            Application.DoEvents();

            foreach (var b in nav)
            {
                var key = (string)b.Tag!;
                // Реальный путь: щелчок -> OnClick -> ShowSection((string)Tag).
                typeof(Control).GetMethod("OnClick", System.Reflection.BindingFlags.Instance
                    | System.Reflection.BindingFlags.NonPublic)?.Invoke(b, new object[] { EventArgs.Empty });
                // Прокручиваем петлю: fade-in, DoEvents, отложенные задачи.
                for (int i = 0; i < 30; i++) Application.DoEvents();
                Thread.Sleep(450);
                for (int i = 0; i < 10; i++) Application.DoEvents();

                string path = Path.Combine(outDir, "settings-" + key + ".png");
                using (var bmp = new Bitmap(Math.Max(1, form.Width), Math.Max(1, form.Height)))
                using (var g = Graphics.FromImage(bmp))
                {
                    form.DrawToBitmap(bmp, new Rectangle(0, 0, form.Width, form.Height));
                    bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
                }
                var fi = new FileInfo(path);
                Console.WriteLine((fi.Length > 0 ? "OK  " : "FAIL") + " " + path + " (" + fi.Length + " bytes)");
                if (fi.Length == 0) failed++;
            }
        }
        catch (Exception ex)
        {
            failed++;
            Console.WriteLine("FAIL screenshots -> " + ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try { form.Close(); } catch { }
            form.Dispose();
        }

        Console.WriteLine(failed == 0 ? "SHOTS OK: " + outDir : "SHOTS FAILED: " + failed);
        return failed == 0 ? 0 : 1;
    }

    /// Этап 2: инварианты и отсутствие искусственных лимитов.
    /// Проверяется без окон: только модель раскладки, масштаба и размеров.
    public static int RunInvariants()
    {
        EnsureUtf8Console();
        int failed = 0;
        void Check(string name, bool ok, string? detail = null)
        {
            if (!ok) failed++;
            Console.WriteLine((ok ? "OK    " : "FAIL  ") + name + (ok || detail == null ? "" : "  →  " + detail));
        }

        // Зум: никаких верхних/нижних пределов, кроме защиты от 0/NaN/Infinity.
        Check("zoom: huge value is not clamped", UiConstants.SafeZoom(500f) == 500f);
        Check("zoom: 0 becomes positive", UiConstants.SafeZoom(0f) > 0f);
        Check("zoom: NaN becomes safe", !float.IsNaN(UiConstants.SafeZoom(float.NaN)));
        Check("zoom: +Infinity becomes safe", !float.IsInfinity(UiConstants.SafeZoom(float.PositiveInfinity)));
        Check("zoom: negative becomes positive", UiConstants.SafeZoom(-3f) > 0f);
        Check("zoom: divisor is never zero", UiConstants.ZoomDivisor(0f) > 0f);

        // Раскладка: несколько окон с ОДИНАКОВЫМ ClassName|Title сохраняются отдельно,
        // и общее число записей не ограничено (раньше история обрезалась на 200).
        var live = new List<WindowManager.SavedWindow>();
        for (int i = 0; i < 600; i++)
            live.Add(new WindowManager.SavedWindow
            {
                Id = "hwnd:" + (0x1000 + i).ToString("X"),
                Uuid = "CabinetWClass|Downloads#0",
                Title = "Downloads", ClassName = "CabinetWClass",
                X = i * 10, Y = i * 5, W = 300, H = 200, Index = 0, Opacity = 255
            });
        var merged = WindowManager.MergeLayout(live, new List<WindowManager.SavedWindow>());
        Check("layout: all 600 same-title windows kept (no 200 cap)", merged.Count == 600, "count=" + merged.Count);
        Check("layout: keys are unique per HWND", merged.Select(w => w.Id).Distinct().Count() == 600);
        Check("layout: separate windows do not share a key",
            merged.Count(w => w.Title == "Downloads") == 600);

        // История закрытых окон добавляется, но не перетирает живые записи с тем же ключом.
        var history = new List<WindowManager.SavedWindow>
        {
            new() { Id = "hwnd:1000", Title = "Downloads", ClassName = "CabinetWClass", X = -1 },
            new() { Id = "hwnd:DEAD", Title = "Closed", ClassName = "CabinetWClass", X = -2 }
        };
        var merged2 = WindowManager.MergeLayout(live, history);
        Check("layout: live record wins over stale history",
            merged2.Count == 601 && merged2.First(w => w.Id == "hwnd:1000").X == 0);
        Check("layout: closed window position is remembered", merged2.Any(w => w.Id == "hwnd:DEAD"));

        // Настройки: размеры окон/виджетов не «схлопываются» искусственными минимумами.
        var s = new CanvasSettings();
        s.Widgets.Add(new WidgetData { W = 1f, H = 1f });
        s.Zoom = 250f;
        var clone = s.Clone();
        Check("settings: zoom 250 is not clamped", Math.Abs(clone.Zoom - 250f) < 0.01f, "zoom=" + clone.Zoom);
        Check("settings: 1x1 widget stays > 0", clone.Widgets.Count == 1 && clone.Widgets[0].W > 0f);

        Console.WriteLine(failed == 0 ? "INVARIANTS PASSED" : "INVARIANTS FAILED: " + failed);
        return failed == 0 ? 0 : 1;
    }

    /// Этап 3: парсер CSS, вычисление значений, валидатор, контраст.
    public static int RunCss()
    {
        EnsureUtf8Console();
        int failed = 0;
        void Check(string name, bool ok, string? detail = null)
        {
            if (!ok) failed++;
            Console.WriteLine((ok ? "OK    " : "FAIL  ") + name + (ok || detail == null ? "" : "  ->  " + detail));
        }

        // Синтаксис: ошибки с позицией файл:строка:колонка.
        var broken = EndlessDesktop.Css.CssParser.Parse(":root { --accent: #fff; \n .x { color: red; }", "broken.css");
        Check("css: unbalanced braces produce an error", broken.Diagnostics.Any(d => d.Severity == EndlessDesktop.Css.CssSeverity.Error));
        Check("css: diagnostics carry file:line:col",
            broken.Diagnostics.All(d => d.Position.Line > 0 && d.Position.Column > 0 && d.Position.File == "broken.css"));

        var bad = EndlessDesktop.Css.CssParser.Parse(":root { --accent #fff; }", "pos.css");
        var err = bad.Diagnostics.FirstOrDefault(d => d.Severity == EndlessDesktop.Css.CssSeverity.Error);
        Check("css: missing colon reported with position", err != null && err.Position.Line == 1, err?.ToString() ?? "no error");

        // Каскад var() с fallback и защитой от циклов.
        var vars = new Dictionary<string, string>
        {
            ["accent"] = "#60cdff",
            ["alias"] = "var(--accent)",
            ["loopA"] = "var(--loopB)",
            ["loopB"] = "var(--loopA)"
        };
        var diag = new List<EndlessDesktop.Css.CssDiagnostic>();
        var resolver = new EndlessDesktop.Css.CssValueResolver(vars, diag, new EndlessDesktop.Css.CssPosition("t.css", 1, 1));
        Check("css: var() falls back when undefined", resolver.SubstituteVars("var(--missing, #123456)") == "#123456");
        Check("css: var() resolves an alias", resolver.SubstituteVars("var(--alias)") == "#60cdff");
        Check("css: var() cycles are broken", resolver.SubstituteVars("var(--loopA, blue)") is "blue" or "");
        Check("css: var() cycle yields a warning", diag.Any(d => d.Message.Contains("иклическ", StringComparison.Ordinal)));

        // Функции значений.
        bool Color(string expr, System.Drawing.Color expected)
            => resolver.TryColor(expr, out var got) && got.ToArgb() == expected.ToArgb();

        bool hslOk = resolver.TryColor("hsl(199 100% 69%)", out var hslColor);
        Check("css: hsl() parses to a cyan accent",
            hslOk && hslColor.B > 200 && hslColor.G > 120 && hslColor.R < 140, hslColor.ToString());
        Check("css: calc() evaluates", resolver.TryNumber("calc(4px * 3 + 2px)", out double n3) && Math.Abs(n3 - 14) < 0.001, "n=" + n3);
        Check("css: color-mix() blends", Color("color-mix(in srgb, #000000, #ffffff 50%)",
            System.Drawing.Color.FromArgb(255, 128, 128, 128)));
        Check("css: lighten() works", resolver.TryColor("lighten(#000000, 50%)", out var light) && light.R > 120, light.ToString());
        Check("css: darken() works", resolver.TryColor("darken(#ffffff, 50%)", out var dark) && dark.R < 130, dark.ToString());
        int diagBefore = diag.Count;
        bool nonsenseParsed = resolver.TryColor("nonsense(1)", out _);
        Check("css: unsupported value warns instead of silence",
            !nonsenseParsed && diag.Skip(diagBefore).Any(d => d.Message.Contains("Не удалось разобрать", StringComparison.Ordinal)),
            "parsed=" + nonsenseParsed + " diag=" + diag.Count);

        // Валидатор: устаревшие и неизвестные токены + контраст.
        var theme = new EndlessDesktop.Css.CssCompiledTheme { Source = "lint.css" };
        theme.Variables["panel"] = "#111111";
        theme.Variables["totally-unknown"] = "#222222";
        theme.Variables["text"] = "#101010";
        theme.Variables["bg"] = "#111111";
        var lint = EndlessDesktop.Css.CssValidator.Validate(theme);
        Check("css: deprecated token is reported",
            lint.Any(d => d.Message.Contains("Устаревший токен --panel", StringComparison.Ordinal)));
        Check("css: unknown token is reported",
            lint.Any(d => d.Message.Contains("Неизвестный токен --totally-unknown", StringComparison.Ordinal)));
        Check("css: low contrast is reported",
            lint.Any(d => d.Message.Contains("Низкий контраст", StringComparison.Ordinal)));

        double goodRatio = EndlessDesktop.Css.CssValidator.ContrastRatio(
            System.Drawing.Color.FromArgb(255, 255, 255, 255), System.Drawing.Color.FromArgb(0, 0, 0));
        Check("css: white on black contrast is 21:1", Math.Abs(goodRatio - 21) < 0.1, "ratio=" + goodRatio);

        // Метаданные темы и @import/extends.
        var meta = EndlessDesktop.Css.CssParser.Parse(
            "/* @theme { \"name\": \"Neon\", \"extends\": \"base\" } */\n:root { --accent: #ff00ff; }", "meta.css");
        var parsed = EndlessDesktop.Css.CssThemeMetadata.Parse(meta.ThemeMetadata, new List<EndlessDesktop.Css.CssDiagnostic>(),
            new EndlessDesktop.Css.CssPosition("meta.css", 1, 1));
        Check("css: @theme metadata is read", parsed.Name == "Neon" && parsed.Extends == "base", parsed.Name + "/" + parsed.Extends);

        // Медиазапросы.
        var mediaSheet = EndlessDesktop.Css.CssParser.Parse(
            "@media (prefers-reduced-motion) { .window { transition: none; } }", "media.css");
        Check("css: @media block parsed",
            mediaSheet.Rules.Count == 1 && mediaSheet.Rules[0].Media != null
            && mediaSheet.Rules[0].Media!.Features.Any(f => f.Name == "prefers-reduced-motion"));

        // Кейфреймы и селекторы состояний.
        var kf = EndlessDesktop.Css.CssParser.Parse(
            "@keyframes pulse { from { opacity: 0; } to { opacity: 1; } }", "kf.css");
        Check("css: @keyframes parsed", kf.Keyframes.Count == 1 && kf.Keyframes[0].Frames.Count == 2);

        var selSheet = EndlessDesktop.Css.CssParser.Parse(
            ".window:hover, #id[data-state=active]::before { color: #fff; }", "sel.css");
        var sel = selSheet.Rules.FirstOrDefault()?.Selectors.Selectors;
        Check("css: state/id/attr/pseudo-element selectors parsed",
            sel != null && sel.Count == 2
            && sel[0].PseudoClasses.Any(p => p.Name == "hover")
            && sel[1].Ids.Contains("id") && sel[1].Attributes.Count == 1 && sel[1].PseudoElements.Contains("before"));

        Console.WriteLine(failed == 0 ? "CSS PASSED" : "CSS FAILED: " + failed);
        return failed == 0 ? 0 : 1;
    }

    /// Этап 3: загрузка темы из файла, @import, extends, live-reload и очистка watcher'а.
    public static int RunThemeFiles()
    {
        EnsureUtf8Console();
        int failed = 0;
        void Check(string name, bool ok, string? detail = null)
        {
            if (!ok) failed++;
            Console.WriteLine((ok ? "OK    " : "FAIL  ") + name + (ok || detail == null ? "" : "  ->  " + detail));
        }

        string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ed-theme-" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(dir);
        try
        {
            string baseFile = System.IO.Path.Combine(dir, "base.css");
            string childFile = System.IO.Path.Combine(dir, "child.css");
            string importFile = System.IO.Path.Combine(dir, "imported.css");

            System.IO.File.WriteAllText(baseFile, ":root { --accent: #112233; --radius: 4px; }");
            System.IO.File.WriteAllText(importFile, ":root { --card: #445566; }");
            System.IO.File.WriteAllText(childFile, """
                /* @theme { "name": "Child", "extends": "base" } */
                @import "imported.css";
                :root { --accent: var(--accent, #60cdff); }
                """);

            var loader = new EndlessDesktop.Css.CssThemeLoader();
            var theme = new EndlessDesktop.Css.CssCompiledTheme { Source = childFile };
            var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { System.IO.Path.GetFullPath(childFile) };
            loader.LoadFileForTest(childFile, theme, visited, 0);
            theme.Loaded = !theme.HasErrors;

            Check("theme: extends loads parent variables", theme.Variables.TryGetValue("radius", out var r) && r == "4px", "radius=" + (theme.Variables.TryGetValue("radius", out var rr) ? rr : "none"));
            Check("theme: @import loads imported variables", theme.Variables.TryGetValue("card", out var card) && card == "#445566", "card=" + (theme.Variables.TryGetValue("card", out var cc) ? cc : "none"));
            Check("theme: @theme metadata name parsed", theme.Metadata.Name == "Child", theme.Metadata.Name);
            Check("theme: no errors for a valid theme", !theme.HasErrors, EndlessDesktop.Css.CssValidator.Format(theme.Diagnostics));

            // Циклический @import не должен вешать загрузку.
            string loopA = System.IO.Path.Combine(dir, "loopA.css");
            string loopB = System.IO.Path.Combine(dir, "loopB.css");
            System.IO.File.WriteAllText(loopA, "@import \"loopB.css\";\n:root { --text: #ffffff; }");
            System.IO.File.WriteAllText(loopB, "@import \"loopA.css\";\n:root { --bg: #000000; }");
            var loopTheme = new EndlessDesktop.Css.CssCompiledTheme { Source = loopA };
            var loopVisited = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { System.IO.Path.GetFullPath(loopA) };
            loader.LoadFileForTest(loopA, loopTheme, loopVisited, 0);
            Check("theme: circular @import terminates",
                loopTheme.Variables.ContainsKey("text") && loopTheme.Variables.ContainsKey("bg"));
            Check("theme: circular @import warns",
                loopTheme.Diagnostics.Any(d => d.Message.Contains("иклическ", StringComparison.Ordinal) || d.Severity == EndlessDesktop.Css.CssSeverity.Warning));

            // Live-reload: watcher реагирует на изменение файла и корректно освобождается.
            using var watcher = new EndlessDesktop.Css.CssThemeWatcher(60);
            var changed = new System.Threading.ManualResetEventSlim(false);
            watcher.WatchCustom(dir, childFile);
            watcher.ThemeChanged += _ => changed.Set();

            System.IO.File.AppendAllText(childFile, "\n:root { --text: #abcdef; }");
            bool fired = changed.Wait(TimeSpan.FromSeconds(5));
            Check("theme: live-reload fires on file change", fired);

            watcher.Dispose();
            bool afterDispose = false;
            try
            {
                watcher.ThemeChanged += _ => afterDispose = true;
                System.IO.File.AppendAllText(childFile, "\n:root { --text: #123456; }");
                System.Threading.Thread.Sleep(400);
                Check("theme: watcher stops after Dispose", !afterDispose);
            }
            catch (Exception ex) { Check("theme: watcher stops after Dispose", false, ex.Message); }
        }
        finally
        {
            try { System.IO.Directory.Delete(dir, true); } catch { }
        }

        Console.WriteLine(failed == 0 ? "THEME FILES PASSED" : "THEME FILES FAILED: " + failed);
        return failed == 0 ? 0 : 1;
    }

    /// Этап 4: каскад селекторов, состояния, :nth-child, псевдоэлементы, @media, transition/transform.
    public static int RunSelectors()
    {
        EnsureUtf8Console();
        int failed = 0;
        void Check(string name, bool ok, string? detail = null)
        {
            if (!ok) failed++;
            Console.WriteLine((ok ? "OK    " : "FAIL  ") + name + (ok || detail == null ? "" : "  ->  " + detail));
        }

        var theme = new EndlessDesktop.Css.CssCompiledTheme { Source = "selftest.css" };
        new EndlessDesktop.Css.CssThemeLoader().LoadText(CssTheme.Example, "selftest.css", theme);
        var engine = new EndlessDesktop.Css.CssStyleEngine(theme,
            new EndlessDesktop.Css.CssMediaContext { PrefersDark = true, Width = 1920, Height = 1080 });

        // Базовый класс.
        var button = new EndlessDesktop.Css.CssElement("button").With("window-plate", "open");
        var style = engine.Compute(button);
        Check("dom: class selector applies", style["background"] != null, "background=" + style["background"]);

        // :hover меняет значение, без hover — нет.
        var hoverTheme = new EndlessDesktop.Css.CssCompiledTheme { Source = "hover.css" };
        new EndlessDesktop.Css.CssThemeLoader().LoadText(
            ".window:hover { background: #ff0000; } .window { background: #0000ff; }", "hover.css", hoverTheme);
        var hoverEngine = new EndlessDesktop.Css.CssStyleEngine(hoverTheme);
        var plain = new EndlessDesktop.Css.CssElement("div").With("window");
        Check("dom: base rule applies without state", hoverEngine.Compute(plain)["background"] == "#0000ff");
        var hovering = new EndlessDesktop.Css.CssElement("div").With("window").WithState(EndlessDesktop.Css.CssState.Hover);
        Check("dom: :hover overrides base", hoverEngine.Compute(hovering)["background"] == "#ff0000",
            "got " + hoverEngine.Compute(hovering)["background"]);

        // Специфичность: id важнее класса, !important важнее всего.
        var specTheme = new EndlessDesktop.Css.CssCompiledTheme { Source = "spec.css" };
        new EndlessDesktop.Css.CssThemeLoader().LoadText(
            ".a { color: #111111; } #b { color: #222222; } .a { color: #333333 !important; }", "spec.css", specTheme);
        var specEngine = new EndlessDesktop.Css.CssStyleEngine(specTheme);
        var specEl = new EndlessDesktop.Css.CssElement("div", "b").With("a");
        Check("dom: !important wins over id", specEngine.Compute(specEl)["color"] == "#333333",
            "got " + specEngine.Compute(specEl)["color"]);

        // Атрибуты.
        var attrTheme = new EndlessDesktop.Css.CssCompiledTheme { Source = "attr.css" };
        new EndlessDesktop.Css.CssThemeLoader().LoadText(
            "[data-state=\"minimized\"] { opacity: 0; } [data-window-id^=\"hwnd\"] { border: 1px; }", "attr.css", attrTheme);
        var attrEngine = new EndlessDesktop.Css.CssStyleEngine(attrTheme);
        var minimized = new EndlessDesktop.Css.CssElement("section", null).With("window")
            .Attr("data-state", "minimized").Attr("data-window-id", "hwnd:1A");
        var minimizedStyle = attrEngine.Compute(minimized);
        Check("dom: [attr=value] applies", minimizedStyle["opacity"] == "0");
        Check("dom: [attr^=value] applies", minimizedStyle["border"] == "1px");

        // :nth-child.
        Check("dom: nth-child(2n+1) matches 1", EndlessDesktop.Css.CssStyleEngine.MatchesNth(1, "2n+1"));
        Check("dom: nth-child(2n+1) skips 2", !EndlessDesktop.Css.CssStyleEngine.MatchesNth(2, "2n+1"));
        Check("dom: nth-child(odd) matches 3", EndlessDesktop.Css.CssStyleEngine.MatchesNth(3, "odd"));
        Check("dom: nth-child(3) matches only 3", EndlessDesktop.Css.CssStyleEngine.MatchesNth(3, "3")
                                                  && !EndlessDesktop.Css.CssStyleEngine.MatchesNth(4, "3"));

        // Структурные псевдоклассы end-to-end: движок сопоставляет :first-child/:last-child по
        // SiblingIndex/SiblingCount элемента; при неизвестных соседях (0) — не срабатывает.
        var structTheme = new EndlessDesktop.Css.CssCompiledTheme { Source = "struct.css" };
        new EndlessDesktop.Css.CssThemeLoader().LoadText("""
            .item:first-child { font-weight: bold; }
            .item:last-child { opacity: 0.5; }
            .item:nth-child(2n) { background: #ff0000; }
            """, "struct.css", structTheme);
        var structEngine = new EndlessDesktop.Css.CssStyleEngine(structTheme);

        var first = new EndlessDesktop.Css.CssElement("div").With("item"); first.SiblingIndex = 1; first.SiblingCount = 3;
        var second = new EndlessDesktop.Css.CssElement("div").With("item"); second.SiblingIndex = 2; second.SiblingCount = 3;
        var last = new EndlessDesktop.Css.CssElement("div").With("item"); last.SiblingIndex = 3; last.SiblingCount = 3;

        Check("dom: :first-child matches first sibling", structEngine.Compute(first)["font-weight"] == "bold",
            "got " + structEngine.Compute(first)["font-weight"]);
        Check("dom: :first-child skips others", structEngine.Compute(second)["font-weight"] == null);
        Check("dom: :nth-child(2n) matches even sibling", structEngine.Compute(second)["background"] == "#ff0000",
            "got " + structEngine.Compute(second)["background"]);
        Check("dom: :last-child matches last sibling", structEngine.Compute(last)["opacity"] == "0.5",
            "got " + structEngine.Compute(last)["opacity"]);
        Check("dom: :last-child skips non-last", structEngine.Compute(second)["opacity"] == null);

        var unknown = new EndlessDesktop.Css.CssElement("div").With("item");
        Check("dom: structural pseudo-classes do not fire on unknown neighbors",
            structEngine.Compute(unknown)["font-weight"] == null && structEngine.Compute(unknown)["opacity"] == null);

        // Линтер комбинаторов: .card .title -> предупреждение, применён самый правый селектор.
        var combDiags = new List<EndlessDesktop.Css.CssDiagnostic>();
        var combSel = EndlessDesktop.Css.CssSelectorParser.ParseList(".card .title, .panel > .row",
            new EndlessDesktop.Css.CssPosition("lint.css", 1, 1), combDiags);
        Check("css: combinator warns instead of silently matching",
            combDiags.Count == 2 && combDiags.All(d => d.Severity == EndlessDesktop.Css.CssSeverity.Warning
                && d.Message.Contains("комбинатор", StringComparison.Ordinal)),
            "diags=" + combDiags.Count);
        Check("css: rightmost compound is applied for combinators",
            combSel.Count == 2 && combSel[0].Classes.Contains("title") && combSel[1].Classes.Contains("row"),
            string.Join(",", combSel.Select(s => string.Join("+", s.Classes))));

        // :checked / :disabled / :focus-visible.
        var stateTheme = new EndlessDesktop.Css.CssCompiledTheme { Source = "state.css" };
        new EndlessDesktop.Css.CssThemeLoader().LoadText(
            ".checkbox:checked { background: #00ff00; } .button:disabled { opacity: 0.4; } " +
            ".text-input:focus-visible { outline-color: #ffff00; } .text-input:focus { border-color: #00ffff; }",
            "state.css", stateTheme);
        var stateEngine = new EndlessDesktop.Css.CssStyleEngine(stateTheme);

        var checkedBox = new EndlessDesktop.Css.CssElement("input").With("checkbox").WithState(EndlessDesktop.Css.CssState.Checked);
        Check("dom: :checked applies", stateEngine.Compute(checkedBox)["background"] == "#00ff00");
        var disabledBtn = new EndlessDesktop.Css.CssElement("button").With("button").WithState(EndlessDesktop.Css.CssState.Disabled);
        Check("dom: :disabled applies", stateEngine.Compute(disabledBtn)["opacity"] == "0.4");

        var keyboardFocus = new EndlessDesktop.Css.CssElement("input").With("text-input")
            .WithState(EndlessDesktop.Css.CssState.Focus | EndlessDesktop.Css.CssState.FocusVisible);
        var keyboardStyle = stateEngine.Compute(keyboardFocus);
        Check("dom: focus-visible applies on keyboard focus",
            keyboardStyle["outline-color"] == "#ffff00" && keyboardStyle["border-color"] == "#00ffff");

        var mouseFocus = new EndlessDesktop.Css.CssElement("input").With("text-input")
            .WithState(EndlessDesktop.Css.CssState.Focus);
        var mouseStyle = stateEngine.Compute(mouseFocus);
        Check("dom: focus-visible is NOT set by mouse focus",
            mouseStyle["outline-color"] == null && mouseStyle["border-color"] == "#00ffff");

        // Псевдоэлементы.
        var pseudoTheme = new EndlessDesktop.Css.CssCompiledTheme { Source = "pseudo.css" };
        new EndlessDesktop.Css.CssThemeLoader().LoadText(
            ".badge::before { content: '*'; } .badge { color: #ffffff; }", "pseudo.css", pseudoTheme);
        var pseudoEngine = new EndlessDesktop.Css.CssStyleEngine(pseudoTheme);
        var badge = new EndlessDesktop.Css.CssElement("span").With("badge");
        var beforeContent = pseudoEngine.Compute(badge, "before")["content"];
        Check("dom: ::before computes separately from the element",
            pseudoEngine.Compute(badge)["content"] == null
            && beforeContent is not null && beforeContent.Contains('*'),
            "before=" + (beforeContent ?? "null"));

        // @media: prefers-reduced-motion и min-width.
        var mediaTheme = new EndlessDesktop.Css.CssCompiledTheme { Source = "media.css" };
        new EndlessDesktop.Css.CssThemeLoader().LoadText("""
            .window { transition: background 160ms ease; }
            @media (prefers-reduced-motion) { .window { transition: none; } }
            @media (min-width: 900px) { .window { border-width: 2px; } }
            """, "media.css", mediaTheme);

        var normalEngine = new EndlessDesktop.Css.CssStyleEngine(mediaTheme,
            new EndlessDesktop.Css.CssMediaContext { PrefersReducedMotion = false, Width = 1200 });
        var reducedEngine = new EndlessDesktop.Css.CssStyleEngine(mediaTheme,
            new EndlessDesktop.Css.CssMediaContext { PrefersReducedMotion = true, Width = 600 });

        var win = new EndlessDesktop.Css.CssElement("div").With("window");
        Check("media: min-width applies when wide", normalEngine.Compute(win)["border-width"] == "2px");
        Check("media: min-width skipped when narrow", reducedEngine.Compute(win)["border-width"] == null);
        Check("media: prefers-reduced-motion disables transition",
            reducedEngine.Compute(win)["transition"] == "none");

        // transition / transform / filter.
        var transitions = EndlessDesktop.Css.CssAnimationParser.ParseTransition("background 160ms ease, radius 0.2s linear");
        Check("anim: transition parsed", transitions.Count == 2 && transitions[0].DurationMs == 160 && transitions[1].DurationMs == 200,
            "count=" + transitions.Count);
        var (tx, ty, scale, rot) = EndlessDesktop.Css.CssAnimationParser.ParseTransform("translate(4px, 2px) scale(1.05) rotate(2deg)");
        Check("anim: transform parsed", tx == 4 && ty == 2 && Math.Abs(scale - 1.05f) < 0.001 && rot == 2,
            $"{tx},{ty},{scale},{rot}");
        var filters = EndlessDesktop.Css.CssAnimationParser.ParseFilter("blur(4px) brightness(1.1) drop-shadow(2px 2px red)", out var unsupported);
        Check("anim: filter parsed", filters.TryGetValue("blur", out var blur) && blur == 4 && filters.ContainsKey("brightness"));
        Check("anim: unsupported filter is reported, not ignored", unsupported.Contains("drop-shadow"));

        // Кривая ускорения.
        var easing = EndlessDesktop.Css.CssEasing.Parse("ease-in-out");
        Check("anim: easing endpoints", Math.Abs(easing.Evaluate(0)) < 0.01f && Math.Abs(easing.Evaluate(1) - 1) < 0.01f);
        var bezier = EndlessDesktop.Css.CssEasing.Parse("cubic-bezier(0.4, 0, 0.2, 1)");
        float mid = bezier.Evaluate(0.5f);
        Check("anim: cubic-bezier monotonic in the middle", mid > 0.2f && mid < 0.9f, "mid=" + mid);

        // DOM-карта: классы для документации не пустые и не дублируются.
        Check("dom: class table is documented", EndlessDesktop.Css.CssDom.Table.Count >= 20);
        Check("dom: class names are unique",
            EndlessDesktop.Css.CssDom.Table.Select(t => t.Class).Distinct().Count() == EndlessDesktop.Css.CssDom.Table.Count);
        Check("dom: attributes table is documented", EndlessDesktop.Css.CssDom.Attributes.Count >= 4);

        Console.WriteLine(failed == 0 ? "SELECTORS PASSED" : "SELECTORS FAILED: " + failed);
        return failed == 0 ? 0 : 1;
    }

    /// Этап 5: полный набор токенов присутствует, читается и попадает в Sx.
    public static int RunTokens()
    {
        EnsureUtf8Console();
        int failed = 0;
        void Check(string name, bool ok, string? detail = null)
        {
            if (!ok) failed++;
            Console.WriteLine((ok ? "OK    " : "FAIL  ") + name + (ok || detail == null ? "" : "  ->  " + detail));
        }

        // Обязательный набор токенов из постановки задачи.
        string[] required =
        {
            "accent-text", "accent-hover", "accent-active", "focus-ring", "link",
            "selection-bg", "selection-text", "disabled", "disabled-opacity",
            "success", "warning", "error", "info", "window-border-color", "divider",
            "shadow-color", "shadow-blur", "backdrop-blur", "scrollbar-bg",
            "scrollbar-thumb", "scrollbar-thumb-hover", "tooltip-bg", "tooltip-text",
            "badge-bg", "badge-text", "progress-bg", "progress-fill", "slider-track",
            "slider-thumb", "checkbox-bg", "checkbox-check", "tab-bg", "tab-active-bg",
            "menu-shadow", "icon-color", "icon-color-hover", "font-size-base",
            "font-size-small", "line-height", "letter-spacing", "font-weight-bold",
            "spacing-dense", "spacing-loose"
        };

        var missing = required.Where(t => !EndlessDesktop.Css.CssValidator.KnownTokens.Contains(t)).ToList();
        Check($"tokens: all {required.Length} documented tokens are known", missing.Count == 0, "missing: " + string.Join(", ", missing));

        // Тема с полным набором значений применяется без изменения остальных умолчаний.
        var css = ":root {\n" + string.Join("\n",
            required.Select((t, i) => t switch
            {
                "shadow-blur" or "backdrop-blur" or "font-weight-bold" or "spacing-dense" or "spacing-loose" =>
                    $"  --{t}: {i % 7 + 2};",
                "disabled-opacity" or "line-height" or "letter-spacing" =>
                    $"  --{t}: 0.{i % 8 + 1};",
                "font-size-base" or "font-size-small" => $"  --{t}: {8 + (i % 5)}px;",
                _ => $"  --{t}: #{i % 9:x}{(i + 2) % 10:x}{(i + 4) % 8:x};"
            })) + "\n}";

        var values = CssTheme.Parse(css, "tokens.css");
        Check("tokens: theme parses without errors", !values.HasErrors,
            EndlessDesktop.Css.CssValidator.Format(values.Diagnostics.Where(d => d.Severity == EndlessDesktop.Css.CssSeverity.Error)));
        Check("tokens: no unknown-token warnings", !values.Diagnostics.Any(d => d.Message.Contains("Неизвестный токен", StringComparison.Ordinal)));

        // Значения реально доехали до плоской модели.
        Check("tokens: accent-text applied", values.AccentText.ToArgb() != EndlessDesktop.Css.CssDefaults.AccentText.ToArgb());
        Check("tokens: shadow-blur applied", values.ShadowBlur != EndlessDesktop.Css.CssDefaults.ShadowBlur);
        Check("tokens: font-size-base applied", Math.Abs(values.FontSizeBase - EndlessDesktop.Css.CssDefaults.FontSizeBase) > 0.01f);
        Check("tokens: spacing-dense applied", values.SpacingDense != EndlessDesktop.Css.CssDefaults.SpacingDense);

        // Тема по умолчанию не ломается: пустой CSS оставляет умолчания токенов.
        var empty = CssTheme.Parse(":root { }", "empty.css");
        Check("tokens: empty theme keeps defaults", empty.Accent == CssTheme.Compile(new EndlessDesktop.Css.CssCompiledTheme()).Accent);

        // Токены применяются через Sx (то, что видит интерфейс).
        Sx.ApplyTheme(values);
        Check("tokens: Sx received accent-text", Sx.AccentText.ToArgb() == values.AccentText.ToArgb());
        Check("tokens: Sx received tooltip-bg", Sx.TooltipBg.ToArgb() == values.TooltipBg.ToArgb());
        Check("tokens: Sx received font sizes", Math.Abs(Sx.FontSizeBase - values.FontSizeBase) < 0.01f);
        Check("tokens: Sx received spacing", Sx.SpacingDense == values.SpacingDense);

        // Возвращаем тему по умолчанию, чтобы не влиять на остальные тесты.
        Sx.ApplyTheme(CssTheme.Parse("", "reset.css"));

        Console.WriteLine(failed == 0 ? "TOKENS PASSED" : "TOKENS FAILED: " + failed);
        return failed == 0 ? 0 : 1;
    }

    /// Этап 6: документация и пример темы соответствуют движку.
    public static int RunDocs()
    {
        EnsureUtf8Console();
        int failed = 0;
        void Check(string name, bool ok, string? detail = null)
        {
            if (!ok) failed++;
            Console.WriteLine((ok ? "OK    " : "FAIL  ") + name + (ok || detail == null ? "" : "  ->  " + detail));
        }

        // Пример темы лежит рядом с приложением и обязан разбираться без ошибок.
        string examplePath = System.IO.Path.Combine(AppContext.BaseDirectory, "themes", "example.css");
        Check("docs: themes/example.css exists", System.IO.File.Exists(examplePath), examplePath);
        if (System.IO.File.Exists(examplePath))
        {
            string css = System.IO.File.ReadAllText(examplePath);
            var values = CssTheme.Parse(css, "example.css");
            var errors = values.Diagnostics.Where(d => d.Severity == EndlessDesktop.Css.CssSeverity.Error).ToList();
            Check("docs: example theme has no parse errors", errors.Count == 0,
                string.Join("; ", errors.Select(e => e.ToString())));

            var unknown = values.Diagnostics
                .Where(d => d.Message.Contains("Неизвестный токен", StringComparison.Ordinal))
                .Select(d => d.Message).ToList();
            Check("docs: example uses only known tokens", unknown.Count == 0, string.Join("; ", unknown));

            string[] required =
            {
                "accent-text", "accent-hover", "accent-active", "focus-ring", "link",
                "selection-bg", "selection-text", "disabled", "disabled-opacity",
                "success", "warning", "error", "info", "window-border-color", "divider",
                "shadow-color", "shadow-blur", "backdrop-blur", "scrollbar-bg",
                "scrollbar-thumb", "scrollbar-thumb-hover", "tooltip-bg", "tooltip-text",
                "badge-bg", "badge-text", "progress-bg", "progress-fill", "slider-track",
                "slider-thumb", "checkbox-bg", "checkbox-check", "tab-bg", "tab-active-bg",
                "menu-shadow", "icon-color", "icon-color-hover", "font-size-base",
                "font-size-small", "line-height", "letter-spacing", "font-weight-bold",
                "spacing-dense", "spacing-loose"
            };
            var missing = required.Where(t => !values.RawVariables.ContainsKey(t)).ToList();
            Check("docs: example covers every required token", missing.Count == 0, "missing: " + string.Join(", ", missing));
            Check("docs: example declares @theme metadata", values.Metadata.Name.Length > 0, values.Metadata.Name);
        }

        // Документация и схема на месте (ищем вверх от папки сборки).
        string? root = FindRepoRoot();
        string docsPath = System.IO.Path.Combine(root ?? ".", "docs", "theming.md");
        string schemaPath = System.IO.Path.Combine(root ?? ".", "docs", "theme.schema.json");

        if (System.IO.File.Exists(docsPath))
        {
            string docs = System.IO.File.ReadAllText(docsPath);
            Check("docs: theming.md documents the class map", docs.Contains("DOM-карта классов", StringComparison.Ordinal));
            Check("docs: theming.md documents tokens", docs.Contains("--accent-text", StringComparison.Ordinal));
            Check("docs: theming.md documents WinForms limitations",
                docs.Contains("Ограничения WinForms", StringComparison.Ordinal));
            Check("docs: theming.md documents live-reload", docs.Contains("без перезапуска", StringComparison.Ordinal));
        }
        else Check("docs: theming.md exists", false, docsPath);

        if (System.IO.File.Exists(schemaPath))
        {
            using var doc = System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllText(schemaPath));
            Check("docs: theme.schema.json is valid JSON", doc.RootElement.ValueKind == System.Text.Json.JsonValueKind.Object);
            Check("docs: schema describes extends",
                doc.RootElement.GetProperty("properties").TryGetProperty("extends", out _));
        }
        else Check("docs: theme.schema.json exists", false, schemaPath);

        Console.WriteLine(failed == 0 ? "DOCS PASSED" : "DOCS FAILED: " + failed);
        return failed == 0 ? 0 : 1;
    }

    /// Этап 7: интеграция движка с интерфейсом. Проверяет не движок в изоляции, а то, что
    /// свойства темы реально доходят до отрисовки: мост CssSkin, классы CssDom, состояния,
    /// @media (включая переменные) и типографику.
    public static int RunIntegration()
    {
        EnsureUtf8Console();
        int failed = 0;
        void Check(string name, bool ok, string? detail = null)
        {
            if (!ok) failed++;
            Console.WriteLine((ok ? "OK    " : "FAIL  ") + name + (ok || detail == null ? "" : "  ->  " + detail));
        }

        // Встроенная тема: меняет цвета, радиусы и типографику — как это сделал бы пользователь.
        const string css = """
            :root {
              --accent: #ff00aa;
              --font-family: Georgia;
              --font-size-base: 12px;
              --title-height: 40px;
              --transition-duration: 300ms;
            }
            .window-frame { border-radius: 22px; border-color: #00ff00; }
            .window-frame:hover { border-color: #ff0000; }
            .window-titlebar { background: #102030; border-radius: 9px; }
            .window-button-close { background: #aa0000; color: #ffffff; border-radius: 6px; }
            .dialog { border-radius: 18px; }
            .button-primary { background: #123456; }
            .text-input { background: #101010; }
            .scrollbar { scrollbar-width: 14px; scrollbar-min-thumb: 48px; }
            """;

        var values = CssTheme.Parse(css, "integration.css");
        Check("integration: theme parses without errors", !values.HasErrors,
            EndlessDesktop.Css.CssValidator.Format(values.Diagnostics.Where(d => d.Severity == EndlessDesktop.Css.CssSeverity.Error)));
        // Parse() только разбирает тему; интерфейс получает её через ApplyTheme (как в Form1.ApplyCssTheme).
        Sx.ApplyTheme(values);
        Check("integration: engine is active after load", EndlessDesktop.Css.CssSkin.Active,
            "active=" + EndlessDesktop.Css.CssSkin.Active);

        // Главное: свойства селекторов доезжают до отрисовки (раньше — ноль влияния на пиксели).
        string frame = EndlessDesktop.Css.CssDom.Window + " " + EndlessDesktop.Css.CssDom.WindowFrame;
        int radius = EndlessDesktop.Css.CssSkin.Int(frame, "border-radius", -1);
        Check("integration: .window-frame border-radius reaches drawing", radius == 22, "radius=" + radius);

        var plainBorder = EndlessDesktop.Css.CssSkin.Color(frame, "border-color", Color.Empty);
        Check("integration: .window-frame border-color reaches drawing",
            plainBorder.ToArgb() == Color.FromArgb(255, 0, 255, 0).ToArgb(), plainBorder.ToString());

        var hoverBorder = EndlessDesktop.Css.CssSkin.Color(frame, "border-color", Color.Empty, EndlessDesktop.Css.CssState.Hover);
        Check("integration: :hover changes the border color",
            hoverBorder.ToArgb() == Color.FromArgb(255, 255, 0, 0).ToArgb(), hoverBorder.ToString());

        // Состояния через binder: контрол получает классы и перекрашивается по теме.
        using (var button = new RoundButton { Variant = RoundButton.Style.Primary, Text = "OK" })
        {
            string classes = EndlessDesktop.Css.CssStateBinder.ClassesOf(button);
            Check("integration: RoundButton gets button classes", classes.Contains("button-primary"), classes);
            var themed = EndlessDesktop.Css.CssSkin.Color(classes, "background", Color.Empty);
            Check("integration: .button-primary background applies", themed.ToArgb() == Color.FromArgb(255, 0x12, 0x34, 0x56).ToArgb(),
                themed.ToString());
        }

        using (var input = new TextField())
        {
            string classes = EndlessDesktop.Css.CssStateBinder.ClassesOf(input);
            Check("integration: TextField gets .text-input", classes.Contains("text-input"), classes);
            var bg = EndlessDesktop.Css.CssSkin.Color(classes, "background", Color.Empty, tag: "input");
            Check("integration: .text-input background applies", bg.ToArgb() == Color.FromArgb(255, 0x10, 0x10, 0x10).ToArgb(),
                bg.ToString());
        }

        // Геометрия полосы прокрутки: свойства .scrollbar доезжают до CssSkin (UiKit читает их при пересборке).
        int barW = EndlessDesktop.Css.CssSkin.Int(EndlessDesktop.Css.CssDom.Scrollbar, "scrollbar-width", 8);
        Check("integration: .scrollbar scrollbar-width reaches drawing", barW == 14, "barW=" + barW);
        int minThumb = EndlessDesktop.Css.CssSkin.Int(EndlessDesktop.Css.CssDom.Scrollbar, "scrollbar-min-thumb", 34);
        Check("integration: .scrollbar scrollbar-min-thumb reaches drawing", minThumb == 48, "minThumb=" + minThumb);

        // Типографика: шрифты пересобираются из токенов, а не строкой «Segoe UI» в конструкторе.
        Check("integration: --font-family applied to Sx tables",
            Sx.FontBody.FontFamily.Name.Equals(values.FontFamily, StringComparison.OrdinalIgnoreCase),
            Sx.FontBody.FontFamily.Name + " vs " + values.FontFamily);
        Check("integration: --font-size-base applied to the body font",
            Math.Abs(Sx.FontBody.Size - values.FontSizeBase) < 0.05f, "size=" + Sx.FontBody.Size);
        Check("integration: --title-height applied to Sx", Sx.TitleHeight == values.TitleHeight, "h=" + Sx.TitleHeight);
        Check("integration: --transition-duration applied to Sx",
            Sx.TransitionDurationMs == values.TransitionDurationMs, "ms=" + Sx.TransitionDurationMs);

        // @media: условные переменные не должны применяться безусловно (это ломало пример темы).
        var mediaTheme = new EndlessDesktop.Css.CssCompiledTheme { Source = "media-vars.css" };
        new EndlessDesktop.Css.CssThemeLoader().LoadText("""
            :root { --bg: #101010; }
            @media (prefers-color-scheme: light) { :root { --bg: #f0f0f0; } }
            @media (max-width: 900px) { :root { --spacing: 4px; } }
            """, "media-vars.css", mediaTheme);

        var dark = mediaTheme.EffectiveVariables(new EndlessDesktop.Css.CssMediaContext { PrefersDark = true, Width = 1920 });
        var light = mediaTheme.EffectiveVariables(new EndlessDesktop.Css.CssMediaContext { PrefersDark = false, Width = 1920 });
        var narrow = mediaTheme.EffectiveVariables(new EndlessDesktop.Css.CssMediaContext { PrefersDark = true, Width = 800 });

        Check("integration: @media(prefers-color-scheme) is not applied unconditionally", dark["bg"] == "#101010", dark["bg"]);
        Check("integration: @media(prefers-color-scheme: light) applies for light", light["bg"] == "#f0f0f0", light["bg"]);
        Check("integration: @media(max-width) applies only when narrow",
            !dark.ContainsKey("spacing") && narrow["spacing"] == "4px",
            "wide=" + (dark.TryGetValue("spacing", out var w) ? w : "none") + " narrow=" + (narrow.TryGetValue("spacing", out var n) ? n : "none"));

        // Версия для отрисовки: условные правила уже развёрнуты, поэтому не фильтруются второй раз.
        var withMedia = mediaTheme.WithMedia(new EndlessDesktop.Css.CssMediaContext { PrefersDark = true, Width = 1920 });
        Check("integration: engine keeps conditional rules for its own context",
            withMedia.Variables.TryGetValue("bg", out var engineBg) && engineBg == "#101010", "bg=" + engineBg);

        // Линтер видит токены, объявленные внутри @media (иначе они были бы «неизвестными» или пропадали).
        var lint = EndlessDesktop.Css.CssValidator.Validate(mediaTheme);
        Check("integration: linted tokens include @media declarations",
            !lint.Any(d => d.Message.Contains("--bg", StringComparison.Ordinal) && d.Message.Contains("Неизвестный", StringComparison.Ordinal)),
            EndlessDesktop.Css.CssValidator.Format(lint));

        // Плашка окна и кнопка закрытия: классы из CssDom, а не литералы в коде.
        var plateBg = EndlessDesktop.Css.CssSkin.Color(EndlessDesktop.Css.CssDom.Window + " " + EndlessDesktop.Css.CssDom.WindowTitlebar,
            "background", Color.Empty);
        Check("integration: .window-titlebar background applies", plateBg.ToArgb() == Color.FromArgb(255, 0x10, 0x20, 0x30).ToArgb(),
            plateBg.ToString());
        var closeBg = EndlessDesktop.Css.CssSkin.Color(EndlessDesktop.Css.CssDom.WindowButton + " " + EndlessDesktop.Css.CssDom.WindowButtonClose,
            "background", Color.Empty);
        Check("integration: .window-button-close background applies", closeBg.ToArgb() == Color.FromArgb(255, 0xaa, 0, 0).ToArgb(),
            closeBg.ToString());

        // Сводка применённых свойств — то, что пишется в журнал при диагностике.
        string described = EndlessDesktop.Css.CssSkin.Describe(frame);
        Check("integration: applied properties are describable", described.Contains("border-radius=22px"), described);

        // Сброс темы возвращает значения по умолчанию (движок выключается).
        Sx.ApplyTheme(CssTheme.Parse("", "reset.css"));
        Check("integration: empty theme deactivates the engine", !EndlessDesktop.Css.CssSkin.Active);
        Check("integration: empty theme restores default fonts",
            Sx.FontBody.Size > 8f && Sx.FontBody.Size < 11f, "size=" + Sx.FontBody.Size);

        Console.WriteLine(failed == 0 ? "INTEGRATION PASSED" : "INTEGRATION FAILED: " + failed);
        return failed == 0 ? 0 : 1;
    }

    /// Ищет корень репозитория (папку с EndlessDesktop.csproj) вверх от сборки.
    private static string? FindRepoRoot()
    {
        try
        {
            var dir = new System.IO.DirectoryInfo(AppContext.BaseDirectory);
            for (int i = 0; i < 8 && dir != null; i++, dir = dir.Parent)
                if (System.IO.File.Exists(System.IO.Path.Combine(dir.FullName, "EndlessDesktop.csproj")))
                    return dir.FullName;
        }
        catch { }
        return null;
    }
}
