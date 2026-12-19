using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace EndlessDesktop;

public class ModEditorForm : Form
{
    private const string Template = @"using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using EndlessDesktop;

public sealed class MyWidget : IWidgetMod
{
    public string Name => ""My Widget"";
    public string Author => ""Me"";

    public void Update()
    {
        // вызывается раз в секунду
    }

    public void Draw(Graphics g, WidgetData data, Rectangle r, float zoom)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;

        using var bg = new SolidBrush(data.BgColor);
        g.FillRectangle(bg, r);

        using var pen = new Pen(data.AccentColor, Math.Max(1f, 2 * zoom));
        g.DrawRectangle(pen, r.X + 2, r.Y + 2, r.Width - 4, r.Height - 4);

        using var brush = new SolidBrush(data.TextColor);
        using var font = new Font(""Segoe UI"", Math.Max(8f, r.Height * 0.2f), FontStyle.Bold, GraphicsUnit.Pixel);
        using var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString(""Hello!"", font, brush, r, fmt);
    }
}
new MyWidget();
";

    public string? CreatedModId { get; private set; }

    private readonly ListBox _list = new();
    private readonly TextBox _code = new();
    private readonly ListBox _errors = new();
    private readonly Label _status = new();
    private readonly TextField _newName = new() { Width = 180, Placeholder = "my-new-mod" };
    private readonly string? _focusId;
    private bool _dirty, _loading, _revertingSelection;
    private string? _currentId;

    public ModEditorForm(string? focusId = null)
    {
        _focusId = focusId;
        Text = "Редактор модов";
        FormBorderStyle = FormBorderStyle.None;
        Size = new Size(1000, 660);
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Sx.BgDark;
        Font = Sx.FontBody;
        TopMost = true;
        ShowInTaskbar = false;
        KeyPreview = true;
        DialogHelpers.EnableFadeIn(this);

        var left = new Panel { Dock = DockStyle.Left, Width = 240, BackColor = Sx.SidebarDark, Padding = new Padding(10) };

        _list.Dock = DockStyle.Fill;
        _list.BackColor = Sx.SidebarDark;
        _list.ForeColor = Sx.TextPrimary;
        _list.BorderStyle = BorderStyle.None;
        _list.Font = Sx.FontBody;
        _list.IntegralHeight = false;
        _list.SelectedIndexChanged += (s, e) => OnSelectionChanged();

        var newBtn = Btn("Новый мод", NewMod);
        newBtn.Dock = DockStyle.Bottom;
        newBtn.Height = 34;

        _newName.Dock = DockStyle.Bottom;
        _newName.Height = 30;

        left.Controls.Add(_list);
        left.Controls.Add(_newName);
        left.Controls.Add(newBtn);

        var right = new Panel { Dock = DockStyle.Fill, BackColor = Sx.BgDark, Padding = new Padding(10, 10, 14, 10) };

        var toolbar = new Panel { Dock = DockStyle.Top, Height = 42, BackColor = Sx.BgDark };
        var validate = Btn("Проверить", async () => await ValidateAsync()); validate.Width = 120; validate.Location = new Point(0, 4);
        var save = Btn(Lang.Get("Save"), async () => await SaveAsync(false)); save.Width = 120; save.Location = new Point(130, 4);
        var saveAdd = Btn("Сохранить + добавить", async () => await SaveAsync(true)); saveAdd.Width = 190; saveAdd.Location = new Point(260, 4);
        saveAdd.Variant = RoundButton.Style.Primary;
        var open = Btn("Папка", () => { try { Process.Start("explorer.exe", ModCatalog.Folder); } catch { } });
        open.Width = 110; open.Location = new Point(460, 4);
        toolbar.Controls.AddRange(new Control[] { validate, save, saveAdd, open });

        _code.Dock = DockStyle.Fill;
        _code.Multiline = true;
        _code.AcceptsTab = true;
        _code.WordWrap = false;
        _code.ScrollBars = ScrollBars.Both;
        _code.BackColor = Color.FromArgb(24, 24, 30);
        _code.ForeColor = Color.FromArgb(220, 224, 232);
        _code.Font = new Font(Sx.FontFamilyMono, 10.5f);
        _code.BorderStyle = BorderStyle.None;
        _code.TextChanged += (s, e) => { if (!_loading) _dirty = true; };
        _code.KeyDown += (s, e) =>
        {
            if (e.Control && e.KeyCode == Keys.S) { _ = SaveAsync(false); e.SuppressKeyPress = true; }
        };

        _errors.Dock = DockStyle.Bottom;
        _errors.Height = 110;
        _errors.BackColor = Sx.CardDark;
        _errors.ForeColor = Color.FromArgb(255, 150, 150);
        _errors.BorderStyle = BorderStyle.None;
        _errors.Font = new Font(Sx.FontFamilyMono, 9.5f);
        _errors.IntegralHeight = false;

        _status.Dock = DockStyle.Bottom;
        _status.Height = 24;
        _status.ForeColor = Sx.TextMuted;
        _status.Font = Sx.FontSmall;
        _status.TextAlign = ContentAlignment.MiddleLeft;

        right.Controls.Add(_code);
        right.Controls.Add(_errors);
        right.Controls.Add(_status);
        right.Controls.Add(toolbar);

        var split = new Panel { Dock = DockStyle.Fill };
        split.Controls.Add(right);
        split.Controls.Add(left);

        Controls.Add(split);
        Controls.Add(DialogHelpers.CreateTitleBar(this, "Редактор модов"));

        Load += async (s, e) =>
        {
            DialogHelpers.ApplyRoundedCorners(this);
            await RefreshListAsync();
            SelectFocus();
        };
        KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) Close(); };
        FormClosing += (s, e) =>
        {
            if (_dirty && !DialogService.Confirm(this, Lang.Get("Warning"),
                    Lang.Tr("Есть несохранённые изменения. Закрыть без сохранения?",
                            "There are unsaved changes. Close without saving?"),
                    DialogService.Kind.Warning)) e.Cancel = true;
        };
    }

    private static RoundButton Btn(string text, Action onClick)
    {
        var b = new RoundButton { Text = text, Width = 150, Height = 32 };
        b.Click += (s, e) => onClick();
        return b;
    }

    private sealed class Row
    {
        public ModInfo Info = null!;
        public override string ToString() => Info.Name + (Info.Error != null ? "   (!)" : "");
    }

    private async Task RefreshListAsync()
    {
        await ModCatalog.ScanAsync();
        _list.BeginUpdate();
        _list.Items.Clear();
        foreach (var m in ModCatalog.All) _list.Items.Add(new Row { Info = m });
        _list.EndUpdate();
        _status.Text = $"{ModCatalog.All.Count} модов · {ModCatalog.Folder}";
    }

    private void SelectFocus()
    {
        if (_focusId == null)
        {
            if (_list.Items.Count > 0) _list.SelectedIndex = 0;
            return;
        }

        for (int i = 0; i < _list.Items.Count; i++)
            if (((Row)_list.Items[i]).Info.Id.Equals(_focusId, StringComparison.OrdinalIgnoreCase))
            { _list.SelectedIndex = i; return; }

        if (_list.Items.Count > 0) _list.SelectedIndex = 0;
    }

    /// Переключение мода с несохранёнными правками раньше молча затирало текст.
    private void OnSelectionChanged()
    {
        if (_revertingSelection) return;

        if (_dirty && _currentId != null && _list.SelectedItem is Row next
            && !next.Info.Id.Equals(_currentId, StringComparison.OrdinalIgnoreCase))
        {
            if (!DialogService.Confirm(this, Lang.Get("Warning"),
                    Lang.Tr($"В «{_currentId}» есть несохранённые изменения. Отбросить их?",
                            $"There are unsaved changes in \u201c{_currentId}\u201d. Discard them?"),
                    DialogService.Kind.Warning))
            {
                _revertingSelection = true;
                try { SelectById(_currentId); }
                finally { _revertingSelection = false; }
                return;
            }
        }
        LoadSelected();
    }

    private void LoadSelected()
    {
        if (_list.SelectedItem is not Row row) return;
        _loading = true;
        _code.Text = row.Info.Code;
        _loading = false;
        _dirty = false;
        _currentId = row.Info.Id;
        _errors.Items.Clear();
        if (row.Info.Error != null) _errors.Items.Add(row.Info.Error);
        _status.Text = row.Info.Id;
    }

    private async Task ValidateAsync()
    {
        _status.Text = "Проверка…";
        string? err = await Task.Run(() => ModLoader.ValidateOnly(_code.Text));
        _errors.Items.Clear();
        if (err == null)
        {
            _errors.Items.Add("Ошибок компиляции не найдено.");
            _status.Text = "Синтаксис корректен.";
        }
        else
        {
            foreach (var line in err.Split('\n')) _errors.Items.Add(line.Trim());
            _status.Text = "Есть ошибки компиляции.";
        }
    }

    private async Task SaveAsync(bool andAdd)
    {
        if (_list.SelectedItem is not Row row)
        {
        DialogService.Info(this, Lang.Get("Info"), Lang.Tr("Выбери мод слева или создай новый.",
            "Pick a mod on the left or create a new one."));
            return;
        }

        string id = row.Info.Id;
        try
        {
            await ModCatalog.SaveLocalAsync(id, _code.Text);
            _dirty = false;
            await RefreshListAsync();
            SelectById(id);
            _status.Text = $"Сохранено: {id}. Виджеты обновятся автоматически.";

            if (andAdd)
            {
                CreatedModId = id;
                DialogResult = DialogResult.OK;
                Close();
            }
        }
        catch (Exception ex)
        {
            Logger.Error("ModEditor.Save", ex);
            _errors.Items.Clear();
            _errors.Items.Add(ex.Message);
            _status.Text = "Ошибка сохранения.";
        }
    }

    private void SelectById(string id)
    {
        for (int i = 0; i < _list.Items.Count; i++)
            if (((Row)_list.Items[i]).Info.Id.Equals(id, StringComparison.OrdinalIgnoreCase))
            { _list.SelectedIndex = i; return; }
    }

    private async void NewMod()
    {
        string raw = _newName.Text.Trim();
        if (raw.Length == 0) { _status.Text = "Введите имя нового мода."; return; }

        var sb = new StringBuilder();
        foreach (char c in raw.ToLowerInvariant())
            sb.Append(char.IsLetterOrDigit(c) || c == '-' ? c : '-');
        string id = ("custom." + sb.ToString()).Trim('-');

        if (!AppPaths.IsSafeId(id)) { _status.Text = "Недопустимое имя мода."; return; }
        if (ModCatalog.Find(id) != null) { _status.Text = $"Мод «{id}» уже существует — выберите другое имя."; return; }   // раньше он молча перезаписывался шаблоном

        try
        {
            await ModCatalog.SaveLocalAsync(id, Template);
            await RefreshListAsync();
            SelectById(id);
            _newName.Text = "";
            _status.Text = $"Создан {id}.cs — правь код и жми «Сохранить».";
        }
        catch (Exception ex)
        {
            Logger.Error("ModEditor.New", ex);
            _status.Text = ex.Message;
        }
    }
}
