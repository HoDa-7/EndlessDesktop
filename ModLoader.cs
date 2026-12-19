using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Scripting;
using Microsoft.CodeAnalysis.Scripting;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace EndlessDesktop;

public interface IWidgetMod
{
    string Name { get; }
    string Author { get; }
    void Draw(Graphics g, WidgetData data, Rectangle rect, float zoom);
    void Update();
}

public interface IWidgetModEditable
{
    void Edit(WidgetData data, IWin32Window owner);
}

public interface IWidgetModInfo
{
    string Description { get; }
    string Icon { get; }
    Size PreferredSize { get; }
}

/// К чему обращается код мода. Это эвристика по синтаксическому дереву, а не песочница:
/// нужна, чтобы честно предупредить пользователя перед установкой.
[Flags]
public enum ModRisk
{
    None = 0,
    Files = 1,
    Network = 2,
    Processes = 4,
    Native = 8,
    Registry = 16,
    Reflection = 32
}

public static class ModLoader
{
    private const int ScriptTimeoutMs = 20_000;   // компиляция + первый запуск (холодный Roslyn бывает медленным)
    private const int MaxCachedRunners = 64;

    private static readonly ConcurrentDictionary<string, Lazy<ScriptRunner<object>>> Runners = new();

    private static readonly HashSet<string> FileNames = new(StringComparer.Ordinal)
        { "File", "Directory", "FileStream", "StreamReader", "StreamWriter", "FileInfo", "DirectoryInfo", "FileSystemWatcher" };
    private static readonly HashSet<string> NetNames = new(StringComparer.Ordinal)
        { "HttpClient", "WebClient", "WebRequest", "HttpWebRequest", "Socket", "TcpClient", "UdpClient", "TcpListener",
          "ClientWebSocket", "HttpListener", "Dns", "Ping", "SmtpClient" };
    private static readonly HashSet<string> ProcNames = new(StringComparer.Ordinal) { "Process", "ProcessStartInfo" };
    private static readonly HashSet<string> NativeNames = new(StringComparer.Ordinal)
        { "DllImport", "DllImportAttribute", "LibraryImport", "Marshal", "NativeLibrary", "SendKeys", "SendInput",
          "keybd_event", "mouse_event", "GetAsyncKeyState", "SetWindowsHookEx" };
    private static readonly HashSet<string> RegNames = new(StringComparer.Ordinal) { "Registry", "RegistryKey" };
    private static readonly HashSet<string> ReflNames = new(StringComparer.Ordinal)
        { "Assembly", "Activator", "AssemblyLoadContext", "AppDomain" };

    public static string Hash(string code)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(code ?? "")));

    // ═══════════════════════════════════════════════════════════
    //  Компиляция
    // ═══════════════════════════════════════════════════════════

    public static async Task<IWidgetMod?> CompileModAsync(string code) => await CompileAsync(code, true);

    /// Компилирует и запускает скрипт мода В ФОНЕ.
    /// Раньше всё выполнялось в потоке интерфейса: компиляция N модов при старте подвешивала окно,
    /// а мод с бесконечным циклом вешал приложение намертво (таймаут не срабатывал).
    public static async Task<IWidgetMod?> CompileAsync(string code, bool showErrors)
    {
        try
        {
            string source = code ?? "";
            var work = Task.Run(() => GetRunner(source)());
            using var cts = new CancellationTokenSource();
            var done = await Task.WhenAny(work, Task.Delay(ScriptTimeoutMs, cts.Token));
            if (done != work)
                throw new TimeoutException(Lang.Tr("Мод компилировался или выполнялся дольше 20 секунд.",
                                                   "The mod took longer than 20 seconds to compile or run."));
            cts.Cancel();

            object result = await work;
            return result as IWidgetMod
                ?? throw new Exception(Lang.Tr("Файл мода должен заканчиваться строкой: new MyMod();",
                                               "The mod file must end with: new MyMod();"));
        }
        catch (Exception ex)
        {
            Logger.Error("ModLoader.Compile", ex);
            if (showErrors)
                DialogService.Error(null, Lang.Get("Error"), $"{Lang.Get("CompileError")}\n\n{ex.Message}");
            return null;
        }
    }

    /// Только компиляция, код мода НЕ выполняется. Безопасно вызывать до подтверждения пользователя.
    /// Результат попадает в тот же кэш, что и CompileAsync, поэтому повторно не компилируется.
    public static string? ValidateOnly(string code)
    {
        try { _ = GetRunner(code ?? ""); return null; }
        catch (Exception ex) { return ex.Message; }
    }

    public static async Task<IWidgetMod?> LoadAsync(string code, string modId)
    {
        var inner = await CompileAsync(code, false);
        return inner == null ? null : new GuardedMod(inner, modId, code);
    }

    private static ScriptRunner<object> GetRunner(string code)
    {
        string key = Hash(code);
        if (Runners.Count > MaxCachedRunners) Runners.Clear();

        var lazy = Runners.GetOrAdd(key, _ => new Lazy<ScriptRunner<object>>(
            () => BuildRunner(code), LazyThreadSafetyMode.ExecutionAndPublication));
        try { return lazy.Value; }
        catch
        {
            Runners.TryRemove(key, out _);   // Lazy запоминает исключение — не оставляем «битую» запись в кэше
            throw;
        }
    }

    private static ScriptRunner<object> BuildRunner(string code)
    {
        var options = ScriptOptions.Default
            .WithReferences(typeof(object).Assembly, typeof(Form).Assembly,
                            typeof(Graphics).Assembly, typeof(WidgetData).Assembly,
                            typeof(System.Linq.Enumerable).Assembly,
                            typeof(System.Net.Http.HttpClient).Assembly,
                            typeof(System.Text.Json.JsonSerializer).Assembly)
            .WithImports("System", "System.Collections.Generic", "System.Linq",
                         "System.Drawing", "System.Drawing.Drawing2D", "System.Globalization",
                         "System.Windows.Forms", "EndlessDesktop")
            .WithOptimizationLevel(OptimizationLevel.Release);

        var script = CSharpScript.Create(code, options);
        var errors = script.GetCompilation().GetDiagnostics()
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .Take(12)
            .Select(FormatDiagnostic)
            .ToList();

        if (errors.Count > 0) throw new Exception(string.Join("\n", errors));
        return script.CreateDelegate();
    }

    private static string FormatDiagnostic(Diagnostic d)
    {
        var pos = d.Location.GetLineSpan().StartLinePosition;
        return $"({pos.Line + 1},{pos.Character + 1}) {d.Id}: {d.GetMessage()}";
    }

    // ═══════════════════════════════════════════════════════════
    //  Анализ рисков
    // ═══════════════════════════════════════════════════════════

    public static ModRisk Analyze(string code)
    {
        var risk = ModRisk.None;
        try
        {
            var root = Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(code ?? "").GetRoot();
            foreach (var node in root.DescendantNodes())
            {
                if (node is Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax id)
                {
                    string n = id.Identifier.ValueText;
                    if (FileNames.Contains(n)) risk |= ModRisk.Files;
                    else if (NetNames.Contains(n)) risk |= ModRisk.Network;
                    else if (ProcNames.Contains(n)) risk |= ModRisk.Processes;
                    else if (NativeNames.Contains(n)) risk |= ModRisk.Native;
                    else if (RegNames.Contains(n)) risk |= ModRisk.Registry;
                    else if (ReflNames.Contains(n)) risk |= ModRisk.Reflection;
                }
                else if (node is Microsoft.CodeAnalysis.CSharp.Syntax.UsingDirectiveSyntax u && u.Name != null)
                {
                    string ns = u.Name.ToString();
                    if (ns.StartsWith("System.Net", StringComparison.Ordinal)) risk |= ModRisk.Network;
                    else if (ns.StartsWith("Microsoft.Win32", StringComparison.Ordinal)) risk |= ModRisk.Registry;
                    else if (ns.StartsWith("System.Reflection", StringComparison.Ordinal)) risk |= ModRisk.Reflection;
                    else if (ns.StartsWith("System.Runtime.InteropServices", StringComparison.Ordinal)) risk |= ModRisk.Native;
                }
            }
        }
        catch { /* анализ — подсказка, он не должен ломать установку */ }
        return risk;
    }

    public static string Describe(ModRisk risk)
    {
        var parts = new List<string>();
        if (risk.HasFlag(ModRisk.Files)) parts.Add(Lang.Tr("файлы на диске", "files on disk"));
        if (risk.HasFlag(ModRisk.Network)) parts.Add(Lang.Tr("сеть/интернет", "network/internet"));
        if (risk.HasFlag(ModRisk.Processes)) parts.Add(Lang.Tr("запуск программ", "starting programs"));
        if (risk.HasFlag(ModRisk.Native)) parts.Add(Lang.Tr("системные вызовы/ввод", "native calls/input"));
        if (risk.HasFlag(ModRisk.Registry)) parts.Add(Lang.Tr("реестр Windows", "Windows registry"));
        if (risk.HasFlag(ModRisk.Reflection)) parts.Add(Lang.Tr("загрузка кода/рефлексия", "code loading/reflection"));
        return string.Join(", ", parts);
    }
}

public sealed class ModInfo
{
    public string Id = "";
    public string Name = "";
    public string Author = "";
    public string Description = "";
    public string Icon = "";
    public Size PreferredSize = new(220, 150);
    public string Code = "";
    public string Hash = "";
    public bool Editable;
    public string? Error;
    public ModRisk Risk;
}

public static class ModCatalog
{
    private const int MaxParallelCompiles = 3;

    // Словарь целиком подменяется после скана. Раньше его очищали и наполняли по одному моду
    // с await между шагами: в это время Find()/CodeOf() возвращали null, и виджеты
    // «навсегда» пропускали перезагрузку изменённого мода.
    private static volatile Dictionary<string, ModInfo> _mods = new(StringComparer.OrdinalIgnoreCase);
    private static readonly SemaphoreSlim ScanGate = new(1, 1);
    private static readonly SemaphoreSlim CompileGate = new(MaxParallelCompiles, MaxParallelCompiles);
    private static int _version;

    public static int Version => Volatile.Read(ref _version);
    public static string Folder => AppPaths.Mods;
    public static IReadOnlyList<ModInfo> All
        => _mods.Values.OrderBy(m => m.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    public static event Action? Changed;

    public static string ResolveIndexUrl() => MarketplaceClient.ResolveIndexUrl();
    public static void EnsureFolder() => AppPaths.Init();
    public static string PathOf(string id) => AppPaths.ModFile(id);

    public static bool Has(string id) => id != null && _mods.TryGetValue(id, out var m) && m.Error == null;
    public static ModInfo? Find(string id) => id != null && _mods.TryGetValue(id, out var m) ? m : null;
    public static string? CodeOf(string id) => id != null && _mods.TryGetValue(id, out var m) ? m.Code : null;

    public static string MakeId(string url, string name) => MarketplaceClient.MakeId(url, name);

    // ═══════════════════════════════════════════════════════════
    //  Скан папки mods
    // ═══════════════════════════════════════════════════════════

    public static async Task ScanAsync()
    {
        await ScanGate.WaitAsync();
        try
        {
            EnsureFolder();

            string[] files;
            try { files = Directory.GetFiles(Folder, "*.cs"); }
            catch (Exception ex) { Logger.Error("ModCatalog.Scan", ex); return; }

            var previous = _mods;
            var tasks = files
                .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                .Select(f => LoadInfoAsync(f, previous))
                .ToArray();
            var infos = await Task.WhenAll(tasks);

            var fresh = new Dictionary<string, ModInfo>(StringComparer.OrdinalIgnoreCase);
            foreach (var info in infos) fresh[info.Id] = info;

            _mods = fresh;
            Interlocked.Increment(ref _version);   // версия растёт ПОСЛЕ подмены — виджеты увидят уже готовые данные
        }
        finally { ScanGate.Release(); }

        Changed?.Invoke();
    }

    private static async Task<ModInfo> LoadInfoAsync(string file, Dictionary<string, ModInfo> previous)
    {
        string id = Path.GetFileNameWithoutExtension(file);
        var info = new ModInfo { Id = id, Name = id };
        try
        {
            info.Code = await File.ReadAllTextAsync(file);
            info.Hash = ModLoader.Hash(info.Code);

            // Код не менялся — не компилируем заново (F5, закрытие настроек и т.п. стали мгновенными).
            if (previous.TryGetValue(id, out var old) && old.Error == null && old.Hash == info.Hash) return old;

            await CompileGate.WaitAsync();
            try
            {
                var instance = await ModLoader.CompileAsync(info.Code, false);
                if (instance == null) info.Error = Lang.Tr("ошибка компиляции", "compile failed");
                else
                {
                    info.Name = SafeStr(() => instance.Name, id);
                    info.Author = SafeStr(() => instance.Author, "");
                    info.Editable = instance is IWidgetModEditable;
                    info.Risk = ModLoader.Analyze(info.Code);
                    if (instance is IWidgetModInfo meta)
                    {
                        info.Description = SafeStr(() => meta.Description, "");
                        string icon = SafeStr(() => meta.Icon, "");
                        info.Icon = string.IsNullOrWhiteSpace(icon) ? "" : icon;
                        try
                        {
                            var size = meta.PreferredSize;
                            if (size.Width > 0 && size.Height > 0) info.PreferredSize = size;
                        }
                        catch { }
                    }
                }
            }
            finally { CompileGate.Release(); }
        }
        catch (Exception ex) { info.Error = ex.Message; Logger.Error("ModCatalog.Scan " + id, ex); }
        return info;
    }

    private static string SafeStr(Func<string?> get, string fallback)
    {
        try { return get() ?? fallback; }
        catch { return fallback; }
    }

    public static async Task<IWidgetMod?> CreateAsync(string id)
    {
        var info = Find(id);
        if (info == null || info.Error != null) return null;
        return await ModLoader.LoadAsync(info.Code, id);
    }

    // ═══════════════════════════════════════════════════════════
    //  Установка / сохранение / удаление
    // ═══════════════════════════════════════════════════════════

    /// Установка из магазина. Порядок важен:
    /// 1) компиляция БЕЗ запуска → 2) подтверждение пользователя → 3) запись → 4) проверка запуска (с откатом).
    public static async Task<bool> InstallAsync(string id, string code, IWin32Window? owner = null, bool interactive = true)
    {
        string? previousCode = null;
        string path = "";
        try
        {
            if (!AppPaths.IsSafeId(id))
                throw new InvalidDataException(Lang.Tr("Недопустимый идентификатор мода: ", "Invalid mod id: ") + id);
            EnsureFolder();
            path = PathOf(id);

            string? err = await Task.Run(() => ModLoader.ValidateOnly(code));
            if (err != null) throw new Exception(err);

            if (interactive && !ConfirmInstall(id, code, owner)) return false;

            if (File.Exists(path)) previousCode = await File.ReadAllTextAsync(path);
            await AppPaths.WriteAtomicAsync(path, code);
            await ScanAsync();

            var info = Find(id);
            if (info == null || info.Error != null)
            {
                string reason = info?.Error ?? Lang.Tr("мод не загрузился", "the mod did not load");
                await RollbackAsync(path, previousCode);
                throw new Exception(reason);
            }
            return true;
        }
        catch (Exception ex)
        {
            Logger.Error("ModCatalog.Install " + id, ex);
            if (interactive)
                DialogService.Error(owner, Lang.Get("Error"), ex.Message);
            return false;
        }
    }

    private static async Task RollbackAsync(string path, string? previousCode)
    {
        try
        {
            if (previousCode != null) await AppPaths.WriteAtomicAsync(path, previousCode);
            else if (File.Exists(path)) File.Delete(path);
        }
        catch (Exception ex) { Logger.Error("ModCatalog.Rollback", ex); }
        await ScanAsync();
    }

    private static bool ConfirmInstall(string id, string code, IWin32Window? owner)
    {
        var risk = ModLoader.Analyze(code);
        string text = Lang.Tr(
            "Мод выполняется внутри приложения с его правами — это не песочница.\nСтавь только из доверенных источников.",
            "A mod runs inside the app with its permissions — this is not a sandbox.\nInstall only from sources you trust.");

        if (risk != ModRisk.None)
            text += "\n\n! " + Lang.Tr("Код обращается к: ", "The code uses: ") + ModLoader.Describe(risk) + ".";
        text += $"\n\nID: {id}\n\n" + Lang.Tr("Установить?", "Install?");

        return DialogService.Confirm(owner, Lang.Get("Warning"), text,
            risk == ModRisk.None ? DialogService.Kind.Question : DialogService.Kind.Warning);
    }

    /// Сохранение из редактора: пишем даже с ошибками, чтобы можно было исправить.
    public static async Task SaveLocalAsync(string id, string code)
    {
        EnsureFolder();
        await AppPaths.WriteAtomicAsync(PathOf(id), code);
        await ScanAsync();
    }

    public static async Task DeleteAsync(string id)
    {
        try
        {
            string path = PathOf(id);
            if (File.Exists(path)) File.Delete(path);
            MarketplaceClient.Forget(id);
        }
        catch (Exception ex) { Logger.Error("ModCatalog.Delete", ex); }
        await ScanAsync();
    }

    public static WidgetData CreateWidget(string id, float x, float y)
    {
        var info = Find(id);
        return new WidgetData
        {
            // Для встроенных (часы/погода/система) тип нужен окну настроек виджета.
            Type = BuiltinMods.TypeFor(id) ?? "CustomMod",
            ModId = id,
            X = x,
            Y = y,
            W = info?.PreferredSize.Width ?? 220,
            H = info?.PreferredSize.Height ?? 150
        };
    }
}

/// Не песочница, а защита от кривого мода: ловим ошибки и отключаем после серии сбоев.
public sealed class GuardedMod : IWidgetMod, IWidgetModEditable, IWidgetModInfo
{
    private const int MaxFailStreak = 5;

    private volatile IWidgetMod? _inner;
    private readonly string _modId;
    private string _codeHash;
    private int _version;
    private int _failStreak;
    private volatile bool _recompiling;
    private bool _updating;
    // Сериализует мутации _failStreak/_version/_codeHash/_recompiling между UI-потоком (Draw/Update/TryEdit)
    // и фоновым Task.Run перезапуска: раньше поля писались из двух потоков без синхронизации.
    private readonly object _stateLock = new();

    public bool Disabled { get; private set; }
    public string? Error { get; private set; }
    public bool HasEditor => _inner is IWidgetModEditable;

    public GuardedMod(IWidgetMod inner, string modId, string code)
    {
        _inner = inner;
        _modId = modId ?? "";
        _codeHash = ModLoader.Hash(code ?? "");
        _version = ModCatalog.Version;
    }

    public string Name
    {
        get
        {
            try { return _inner?.Name ?? Fallback; }
            catch { return Fallback; }
        }
    }

    public string Author
    {
        get
        {
            try { return _inner?.Author ?? ""; }
            catch { return ""; }
        }
    }

    private string Fallback => _modId.Length > 0 ? _modId : Lang.Tr("мод", "mod");

    public void Draw(Graphics g, WidgetData data, Rectangle rect, float zoom)
    {
        if (Disabled) { DrawBlocked(g, rect, zoom); return; }
        MaybeReload();

        var m = _inner;
        if (m == null) { DrawBlocked(g, rect, zoom); return; }

        // Мод мог бы оставить после себя изменённые Transform/Clip/SmoothingMode и испортить отрисовку
        // всего холста — возвращаем состояние Graphics в любом случае.
        var state = g.Save();
        try
        {
            m.Draw(g, data, rect, zoom);
            _failStreak = 0;
        }
        catch (Exception ex)
        {
            g.Restore(state);
            state = g.Save();
            Fail(ex, "Draw", data);
            DrawBlocked(g, rect, zoom);
        }
        finally { g.Restore(state); }
    }

    public void Update()
    {
        if (Disabled || _updating) return;
        MaybeReload();

        var m = _inner;
        if (m == null) return;

        _updating = true;
        try { m.Update(); _failStreak = 0; }
        catch (Exception ex) { Fail(ex, "Update", null); }
        finally { _updating = false; }
    }

    public void Edit(WidgetData data, IWin32Window owner) => TryEdit(data, owner);

    public bool TryEdit(WidgetData data, IWin32Window owner)
    {
        if (_inner is not IWidgetModEditable e) return false;
        try { e.Edit(data, owner); _failStreak = 0; return true; }
        catch (Exception ex) { Fail(ex, "Edit", data); return true; }
    }

    public string Description { get { try { return (_inner as IWidgetModInfo)?.Description ?? ""; } catch { return ""; } } }
    public string Icon { get { try { return (_inner as IWidgetModInfo)?.Icon ?? ""; } catch { return ""; } } }
    public Size PreferredSize { get { try { return (_inner as IWidgetModInfo)?.PreferredSize ?? new Size(220, 150); } catch { return new Size(220, 150); } } }

    private void Fail(Exception ex, string where, WidgetData? data)
    {
        bool trip;
        lock (_stateLock)
        {
            _failStreak++;
            trip = _failStreak >= MaxFailStreak && !Disabled;
            if (trip) { Disabled = true; Error = ex.Message; }
        }
        Logger.Error($"Mod.{where} {(_modId.Length > 0 ? _modId : Name)}", ex);
        if (trip && data != null)
            data.LoadError = Lang.Tr("Мод отключён после повторяющихся ошибок.", "The mod was disabled after repeated errors.");
    }

    private void MaybeReload()
    {
        if (_modId.Length == 0) return;

        int ver = ModCatalog.Version;
        string? code;
        string hash;
        lock (_stateLock)
        {
            if (_recompiling) return;
            if (ver == _version) return;

            code = ModCatalog.CodeOf(_modId);
            _version = ver;
            if (code == null) return;

            hash = ModLoader.Hash(code);
            if (hash == _codeHash) return;
            _codeHash = hash;
            _recompiling = true;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                var fresh = await ModLoader.CompileAsync(code, false);
                if (fresh != null)
                {
                    _inner = fresh;
                    lock (_stateLock) { Disabled = false; _failStreak = 0; Error = null; }
                }
            }
            catch (Exception ex)
            {
                lock (_stateLock) { Error = ex.Message; }
                Logger.Error("Mod.Reload " + _modId, ex);
            }
            finally { lock (_stateLock) { _recompiling = false; } }
        });
    }

    private static readonly Font BlockedTitle = new("Segoe UI", 11f, FontStyle.Bold, GraphicsUnit.Pixel);
    private static readonly Font BlockedSub = new("Segoe UI", 9f, FontStyle.Regular, GraphicsUnit.Pixel);

    private void DrawBlocked(Graphics g, Rectangle r, float zoom)
    {
        if (r.Width < 8 || r.Height < 8) return;
        var old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        using (var path = new GraphicsPath())
        {
            int rad = Math.Max(2, (int)(8 * zoom));
            int d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();

            using var bg = new SolidBrush(Disabled ? Color.FromArgb(210, 90, 30, 30) : Color.FromArgb(200, 60, 60, 68));
            g.FillPath(bg, path);
            using var pen = new Pen(Color.FromArgb(90, 255, 255, 255), 1f);
            g.DrawPath(pen, path);
        }

        using var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter };
        using var white = new SolidBrush(Color.White);
        using var dim = new SolidBrush(Color.FromArgb(200, 255, 255, 255));

        // Шрифты фиксированного размера (раньше два новых Font создавались на каждый кадр).
        // Размер текста при масштабе подгоняется матрицей, а не пересозданием шрифта.
        float scale = Math.Clamp(zoom, 0.6f, 2.5f);
        var state = g.Save();
        try
        {
            g.TranslateTransform(r.X + r.Width / 2f, r.Y + r.Height / 2f);
            g.ScaleTransform(scale, scale);
            float w = r.Width / scale, h = r.Height / scale;

            g.DrawString(Name, BlockedTitle, white,
                new RectangleF(-w / 2, -h * 0.38f, w, h * 0.34f), fmt);
            g.DrawString(Disabled ? (Error ?? Lang.Tr("отключён", "disabled")) : Lang.Tr("ошибка отрисовки", "draw error"), BlockedSub, dim,
                new RectangleF(-w / 2 + 4, h * 0.02f, w - 8, h * 0.34f), fmt);
        }
        finally { g.Restore(state); }

        g.SmoothingMode = old;
    }
}

public static class ModGuard
{
    public static bool HasEditor(IWidgetMod? mod)
        => mod is GuardedMod g ? g.HasEditor : mod is IWidgetModEditable;

    public static bool TryEdit(WidgetData w, IWin32Window owner)
    {
        if (w.CachedMod is GuardedMod g) return g.TryEdit(w, owner);
        if (w.CachedMod is IWidgetModEditable e) { e.Edit(w, owner); return true; }
        return false;
    }
}
