using System;
using System.IO;

namespace EndlessDesktop;

public static class Logger
{
    private static readonly object Gate = new();
    private const long MaxBytes = 4 * 1024 * 1024;

    public static void Log(string message)
    {
        try
        {
            lock (Gate)
            {
                string path = AppPaths.Log;
                var info = new FileInfo(path);
                if (info.Exists && info.Length > MaxBytes)
                    File.Move(path, path + ".old", overwrite: true);
                File.AppendAllText(path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}  {message}{Environment.NewLine}");
            }
        }
        catch { /* лог не должен ронять приложение */ }
    }

    public static void Error(string context, Exception? ex = null)
        => Log("ERROR " + context + (ex == null ? "" : " | " + ex));
}