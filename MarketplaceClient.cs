using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace EndlessDesktop;

/// Запись каталога (index.json). Всё, кроме Url, необязательно.
public class ModIndexItem
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Author { get; set; } = "";
    public string Description { get; set; } = "";
    public string Icon { get; set; } = "";
    public string Url { get; set; } = "";

    /// Версия мода — только для показа пользователю.
    public string Version { get; set; } = "";

    /// SHA-256 (hex) файла мода. Если указан — файл с другим хэшем не установится.
    public string Sha256 { get; set; } = "";

    public List<string> Tags { get; set; } = new();
}

public class ModIndex
{
    public List<ModIndexItem> Mods { get; set; } = new();
}

/// Результат загрузки каталога.
public sealed class MarketplaceCatalog
{
    public List<ModIndexItem> Items { get; init; } = new();
    public string SourceUrl { get; init; } = "";
    public bool FromCache { get; init; }
    public string? NetworkError { get; init; }
}

/// Что и откуда мы установили (чтобы не качать все моды ради проверки обновлений).
public sealed class InstalledRecord
{
    public string Sha256 { get; set; } = "";
    public string Version { get; set; } = "";
    public string Url { get; set; } = "";
    public DateTime InstalledUtc { get; set; }
}

/// Вся сетевая часть магазина: каталог, скачивание модов, проверка хэша, кэш.
/// Раньше этот код был скопирован в MarketplaceForm и ModUpdater.
public static class MarketplaceClient
{
    public const int MaxIndexBytes = 2 * 1024 * 1024;
    public const int MaxModBytes = 512 * 1024;
    public const int MaxItems = 500;

    public const string FallbackUrl =
        "https://raw.githubusercontent.com/HoDa-7/EndlessDesktop-Marketplace/main/index.json";

    private static readonly HttpClient Http = CreateClient();
    private static readonly object RegLock = new();
    private static Dictionary<string, InstalledRecord>? _installed;

    private static HttpClient CreateClient()
    {
        var handler = new SocketsHttpHandler
        {
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate | DecompressionMethods.Brotli,
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            MaxAutomaticRedirections = 5
        };
        var c = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(20) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("EndlessDesktop/" + Application.ProductVersion);
        return c;
    }

    // ═══════════════════════════════════════════════════════════
    //  Адрес каталога
    // ═══════════════════════════════════════════════════════════

    /// Приоритет: настройки → marketplace.txt рядом с exe → адрес по умолчанию.
    public static string ResolveIndexUrl()
    {
        string fromSettings = CanvasSettings.Current.MarketplaceUrl?.Trim() ?? "";
        if (TryParseUrl(fromSettings, out _, out _)) return fromSettings;

        try
        {
            string f = Path.Combine(AppPaths.ExeDir, "marketplace.txt");
            if (File.Exists(f))
            {
                string url = File.ReadAllText(f).Trim();
                if (TryParseUrl(url, out _, out _)) return url;
            }
        }
        catch { }
        return FallbackUrl;
    }

    /// Разрешён только https (http — лишь для localhost, чтобы удобно тестировать свой сервер).
    public static bool TryParseUrl(string? url, out Uri uri, out string error)
    {
        error = "";
        uri = null!;
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url.Trim(), UriKind.Absolute, out var u))
        {
            error = Lang.Tr("Некорректный адрес.", "Invalid address.");
            return false;
        }

        bool https = u.Scheme == Uri.UriSchemeHttps;
        bool localHttp = u.Scheme == Uri.UriSchemeHttp && u.IsLoopback;
        if (!https && !localHttp)
        {
            error = Lang.Tr("Разрешены только https:// адреса (http — только для localhost).",
                            "Only https:// addresses are allowed (http only for localhost).");
            return false;
        }
        uri = u;
        return true;
    }

    // ═══════════════════════════════════════════════════════════
    //  Каталог
    // ═══════════════════════════════════════════════════════════

    /// Грузит каталог из сети; если сети нет — берёт последнюю удачную копию из кэша.
    public static async Task<MarketplaceCatalog> LoadCatalogAsync(CancellationToken ct = default)
    {
        string url = ResolveIndexUrl();
        if (!TryParseUrl(url, out var uri, out string urlError)) throw new InvalidOperationException(urlError);

        try
        {
            byte[] bytes = await ReadLimitedAsync(uri, MaxIndexBytes, ct).ConfigureAwait(false);
            string json = DecodeUtf8(bytes);
            var items = ParseIndex(json, uri);
            TryWriteCache(json);
            return new MarketplaceCatalog { Items = items, SourceUrl = url };
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }   // таймаут HttpClient — это тоже OperationCanceled, его не пробрасываем
        catch (Exception ex)
        {
            Logger.Error("Marketplace.LoadCatalog", ex);
            var cached = TryReadCache(uri);
            if (cached != null)
                return new MarketplaceCatalog { Items = cached, SourceUrl = url, FromCache = true, NetworkError = ex.Message };
            throw;
        }
    }

    private static void TryWriteCache(string json)
    {
        try { AppPaths.WriteAtomic(AppPaths.CatalogCache, json); } catch { }
    }

    private static List<ModIndexItem>? TryReadCache(Uri baseUri)
    {
        try
        {
            if (!File.Exists(AppPaths.CatalogCache)) return null;
            return ParseIndex(File.ReadAllText(AppPaths.CatalogCache), baseUri);
        }
        catch { return null; }
    }

    /// Терпимый разбор: принимает {"mods":[...]} или просто [...], числа вместо строк, лишние поля.
    public static List<ModIndexItem> ParseIndex(string json, Uri baseUri)
    {
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
        var root = doc.RootElement;

        JsonElement array = default;
        bool found = false;
        if (root.ValueKind == JsonValueKind.Array) { array = root; found = true; }
        else if (root.ValueKind == JsonValueKind.Object)
        {
            foreach (var p in root.EnumerateObject())
                if (string.Equals(p.Name, "mods", StringComparison.OrdinalIgnoreCase) && p.Value.ValueKind == JsonValueKind.Array)
                { array = p.Value; found = true; break; }
        }
        if (!found) throw new InvalidDataException(Lang.Tr("В index.json нет массива \"mods\".", "index.json has no \"mods\" array."));

        var result = new List<ModIndexItem>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var el in array.EnumerateArray())
        {
            if (result.Count >= MaxItems) break;
            if (el.ValueKind != JsonValueKind.Object) continue;

            string rawUrl = Str(el, "url");
            if (rawUrl.Length == 0) continue;
            if (!Uri.TryCreate(baseUri, rawUrl, out var abs)) continue;       // относительные пути → от адреса index.json
            if (!TryParseUrl(abs.ToString(), out abs, out _)) continue;

            var item = new ModIndexItem
            {
                Url = abs.ToString(),
                Id = Str(el, "id"),
                Name = Clip(Str(el, "name"), 80),
                Author = Clip(Str(el, "author"), 60),
                Description = Clip(Str(el, "description"), 2000),
                Icon = Clip(Str(el, "icon"), 8),
                Version = Clip(Str(el, "version"), 24),
                Sha256 = Str(el, "sha256").Replace(" ", "").ToLowerInvariant(),
                Tags = StrList(el, "tags")
            };

            if (item.Icon.Length == 0) item.Icon = "";
            if (item.Sha256.Length != 64 || !item.Sha256.All(Uri.IsHexDigit)) item.Sha256 = "";
            if (!AppPaths.IsSafeId(item.Id)) item.Id = MakeId(item.Url, item.Name);
            if (item.Name.Length == 0) item.Name = item.Id;
            if (!seen.Add(item.Id)) continue;                                  // дубликаты id игнорируем

            result.Add(item);
        }
        return result;
    }

    private static string Str(JsonElement obj, string name)
    {
        foreach (var p in obj.EnumerateObject())
        {
            if (!string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)) continue;
            return p.Value.ValueKind switch
            {
                JsonValueKind.String => p.Value.GetString()?.Trim() ?? "",
                JsonValueKind.Number => p.Value.GetRawText(),
                JsonValueKind.True => "true",
                JsonValueKind.False => "false",
                _ => ""
            };
        }
        return "";
    }

    private static List<string> StrList(JsonElement obj, string name)
    {
        var list = new List<string>();
        foreach (var p in obj.EnumerateObject())
        {
            if (!string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase) || p.Value.ValueKind != JsonValueKind.Array) continue;
            foreach (var e in p.Value.EnumerateArray())
                if (e.ValueKind == JsonValueKind.String && list.Count < 8)
                {
                    string s = Clip(e.GetString()?.Trim() ?? "", 24);
                    if (s.Length > 0) list.Add(s);
                }
        }
        return list;
    }

    private static string Clip(string s, int max) => s.Length <= max ? s : s[..max];

    /// Стабильный id: одно и то же имя/URL всегда даёт один и тот же id
    /// (раньше при пустом имени id каждый раз был случайным → дубликаты модов).
    public static string MakeId(string url, string name)
    {
        string basis = !string.IsNullOrWhiteSpace(name) ? name : SafeFileNameNoExt(url);
        var sb = new StringBuilder();
        foreach (char c in basis.ToLowerInvariant())
            sb.Append(char.IsLetterOrDigit(c) || c == '.' || c == '-' ? c : '-');

        string id = sb.ToString().Trim('-', '.');
        if (id.Length > 60) id = id[..60];
        if (id.Length == 0)
            id = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(url ?? "")))[..8].ToLowerInvariant();

        id = "installed." + id;
        return AppPaths.IsSafeId(id) ? id : "installed." + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(id)))[..8].ToLowerInvariant();
    }

    private static string SafeFileNameNoExt(string url)
    {
        try { return Path.GetFileNameWithoutExtension(new Uri(url).AbsolutePath); }
        catch { return ""; }
    }

    // ═══════════════════════════════════════════════════════════
    //  Скачивание модов
    // ═══════════════════════════════════════════════════════════

    public sealed class DownloadedMod
    {
        public string Code = "";
        public string Sha256 = "";
    }

    /// Качает мод, проверяет размер и (если задан) хэш из каталога.
    public static async Task<DownloadedMod> DownloadModAsync(ModIndexItem item, CancellationToken ct = default)
    {
        if (!TryParseUrl(item.Url, out var uri, out string err)) throw new InvalidOperationException(err);

        byte[] bytes = await ReadLimitedAsync(uri, MaxModBytes, ct).ConfigureAwait(false);
        string hash = Sha256Hex(bytes);

        if (item.Sha256.Length == 64 && !string.Equals(item.Sha256, hash, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException(Lang.Tr(
                "Хэш файла не совпал с указанным в каталоге — установка остановлена (файл подменён или каталог устарел).",
                "File hash does not match the catalog — installation stopped (file was changed or the catalog is outdated)."));

        return new DownloadedMod { Code = DecodeUtf8(bytes), Sha256 = hash };
    }

    public static string Sha256Hex(byte[] data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();

    private static string DecodeUtf8(byte[] b)
    {
        int skip = b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF ? 3 : 0;
        return Encoding.UTF8.GetString(b, skip, b.Length - skip);
    }

    /// Скачивание с жёстким лимитом размера (защита от гигантских/бесконечных ответов).
    private static async Task<byte[]> ReadLimitedAsync(Uri uri, int maxBytes, CancellationToken ct)
    {
        using var resp = await Http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();

        long? len = resp.Content.Headers.ContentLength;
        if (len > maxBytes) throw new InvalidDataException(Lang.Tr("Файл слишком большой.", "File is too large."));

        await using var stream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        using var ms = new MemoryStream();
        var buf = new byte[16 * 1024];
        int n;
        while ((n = await stream.ReadAsync(buf.AsMemory(0, buf.Length), ct).ConfigureAwait(false)) > 0)
        {
            if (ms.Length + n > maxBytes) throw new InvalidDataException(Lang.Tr("Файл слишком большой.", "File is too large."));
            ms.Write(buf, 0, n);
        }
        return ms.ToArray();
    }

    // ═══════════════════════════════════════════════════════════
    //  Реестр установленных модов (installed-mods.json)
    // ═══════════════════════════════════════════════════════════

    public static InstalledRecord? GetInstalled(string id)
    {
        lock (RegLock)
        {
            LoadRegistry();
            return _installed!.TryGetValue(id, out var r) ? r : null;
        }
    }

    public static void RecordInstall(string id, string sha256, string version, string url)
    {
        lock (RegLock)
        {
            LoadRegistry();
            _installed![id] = new InstalledRecord { Sha256 = sha256, Version = version, Url = url, InstalledUtc = DateTime.UtcNow };
            SaveRegistry();
        }
    }

    public static void Forget(string id)
    {
        lock (RegLock)
        {
            LoadRegistry();
            if (_installed!.Remove(id)) SaveRegistry();
        }
    }

    private static void LoadRegistry()
    {
        if (_installed != null) return;
        _installed = new Dictionary<string, InstalledRecord>(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (!File.Exists(AppPaths.InstalledMods)) return;
            var data = JsonSerializer.Deserialize<Dictionary<string, InstalledRecord>>(File.ReadAllText(AppPaths.InstalledMods));
            if (data != null) foreach (var kv in data) _installed[kv.Key] = kv.Value;
        }
        catch (Exception ex) { Logger.Error("Marketplace.LoadRegistry", ex); }
    }

    private static void SaveRegistry()
    {
        try { AppPaths.WriteAtomic(AppPaths.InstalledMods, JsonSerializer.Serialize(_installed, new JsonSerializerOptions { WriteIndented = true })); }
        catch (Exception ex) { Logger.Error("Marketplace.SaveRegistry", ex); }
    }
}
