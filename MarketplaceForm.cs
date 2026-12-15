using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace EndlessDesktop;

/// Магазин модов: поиск, статусы «установлен / есть обновление», установка, обновление, удаление.
/// Сеть и разбор каталога вынесены в MarketplaceClient.
public class MarketplaceForm : Form
{
    /// Виджет, который нужно положить на холст (если пользователь нажал «Добавить»).
    public WidgetData? ResultWidget { get; private set; }

    private sealed class Entry
    {
        public ModIndexItem Item = null!;
        public bool Installed, UpdateAvailable;
        public string? LocalError;
        public override string ToString() => Item.Name;
    }

    private sealed class BufferedListBox : ListBox
    {
        public BufferedListBox()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }
    }

    private static readonly Font EmojiFont = new("Segoe UI Semibold", 15f, FontStyle.Bold, GraphicsUnit.Pixel);
    private static readonly Color Warn = Color.FromArgb(240, 170, 60);
    private static readonly Color Good = Color.FromArgb(110, 210, 140);

    private readonly CancellationTokenSource _cts = new();
    private CancellationTokenSource? _loadCts;

    private readonly ModernTextBox _search = new();
    private readonly BufferedListBox _list = new();
    private readonly RoundButton _refresh = new(), _primary = new(), _update = new(), _remove = new();
    private readonly Label _title = new(), _meta = new(), _tags = new(), _note = new(), _status = new(), _count = new();
    private readonly TextBox _desc = new();

    private List<Entry> _all = new();
    private MarketplaceCatalog? _catalog;
    private bool _busy, _closing;

    public MarketplaceForm()
    {
        Text = Lang.Get("Marketplace");
        FormBorderStyle = FormBorderStyle.None;
        Size = new Size(900, 600);
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Sx.BgDark;
        Font = Sx.FontBody;
        TopMost = true;
        ShowInTaskbar = false;
        KeyPreview = true;
        DialogHelpers.EnableFadeIn(this);

        BuildLeft(out var left);
        BuildRight(out var right);

        var body = new Panel { Dock = DockStyle.Fill, BackColor = Sx.BgDark };
        body.Controls.Add(right);
        body.Controls.Add(left);
        Controls.Add(body);
        Controls.Add(DialogHelpers.CreateTitleBar(this, Lang.Get("Marketplace")));

        Load += async (s, e) => { DialogHelpers.ApplyRoundedCorners(this); await LoadAsync(); };
        FormClosing += (s, e) => { _closing = true; _cts.Cancel(); };
        KeyDown += OnFormKeyDown;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _cts.Dispose(); _loadCts?.Dispose(); }
        base.Dispose(disposing);
    }

    // ═══════════════════════════════════════════════════════════
    //  Построение интерфейса
    // ═══════════════════════════════════════════════════════════

    private void BuildLeft(out Panel left)
    {
        left = new Panel { Dock = DockStyle.Left, Width = 330, BackColor = Sx.CardDark };

        var top = new Panel { Dock = DockStyle.Top, Height = 56, BackColor = Sx.CardDark, Padding = new Padding(12, 12, 12, 8) };
        _refresh.Text = Lang.Get("Refresh");
        _refresh.Width = 84;
        _refresh.Dock = DockStyle.Right;
        _refresh.Click += async (s, e) => await LoadAsync();

        _search.Dock = DockStyle.Fill;
        _search.Inner.PlaceholderText = Lang.Tr("Поиск модов…  (Ctrl+F)", "Search mods…  (Ctrl+F)");
        _search.Inner.TextChanged += (s, e) => ApplyFilter();
        _search.Inner.KeyDown += (s, e) =>
        {
            if (e.KeyCode == Keys.Down && _list.Items.Count > 0) { _list.Focus(); e.Handled = true; }
        };

        var gap = new Panel { Dock = DockStyle.Right, Width = 8, BackColor = Sx.CardDark };
        top.Controls.Add(_search);
        top.Controls.Add(gap);
        top.Controls.Add(_refresh);

        _count.Dock = DockStyle.Bottom;
        _count.Height = 26;
        _count.TextAlign = ContentAlignment.MiddleLeft;
        _count.Padding = new Padding(14, 0, 0, 0);
        _count.ForeColor = Sx.TextMuted;
        _count.Font = Sx.FontSmall;
        _count.BackColor = Sx.CardDark;

        _list.Dock = DockStyle.Fill;
        _list.BackColor = Sx.CardDark;
        _list.ForeColor = Sx.TextPrimary;
        _list.BorderStyle = BorderStyle.None;
        _list.IntegralHeight = false;
        _list.DrawMode = DrawMode.OwnerDrawFixed;
        _list.ItemHeight = 54;
        _list.DrawItem += DrawEntry;
        _list.SelectedIndexChanged += (s, e) => ShowDetails();
        _list.DoubleClick += async (s, e) => await PrimaryAsync();
        _list.KeyDown += async (s, e) =>
        {
            if (e.KeyCode == Keys.Enter) { e.Handled = e.SuppressKeyPress = true; await PrimaryAsync(); }
        };

        left.Controls.Add(_list);
        left.Controls.Add(_count);
        left.Controls.Add(top);
    }

    private void BuildRight(out Panel right)
    {
        right = new Panel { Dock = DockStyle.Fill, BackColor = Sx.BgDark, Padding = new Padding(24, 18, 24, 12) };

        _title.Font = Sx.FontHeader;
        _title.ForeColor = Sx.TextPrimary;
        _title.AutoEllipsis = true;
        _title.Location = new Point(24, 18);
        _title.Size = new Size(500, 34);

        _meta.Font = Sx.FontSmall;
        _meta.ForeColor = Sx.TextMuted;
        _meta.AutoEllipsis = true;
        _meta.Location = new Point(24, 56);
        _meta.Size = new Size(500, 20);

        _tags.Font = Sx.FontSmall;
        _tags.ForeColor = Sx.Accent;
        _tags.AutoEllipsis = true;
        _tags.Location = new Point(24, 78);
        _tags.Size = new Size(500, 20);

        _desc.Multiline = true;
        _desc.ReadOnly = true;
        _desc.BorderStyle = BorderStyle.None;
        _desc.BackColor = Sx.BgDark;
        _desc.ForeColor = Sx.TextPrimary;
        _desc.Font = Sx.FontBody;
        _desc.ScrollBars = ScrollBars.Vertical;
        _desc.TabStop = false;
        _desc.Location = new Point(24, 110);
        _desc.Size = new Size(500, 220);
        _desc.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

        _note.Font = Sx.FontSmall;
        _note.ForeColor = Sx.TextMuted;
        _note.Location = new Point(24, 338);
        _note.Size = new Size(500, 52);

        _primary.Variant = RoundButton.Style.Primary;
        _primary.Size = new Size(190, 40);
        _primary.Location = new Point(24, 404);
        _primary.Click += async (s, e) => await PrimaryAsync();

        _update.Size = new Size(120, 40);
        _update.Location = new Point(224, 404);
        _update.Text = Lang.Tr("Обновить", "Update");
        _update.Click += async (s, e) => await UpdateSelectedAsync();

        _remove.Variant = RoundButton.Style.Danger;
        _remove.Size = new Size(110, 40);
        _remove.Location = new Point(354, 404);
        _remove.Text = Lang.Get("Delete");
        _remove.Click += async (s, e) => await RemoveSelectedAsync();

        _status.Font = Sx.FontSmall;
        _status.ForeColor = Sx.TextMuted;
        _status.Location = new Point(24, 458);
        _status.Size = new Size(500, 100);

        right.Controls.AddRange(new Control[] { _title, _meta, _tags, _desc, _note, _primary, _update, _remove, _status });
    }

    private void OnFormKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape) { Close(); e.Handled = true; }
        else if (e.Control && e.KeyCode == Keys.F) { _search.Inner.Focus(); _search.Inner.SelectAll(); e.Handled = true; }
        else if (e.KeyCode == Keys.F5) { _ = LoadAsync(); e.Handled = true; }
    }

    // ═══════════════════════════════════════════════════════════
    //  Загрузка каталога
    // ═══════════════════════════════════════════════════════════

    private async Task LoadAsync()
    {
        _loadCts?.Cancel();
        _loadCts?.Dispose();
        _loadCts = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token);
        var token = _loadCts.Token;

        SetBusy(true);
        _status.ForeColor = Sx.TextMuted;
        _status.Text = Lang.Get("Loading");
        _refresh.Enabled = false;

        try
        {
            var catalog = await MarketplaceClient.LoadCatalogAsync(token);
            if (_closing || token.IsCancellationRequested) return;

            _catalog = catalog;
            _all = catalog.Items.Select(i => new Entry { Item = i }).ToList();
            RefreshStates();
            ApplyFilter();

            if (catalog.FromCache)
            {
                _status.ForeColor = Warn;
                _status.Text = Lang.Tr("Нет связи с каталогом — показана сохранённая копия.\n", "Catalog unreachable — showing the saved copy.\n")
                               + (catalog.NetworkError ?? "");
            }
            else
            {
                _status.Text = catalog.SourceUrl;
            }
        }
        catch (OperationCanceledException) when (_closing || token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            Logger.Error("Marketplace.Load", ex);
            _all.Clear();
            ApplyFilter();
            _status.ForeColor = Sx.Danger;
            _status.Text = Lang.Tr("Каталог недоступен: ", "Catalog unavailable: ") + ex.Message + "\n"
                         + Lang.Tr("Проверьте адрес: Настройки → Моды или файл marketplace.txt рядом с exe.",
                                   "Check the address: Settings → Mods, or marketplace.txt next to the exe.");
        }
        finally
        {
            if (!_closing) { _refresh.Enabled = true; SetBusy(false); }
        }
    }

    private void RefreshStates()
    {
        foreach (var e in _all)
        {
            var local = ModCatalog.Find(e.Item.Id);
            e.Installed = local != null && local.Error == null;
            e.LocalError = local?.Error;
            e.UpdateAvailable = e.Installed && IsUpdateAvailable(e.Item, local!);
        }
    }

    /// Обновление известно без скачивания только если каталог публикует sha256.
    private static bool IsUpdateAvailable(ModIndexItem item, ModInfo local)
    {
        if (item.Sha256.Length != 64) return false;
        var record = MarketplaceClient.GetInstalled(item.Id);
        if (record != null) return !string.Equals(record.Sha256, item.Sha256, StringComparison.OrdinalIgnoreCase);

        string localHash = MarketplaceClient.Sha256Hex(Encoding.UTF8.GetBytes(local.Code));
        return !string.Equals(localHash, item.Sha256, StringComparison.OrdinalIgnoreCase);
    }

    private void ApplyFilter()
    {
        string selectedId = (_list.SelectedItem as Entry)?.Item.Id ?? "";
        string q = _search.Inner.Text.Trim();

        IEnumerable<Entry> view = _all;
        if (q.Length > 0)
        {
            view = _all.Where(e =>
                Contains(e.Item.Name, q) || Contains(e.Item.Author, q) || Contains(e.Item.Id, q) ||
                Contains(e.Item.Description, q) || e.Item.Tags.Any(t => Contains(t, q)));
        }

        var items = view.OrderBy(e => e.Item.Name, StringComparer.CurrentCultureIgnoreCase).ToList();

        _list.BeginUpdate();
        _list.Items.Clear();
        foreach (var e in items) _list.Items.Add(e);
        int idx = items.FindIndex(e => string.Equals(e.Item.Id, selectedId, StringComparison.OrdinalIgnoreCase));
        _list.SelectedIndex = idx >= 0 ? idx : (items.Count > 0 ? 0 : -1);
        _list.EndUpdate();

        _count.Text = q.Length > 0 ? $"{items.Count} / {_all.Count}" : _all.Count.ToString();
        ShowDetails();
    }

    private static bool Contains(string? text, string q)
        => !string.IsNullOrEmpty(text) && text.Contains(q, StringComparison.CurrentCultureIgnoreCase);

    // ═══════════════════════════════════════════════════════════
    //  Отрисовка списка и карточки
    // ═══════════════════════════════════════════════════════════

    private void DrawEntry(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= _list.Items.Count) return;
        var entry = (Entry)_list.Items[e.Index];
        var g = e.Graphics;
        var b = e.Bounds;
        bool selected = (e.State & DrawItemState.Selected) != 0;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;

        using (var bg = new SolidBrush(Sx.CardDark)) g.FillRectangle(bg, b);
        var card = new RectangleF(b.X + 6, b.Y + 3, b.Width - 12, b.Height - 6);
        if (selected)
        {
            using var sel = new SolidBrush(Sx.SelectedItem);
            ModKit.FillRound(g, sel, card, 12f);
            using var bar = new SolidBrush(Sx.Accent);
            ModKit.FillRound(g, bar, new RectangleF(card.X + 3, card.Y + 12, 3, card.Height - 24), 1.5f);
        }

        const TextFormatFlags flags = TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter | TextFormatFlags.Left;

        UiIcons.Monogram(g, new RectangleF(b.X + 16, b.Y + 8, 38, 38), entry.Item.Name, Sx.Accent, EmojiFont, Sx.TextPrimary);

        // Статус — подписью в «таблетке»: без эмодзи и значков.
        string badge = entry.LocalError != null ? Lang.Tr("Ошибка", "Error")
                     : entry.UpdateAvailable ? Lang.Tr("Обновление", "Update")
                     : entry.Installed ? Lang.Tr("Установлен", "Added") : "";
        Color badgeColor = entry.LocalError != null ? Sx.Danger : entry.UpdateAvailable ? Warn : Good;
        int badgeW = 0;
        if (badge.Length > 0)
        {
            badgeW = TextRenderer.MeasureText(badge, Sx.FontSmall).Width + 16;
            var pill = new RectangleF(card.Right - badgeW - 8, b.Y + (b.Height - 20) / 2f, badgeW, 20);
            using (var pb = new SolidBrush(Color.FromArgb(42, badgeColor))) ModKit.FillRound(g, pb, pill, 10f);
            TextRenderer.DrawText(g, badge, Sx.FontSmall, Rectangle.Round(pill), badgeColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            badgeW += 12;
        }

        TextRenderer.DrawText(g, entry.Item.Name, Sx.FontBodyBold,
            new Rectangle(b.X + 64, b.Y + 8, b.Width - 64 - badgeW - 16, 20), Sx.TextPrimary, flags);

        string sub = string.IsNullOrWhiteSpace(entry.Item.Author) ? entry.Item.Id : entry.Item.Author;
        if (entry.Item.Version.Length > 0) sub += "  ·  v" + entry.Item.Version;
        TextRenderer.DrawText(g, sub, Sx.FontSmall,
            new Rectangle(b.X + 64, b.Y + 29, b.Width - 64 - badgeW - 16, 18), Sx.TextMuted, flags);
    }

    private void ShowDetails()
    {
        if (_list.SelectedItem is not Entry entry)
        {
            _title.Text = _all.Count == 0 ? Lang.Tr("Каталог пуст", "The catalog is empty") : "";
            _meta.Text = _tags.Text = _note.Text = "";
            _desc.Text = "";
            _primary.Visible = _update.Visible = _remove.Visible = false;
            return;
        }

        var m = entry.Item;
        _title.Text = $"{m.Icon}  {m.Name}";

        var meta = new List<string>();
        if (!string.IsNullOrWhiteSpace(m.Author)) meta.Add(m.Author);
        meta.Add(m.Id);
        if (m.Version.Length > 0) meta.Add("v" + m.Version);
        _meta.Text = string.Join("  ·  ", meta);
        _tags.Text = m.Tags.Count > 0 ? string.Join("   ", m.Tags.Select(t => "#" + t)) : "";

        string desc = string.IsNullOrWhiteSpace(m.Description) ? m.Url : m.Description;
        _desc.Text = desc.Replace("\r\n", "\n").Replace("\n", Environment.NewLine);

        var note = new StringBuilder();
        if (entry.LocalError != null) note.AppendLine("" + Lang.Tr("Установленная версия не загружается: ", "The installed version fails to load: ") + entry.LocalError);
        note.Append(m.Sha256.Length == 64
            ? Lang.Tr("SHA-256 файла проверяется при установке.", "The file's SHA-256 is verified on install.")
            : Lang.Tr("Каталог не публикует SHA-256 — целостность файла не проверяется.", "The catalog has no SHA-256 — file integrity is not verified."));
        _note.ForeColor = entry.LocalError != null ? Sx.Danger : Sx.TextMuted;
        _note.Text = note.ToString();

        _primary.Visible = true;
        _primary.Text = entry.Installed ? "" + Lang.Tr("Добавить на холст", "Add to canvas") : "" + Lang.Get("Install");
        _update.Visible = entry.Installed && entry.UpdateAvailable;
        _remove.Visible = entry.Installed || entry.LocalError != null;
        _primary.Enabled = _update.Enabled = _remove.Enabled = !_busy;
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        _primary.Enabled = _update.Enabled = _remove.Enabled = !busy;
    }

    // ═══════════════════════════════════════════════════════════
    //  Действия
    // ═══════════════════════════════════════════════════════════

    private async Task PrimaryAsync()
    {
        if (_busy || _list.SelectedItem is not Entry entry) return;

        if (!entry.Installed)
        {
            if (!await DownloadAndInstallAsync(entry)) return;
        }
        if (_closing) return;

        ResultWidget = ModCatalog.CreateWidget(entry.Item.Id, 0, 0);
        DialogResult = DialogResult.OK;
        Close();
    }

    private async Task UpdateSelectedAsync()
    {
        if (_busy || _list.SelectedItem is not Entry entry) return;
        await DownloadAndInstallAsync(entry);
    }

    /// Скачать → проверить хэш → подтвердить → записать → запомнить. Возвращает true при успехе.
    private async Task<bool> DownloadAndInstallAsync(Entry entry)
    {
        var m = entry.Item;
        SetBusy(true);
        _status.ForeColor = Sx.TextMuted;
        _status.Text = Lang.Get("Loading") + "  " + m.Url;

        try
        {
            var download = await MarketplaceClient.DownloadModAsync(m, _cts.Token);
            if (_closing) return false;

            if (!await ModCatalog.InstallAsync(m.Id, download.Code, this, interactive: true))
            {
                _status.Text = "";
                return false;
            }

            MarketplaceClient.RecordInstall(m.Id, download.Sha256, m.Version, m.Url);
            RefreshStates();
            _list.Invalidate();
            if (!_closing) _status.Text = "" + Lang.Tr("Установлено: ", "Installed: ") + m.Name;
            return true;
        }
        catch (OperationCanceledException) when (_closing) { return false; }
        catch (Exception ex)
        {
            Logger.Error("Marketplace.Install " + m.Id, ex);
            if (!_closing)
            {
                _status.ForeColor = Sx.Danger;
                _status.Text = ex.Message;
                DialogService.Error(this, Lang.Get("Error"), ex.Message);
            }
            return false;
        }
        finally
        {
            if (!_closing) { SetBusy(false); ShowDetails(); }
        }
    }

    private async Task RemoveSelectedAsync()
    {
        if (_busy || _list.SelectedItem is not Entry entry) return;

        string text = Lang.Tr(
            $"Удалить мод «{entry.Item.Name}»?\nВиджеты этого мода на холсте перестанут работать.",
            $"Remove the mod \"{entry.Item.Name}\"?\nIts widgets on the canvas will stop working.");
        if (!DialogService.Confirm(this, Lang.Get("Warning"), text, DialogService.Kind.Warning)) return;

        SetBusy(true);
        try
        {
            await ModCatalog.DeleteAsync(entry.Item.Id);
            RefreshStates();
            _list.Invalidate();
        }
        finally
        {
            if (!_closing) { SetBusy(false); ShowDetails(); }
        }
    }
}
