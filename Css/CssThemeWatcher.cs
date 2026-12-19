using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace EndlessDesktop.Css;

/// <summary>
/// Следит за файлами темы и перезагружает её без перезапуска приложения.
/// FileSystemWatcher + debounce на таймере (правки редакторов приходят серией событий).
/// Очистка обязательна: Stop()/Dispose() отключают watcher, таймер и все подписки.
/// </summary>
public sealed class CssThemeWatcher : IDisposable
{
    private readonly int _debounceMs;
    private readonly object _gate = new();

    private FileSystemWatcher? _watcher;
    private Timer? _debounce;
    private string _folder = "";
    private string _target = "";
    private bool _disposed;

    /// Тема перезагружена (приходит на пуле потоков — вызывающий сам маршалит в UI).
    public event Action<string>? ThemeChanged;
    /// Ошибка чтения/наблюдения; не ломает приложение.
    public event Action<Exception>? WatcherError;

    public CssThemeWatcher(int debounceMs = 250) => _debounceMs = Math.Max(50, debounceMs);

    /// Начинает наблюдение за конкретным файлом темы (пустое имя — только за папкой).
    public void Watch(string themeName)
    {
        lock (_gate)
        {
            if (_disposed) return;
            string folder = CssThemeLoader.ThemesFolder;
            string target = string.IsNullOrWhiteSpace(themeName) ? "" : Path.Combine(folder, themeName + ".css");
            StartCore(folder, target);
        }
    }

    private void OnChanged(object sender, FileSystemEventArgs e) => Schedule(e.FullPath);
    private void OnRenamed(object sender, RenamedEventArgs e) => Schedule(e.FullPath);

    /// Тестовая точка входа: наблюдение за произвольной папкой и файлом.
    public void WatchCustom(string folder, string file)
    {
        lock (_gate)
        {
            if (_disposed) return;
            StartCore(folder, file);
        }
    }

    /// Общий запуск наблюдения (вызывается под _gate).
    private void StartCore(string folder, string target)
    {
        StopCore();
        _folder = folder;
        _target = target;
        try
        {
            if (!Directory.Exists(folder)) return;
            _watcher = new FileSystemWatcher(folder)
            {
                IncludeSubdirectories = false,
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName
                             | NotifyFilters.Size | NotifyFilters.CreationTime,
                // "*.*", а не "*.css": sidecar theme.json рядом с темой должен доходить до Schedule,
                // иначе ветка isSidecar и live-reload метаданных из theme.json недостижимы.
                Filter = "*.*",
                EnableRaisingEvents = true
            };
            _watcher.Changed += OnChanged;
            _watcher.Created += OnChanged;
            _watcher.Deleted += OnChanged;
            _watcher.Renamed += OnRenamed;
            _watcher.Error += OnWatcherError;
        }
        catch (Exception ex)
        {
            _watcher = null;
            WatcherError?.Invoke(ex);
        }
    }

    private void OnWatcherError(object sender, ErrorEventArgs e)
    {
        // Переполнение внутреннего буфера watcher'а: перезапускаем наблюдение.
        WatcherError?.Invoke(e.GetException());
        lock (_gate)
        {
            if (_disposed) return;
            if (_folder.Length == 0) return;
            StartCore(_folder, _target);
        }
    }

    private void Schedule(string fullPath)
    {
        lock (_gate)
        {
            if (_disposed) return;
            // Реагируем только на выбранную тему и на theme.json рядом с ней.
            if (_target.Length > 0)
            {
                bool isTarget = string.Equals(fullPath, _target, StringComparison.OrdinalIgnoreCase);
                bool isSidecar = string.Equals(Path.GetFileName(fullPath), "theme.json", StringComparison.OrdinalIgnoreCase)
                                 && string.Equals(Path.GetDirectoryName(fullPath), _folder, StringComparison.OrdinalIgnoreCase);
                if (!isTarget && !isSidecar) return;
            }

            _debounce ??= new Timer(OnDebounceElapsed, null, Timeout.Infinite, Timeout.Infinite);
            _debounce.Change(_debounceMs, Timeout.Infinite);
            _pendingPath = fullPath;
        }
    }

    private string _pendingPath = "";

    private void OnDebounceElapsed(object? state)
    {
        string path;
        lock (_gate)
        {
            if (_disposed) return;
            path = _pendingPath;
            _pendingPath = "";
        }
        if (path.Length == 0) return;

        // Файл мог ещё не освободиться после записи — короткая повторная попытка.
        for (int attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                using var _ = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                break;
            }
            catch (IOException)
            {
                Thread.Sleep(40);
            }
            catch (Exception ex)
            {
                WatcherError?.Invoke(ex);
                return;
            }
        }

        string name = Path.GetFileNameWithoutExtension(path);
        if (string.Equals(Path.GetFileName(path), "theme.json", StringComparison.OrdinalIgnoreCase))
            name = Path.GetFileNameWithoutExtension(_target);

        ThemeChanged?.Invoke(name);
    }

    private void StopCore()
    {
        if (_watcher != null)
        {
            try { _watcher.EnableRaisingEvents = false; } catch { }
            try
            {
                _watcher.Changed -= OnChanged;
                _watcher.Created -= OnChanged;
                _watcher.Deleted -= OnChanged;
                _watcher.Renamed -= OnRenamed;
                _watcher.Error -= OnWatcherError;
            }
            catch { }
            try { _watcher.Dispose(); } catch { }
            _watcher = null;
        }

        if (_debounce != null)
        {
            try { _debounce.Change(Timeout.Infinite, Timeout.Infinite); } catch { }
            try { _debounce.Dispose(); } catch { }
            _debounce = null;
        }
        _pendingPath = "";
    }

    /// Прекращает наблюдение (без освобождения объекта).
    public void Stop()
    {
        lock (_gate) StopCore();
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            StopCore();
        }
        ThemeChanged = null;
        WatcherError = null;
    }
}
