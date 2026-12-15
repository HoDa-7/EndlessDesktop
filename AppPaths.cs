using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

namespace EndlessDesktop;

/// Единое место для всех пользовательских данных.
public static class AppPaths
{
    public static readonly string Root =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "EndlessDesktop");

    public static string Settings => Path.Combine(Root, "settings.json");
    public static string SettingsBak => Settings + ".bak";
    public static string Layout => Path.Combine(Root, "layout.json");
    public static string LayoutBak => Layout + ".bak";
    public static string Log => Path.Combine(Root, "log.txt");
    public static string Mods => Path.Combine(Root, "mods");
    public static string Images => Path.Combine(Root, "images");
    public static string CatalogCache => Path.Combine(Root, "catalog.json");
    public static string ModSafety => Path.Combine(Root, "mod-safety.json");

    /// Что и откуда установлено из магазина (sha256, версия) — для быстрой проверки обновлений.
    public static string InstalledMods => Path.Combine(Root, "installed-mods.json");

    public static string ExeDir => AppDomain.CurrentDomain.BaseDirectory;
    public static string ShippedMods => Path.Combine(ExeDir, "mods");

    private static readonly object InitLock = new();
    private static bool _ready;

    private static readonly HashSet<string> ReservedNames = new(StringComparer.Ordinal)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
    };

    public static void Init()
    {
        lock (InitLock)
        {
            if (_ready) return;
            _ready = true;
        }

        try
        {
            Directory.CreateDirectory(Root);
            Directory.CreateDirectory(Mods);
            Directory.CreateDirectory(Images);

            MoveFromExe("settings.json", Settings);
            MoveFromExe("settings.json.bak", SettingsBak);
            MoveFromExe("layout.json", Layout);
            MoveFromExe("layout.json.bak", LayoutBak);
            MoveFromExe("log.txt", Log);

            CopyShippedMods();
            BuiltinMods.Install();
        }
        catch (Exception ex) { Logger.Error("AppPaths.Init", ex); }
    }

    /// Можно ли использовать строку как имя файла мода (id).
    /// Защита от path traversal: id приходит из каталога в интернете, и значение вида
    /// "..\..\Startup\x" раньше записывало .cs-файл за пределы папки mods.
    public static bool IsSafeId(string? id)
    {
        if (string.IsNullOrWhiteSpace(id) || id.Length > 80) return false;
        if (id != id.Trim() || id.StartsWith('.') || id.EndsWith('.')) return false;
        if (id.Contains("..") || id.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return false;

        string head = id.Split('.')[0].ToUpperInvariant();
        return !ReservedNames.Contains(head);
    }

    public static string ModFile(string id)
    {
        if (!IsSafeId(id)) throw new ArgumentException("Недопустимый идентификатор мода: " + id);
        return Path.Combine(Mods, id + ".cs");
    }

    /// Запись «через временный файл»: при сбое посреди записи старый файл остаётся целым.
    public static void WriteAtomic(string path, string content)
    {
        string tmp = path + ".tmp";
        File.WriteAllText(tmp, content);
        File.Move(tmp, path, overwrite: true);
    }

    public static async Task WriteAtomicAsync(string path, string content)
    {
        string tmp = path + ".tmp";
        await File.WriteAllTextAsync(tmp, content);
        File.Move(tmp, path, overwrite: true);
    }

    private static void MoveFromExe(string name, string target)
    {
        try
        {
            string src = Path.Combine(ExeDir, name);
            if (!File.Exists(src) || File.Exists(target)) return;
            File.Move(src, target);
        }
        catch (Exception ex) { Logger.Error("AppPaths.Move " + name, ex); }
    }

    private static void CopyShippedMods()
    {
        try
        {
            if (!Directory.Exists(ShippedMods)) return;
            foreach (var file in Directory.GetFiles(ShippedMods, "*.cs"))
            {
                string dst = Path.Combine(Mods, Path.GetFileName(file));
                if (!File.Exists(dst)) File.Copy(file, dst);
            }
        }
        catch (Exception ex) { Logger.Error("AppPaths.CopyShippedMods", ex); }
    }
}
