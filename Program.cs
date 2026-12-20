using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace EndlessDesktop;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        // Самопроверка диалогов: `EndlessDesktop.exe --selftest-dialogs` создаёт все окна без показа.
        // Нужна, чтобы падение конструктора (например, NullReferenceException в TextField) ловилось
        // автоматически, а не «Настройки не открываются».
        if (Environment.GetCommandLineArgs().Skip(1).Contains("--selftest-dialogs", StringComparer.OrdinalIgnoreCase))
        {
            Environment.ExitCode = SelfTest.RunDialogs();
            return;
        }

        // Проверка инвариантов этапа 2: масштаб, размеры, раскладка по HWND.
        if (Environment.GetCommandLineArgs().Skip(1).Contains("--selftest-invariants", StringComparer.OrdinalIgnoreCase))
        {
            Environment.ExitCode = SelfTest.RunInvariants();
            return;
        }

        // Проверка CSS-движка (этап 3): разбор, значения, линтер, контраст.
        if (Environment.GetCommandLineArgs().Skip(1).Contains("--selftest-css", StringComparer.OrdinalIgnoreCase))
        {
            Environment.ExitCode = SelfTest.RunCss();
            return;
        }

        // Проверка файловых тем (этап 3): @import, extends, live-reload, очистка watcher'а.
        if (Environment.GetCommandLineArgs().Skip(1).Contains("--selftest-theme", StringComparer.OrdinalIgnoreCase))
        {
            Environment.ExitCode = SelfTest.RunThemeFiles();
            return;
        }

        // Проверка селекторов и состояний (этап 4).
        if (Environment.GetCommandLineArgs().Skip(1).Contains("--selftest-selectors", StringComparer.OrdinalIgnoreCase))
        {
            Environment.ExitCode = SelfTest.RunSelectors();
            return;
        }

        // Проверка полного набора токенов (этап 5).
        if (Environment.GetCommandLineArgs().Skip(1).Contains("--selftest-tokens", StringComparer.OrdinalIgnoreCase))
        {
            Environment.ExitCode = SelfTest.RunTokens();
            return;
        }

        // Проверка документации и примера темы (этап 6).
        if (Environment.GetCommandLineArgs().Skip(1).Contains("--selftest-docs", StringComparer.OrdinalIgnoreCase))
        {
            Environment.ExitCode = SelfTest.RunDocs();
            return;
        }

        // Интеграция движка с интерфейсом (этап 7): тема реально меняет отрисовку.
        if (Environment.GetCommandLineArgs().Skip(1).Contains("--selftest-integration", StringComparer.OrdinalIgnoreCase))
        {
            AppPaths.Init();
            Environment.ExitCode = SelfTest.RunIntegration();
            return;
        }

        if (Environment.GetCommandLineArgs().Skip(1).Contains("--dump-windows", StringComparer.OrdinalIgnoreCase))
        {
            AppPaths.Init();
            Environment.ExitCode = SelfTest.DumpWindows();
            return;
        }

        if (Environment.GetCommandLineArgs().Skip(1).Contains("--bench-frames", StringComparer.OrdinalIgnoreCase))
        {
            AppPaths.Init();
            Environment.ExitCode = SelfTest.BenchFrames();
            return;
        }

        // Скриншоты вкладок Настроек: `EndlessDesktop.exe --screenshots [папка]`
        if (Environment.GetCommandLineArgs().Skip(1).Contains("--screenshots", StringComparer.OrdinalIgnoreCase))
        {
            AppPaths.Init();
            var args = Environment.GetCommandLineArgs().Skip(1)
                .Where(a => !a.StartsWith("--", StringComparison.Ordinal)).ToArray();
            Environment.ExitCode = SelfTest.RunSettingsShots(args.FirstOrDefault());
            return;
        }

        using var mutex = new Mutex(true, @"Local\EndlessDesktop_SingleInstance", out bool createdNew);
        if (!createdNew)
        {
            Application.EnableVisualStyles();
            DialogService.Info(null, "EndlessDesktop", Lang.Tr("EndlessDesktop уже запущен.",
                "EndlessDesktop is already running."));
            return;
        }

        AppPaths.Init();

        // Исключения интерфейса ловим всегда (а не только при отсутствии отладчика) и пишем в лог.
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.ThreadException += (s, e) => Logger.Error("UI ThreadException", e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (s, e) => Logger.Log("Unhandled: " + e.ExceptionObject);
        TaskScheduler.UnobservedTaskException += (s, e) => { Logger.Error("UnobservedTask", e.Exception); e.SetObserved(); };

        try { Application.Run(new Form1()); }
        catch (Exception ex)
        {
            Logger.Error("Fatal", ex);
            DialogService.Error(null, "EndlessDesktop", ex.Message);
        }
        finally { GC.KeepAlive(mutex); }
    }
}
