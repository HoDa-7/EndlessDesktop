using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace EndlessDesktop;

public sealed class ModUpdate
{
    public string Id = "";
    public string Name = "";
    public string Code = "";
    public string LocalHash = "";
    public string RemoteHash = "";

    public string Version = "";
    public string Url = "";

    /// SHA-256 скачанных байт — записывается в реестр установленных после применения.
    public string RawSha256 = "";

    /// Возможности, которых НЕ было в установленной версии (например, у мода появился доступ к сети).
    public ModRisk NewRisk;

    /// Установленный файл правили руками — обновление перезапишет эти правки.
    public bool LocalEdited;
}

public static class ModUpdater
{
    private const int MaxParallelDownloads = 4;

    public static string ResolveIndexUrl() => MarketplaceClient.ResolveIndexUrl();

    /// Ищет обновления для установленных модов.
    /// Если в каталоге указан sha256 и мы помним, что именно ставили — ничего не скачиваем.
    /// Остальные моды проверяются параллельно (раньше — по одному, друг за другом).
    public static async Task<List<ModUpdate>> CheckAsync(CancellationToken ct = default)
    {
        var result = new List<ModUpdate>();

        MarketplaceCatalog catalog;
        try { catalog = await MarketplaceClient.LoadCatalogAsync(ct); }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex) { Logger.Error("ModUpdater.Check", ex); return result; }

        if (catalog.FromCache) return result;   // по устаревшей копии обновления не ищем

        var candidates = catalog.Items.Where(i => ModCatalog.Has(i.Id)).ToList();
        using var gate = new SemaphoreSlim(MaxParallelDownloads);

        var tasks = candidates.Select(async item =>
        {
            await gate.WaitAsync(ct);
            try { return await CheckOneAsync(item, ct); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex) { Logger.Error("ModUpdater.Check " + item.Id, ex); return null; }
            finally { gate.Release(); }
        }).ToArray();

        foreach (var update in await Task.WhenAll(tasks))
            if (update != null) result.Add(update);

        return result.OrderBy(u => u.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    private static async Task<ModUpdate?> CheckOneAsync(ModIndexItem item, CancellationToken ct)
    {
        string? local = ModCatalog.CodeOf(item.Id);
        if (local == null) return null;

        var record = MarketplaceClient.GetInstalled(item.Id);

        // Быстрый путь без скачивания.
        if (item.Sha256.Length == 64 && record != null
            && string.Equals(record.Sha256, item.Sha256, StringComparison.OrdinalIgnoreCase))
            return null;

        var download = await MarketplaceClient.DownloadModAsync(item, ct);   // внутри проверяется sha256 из каталога
        string localHash = ModLoader.Hash(local);
        string remoteHash = ModLoader.Hash(download.Code);

        if (string.Equals(localHash, remoteHash, StringComparison.OrdinalIgnoreCase))
        {
            // Версии совпадают — запоминаем, чтобы в следующий раз проверка обошлась без скачивания.
            if (record == null || !string.Equals(record.Sha256, download.Sha256, StringComparison.OrdinalIgnoreCase))
                MarketplaceClient.RecordInstall(item.Id, download.Sha256, item.Version, item.Url);
            return null;
        }

        string localBytesHash = MarketplaceClient.Sha256Hex(Encoding.UTF8.GetBytes(local));
        bool edited = record != null && !string.Equals(record.Sha256, localBytesHash, StringComparison.OrdinalIgnoreCase);

        return new ModUpdate
        {
            Id = item.Id,
            Name = string.IsNullOrWhiteSpace(item.Name) ? item.Id : item.Name,
            Code = download.Code,
            LocalHash = localHash,
            RemoteHash = remoteHash,
            Version = item.Version,
            Url = item.Url,
            RawSha256 = download.Sha256,
            NewRisk = ModLoader.Analyze(download.Code) & ~ModLoader.Analyze(local),
            LocalEdited = edited
        };
    }

    /// Применяет обновления. Если новый код не загрузился — мод откатывается к прежней версии (см. ModCatalog.InstallAsync).
    public static async Task<int> ApplyAsync(IEnumerable<ModUpdate> updates, IWin32Window? owner = null)
    {
        int ok = 0;
        foreach (var u in updates)
        {
            if (!await ModCatalog.InstallAsync(u.Id, u.Code, owner, interactive: false)) continue;
            MarketplaceClient.RecordInstall(u.Id, u.RawSha256, u.Version, u.Url);
            ok++;
        }
        return ok;
    }

    /// Тихая проверка при запуске. Работает только если включена в настройках (Настройки → Моды)
    /// и НИЧЕГО не устанавливает сама — только возвращает список доступных обновлений.
    public static async Task<List<ModUpdate>> AutoCheckAsync()
    {
        if (!CanvasSettings.Current.AutoCheckModUpdates) return new List<ModUpdate>();
        try { return await CheckAsync(); }
        catch (Exception ex)
        {
            Logger.Error("ModUpdater.AutoCheck", ex);
            return new List<ModUpdate>();
        }
    }
}
