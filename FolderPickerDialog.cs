using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace EndlessDesktop;

/// Выбор папки обоев в стиле приложения.
/// Раньше открывался легаси-диалог Windows (FolderBrowserDialog) — прямоугольный, чужой,
/// мог спрятаться за холстом. Этот диалог: TopMost (поверх всего), без системных хуков,
/// с навигацией по дереву (My Computer → диски → папки), превью папки,
/// кнопками «Новая папка», «Обзор», «Выбрать».
public sealed class FolderPickerDialog : Form
{
    [DllImport("user32.dll")] private static extern bool ReleaseCapture();
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);

    public string SelectedPath { get; private set; }

    private static readonly string[] ImageExts = { ".jpg", ".jpeg", ".png", ".bmp", ".gif", ".webp" };

    private TextBox _path = null!;
    private ListBox _drives = null!, _folders = null!;
    private PictureBox _preview = null!;
    private Label _status = null!, _empty = null!;
    private RoundButton _ok = null!, _browse = null!, _newFolder = null!;

    private string _current = "";
    private string _selected = "";
    private readonly Stack<string> _history = new();

    public FolderPickerDialog(string? initial, IWin32Window? owner)
    {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Sx.BgDark;
        Font = Sx.FontBody;
        ShowInTaskbar = false;
        KeyPreview = true;
        // Поверх всего: диалог не зависит от системных хуков — только WinForms-события.
        TopMost = true;
        ClientSize = new Size(620, 470);

        if (!string.IsNullOrWhiteSpace(initial) && Directory.Exists(initial)) _current = initial;
        _selected = _current;
        SelectedPath = _current;

        BuildUi();
        GoTo(_current);
        DialogHelpers.ApplyRoundedCorners(this);
        DialogHelpers.EnableFadeIn(this);
    }

    private void BuildUi()
    {
        // ── Заголовок ──
        var bar = DialogHelpers.CreateTitleBar(this, Lang.Get("ChooseFolder"));
        Controls.Add(bar);

        // ── Путь + «Новая папка» + «Обзор» ──
        _path = new TextBox
        {
            ReadOnly = true,
            BackColor = Sx.InputBg,
            ForeColor = Sx.TextPrimary,
            BorderStyle = BorderStyle.None,
            Font = Sx.FontBody,
            Location = new Point(24, 44),
            Width = 420,
            Height = 30,
            TabStop = false,
        };
        Controls.Add(_path);
        _path.Paint += PathPaint;

        _newFolder = Btn(Lang.Get("NewFolder"), 130, OnNewFolder);
        _newFolder.Location = new Point(ClientSize.Width - 24 - 260 - 10, 40);
        _browse = Btn(Lang.Tr("Обзор", "Browse"), 120, OnBrowse);
        _browse.Location = new Point(ClientSize.Width - 24 - 120, 40);
        Controls.Add(_newFolder); Controls.Add(_browse);

        // ── Навигация: диски + папки ──
        var left = new Panel { Location = new Point(24, 82), Size = new Size(190, 330), BackColor = Sx.SidebarDark };
        left.Paint += (s, e) => { using var p = new Pen(Sx.BorderDark); e.Graphics.DrawRectangle(p, 0, 0, left.Width - 1, left.Height - 1); };
        var leftLbl = new Label { Text = Lang.Get("Drives"), Font = Sx.FontSmall, ForeColor = Sx.TextMuted, BackColor = Sx.SidebarDark, Location = new Point(12, 8), AutoSize = true };
        left.Controls.Add(leftLbl);
        _drives = new ListBox { Location = new Point(8, 30), Size = new Size(174, 88), BackColor = Sx.SidebarDark, ForeColor = Sx.TextPrimary, BorderStyle = BorderStyle.None, Font = Sx.FontBody };
        _drives.SelectedIndexChanged += (s, e) => { if (_drives.SelectedItem is string d) GoTo(d + "\\", pushHistory: false); };
        left.Controls.Add(_drives);

        var leftLbl2 = new Label { Text = Lang.Get("Folders"), Font = Sx.FontSmall, ForeColor = Sx.TextMuted, BackColor = Sx.SidebarDark, Location = new Point(12, 126), AutoSize = true };
        left.Controls.Add(leftLbl2);
        _folders = new ListBox { Location = new Point(8, 148), Size = new Size(174, 174), BackColor = Sx.SidebarDark, ForeColor = Sx.TextPrimary, BorderStyle = BorderStyle.None, Font = Sx.FontBody };
        _folders.SelectedIndexChanged += (s, e) => { if (_folders.SelectedItem is string f) SelectFolder(f); };
        _folders.DoubleClick += (s, e) => OpenSelected();
        left.Controls.Add(_folders);
        Controls.Add(left);

        // ── Превью выбранной папки ──
        var right = new Panel { Location = new Point(226, 82), Size = new Size(370, 330), BackColor = Sx.SidebarDark };
        right.Paint += (s, e) => { using var p = new Pen(Sx.BorderDark); e.Graphics.DrawRectangle(p, 0, 0, right.Width - 1, right.Height - 1); };
        _preview = new PictureBox { Location = new Point(12, 12), Size = new Size(346, 240), SizeMode = PictureBoxSizeMode.Zoom, BackColor = Sx.InputBg };
        right.Controls.Add(_preview);
        _status = new Label { Text = "", ForeColor = Sx.TextMuted, BackColor = Sx.SidebarDark, Font = Sx.FontSmall, Location = new Point(12, 262), AutoSize = true, MaximumSize = new Size(346, 0) };
        right.Controls.Add(_status);
        _empty = new Label { Text = Lang.Get("FolderEmpty"), ForeColor = Sx.TextMuted, BackColor = Sx.SidebarDark, Font = Sx.FontBody, Location = new Point(12, 150), AutoSize = false, Size = new Size(346, 40), TextAlign = ContentAlignment.MiddleCenter, Visible = false };
        right.Controls.Add(_empty);
        Controls.Add(right);

        // ── Кнопки выбора ──
        _ok = Btn(Lang.Get("ChooseFolder"), 150, () => { DialogResult = DialogResult.OK; Close(); });
        _ok.Variant = RoundButton.Style.Primary;
        _ok.Location = new Point(ClientSize.Width - 24 - 150, ClientSize.Height - 56);
        _browse.Click += (s, e) => { };
        var cancel = Btn(Lang.Get("Cancel"), 120, () => { DialogResult = DialogResult.Cancel; Close(); });
        cancel.Location = new Point(_ok.Left - 120 - 10, ClientSize.Height - 56);
        Controls.Add(cancel); Controls.Add(_ok);

        // RoundButton — не IButtonControl, AcceptButton не поставить; Enter обрабатывает OnKeyDown (KeyPreview=true).
        Shown += (s, e) => { _path.Focus(); };
    }

    private RoundButton Btn(string text, int w, Action onClick)
    {
        var b = new RoundButton { Text = text, Width = w, Height = 32, Font = Sx.FontBody };
        b.Click += (s, e) => onClick();
        return b;
    }

    private void PathPaint(object? sender, PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int radius = Css.CssSkin.Int("input", "border-radius", 6, tag: "input");
        using var path = Sx.Round(new Rectangle(0, 0, _path.Width - 1, _path.Height - 1), radius);
        using (var b = new SolidBrush(Sx.InputBg)) g.FillPath(b, path);
        Color border = _path.Focused ? Sx.FocusRing : Sx.BorderUi;
        using (var pen = new Pen(border)) g.DrawPath(pen, path);
        TextRenderer.DrawText(g, _path.Text, Sx.FontBody, new Rectangle(10, 0, _path.Width - 20, _path.Height),
            Sx.TextPrimary, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }

    private void GoTo(string path, bool pushHistory = true)
    {
        try
        {
            if (!Directory.Exists(path)) return;
            if (pushHistory && !string.IsNullOrEmpty(_current) && _current != path) _history.Push(_current);
            _current = path;
            _selected = path;
            _path.Text = path;
            _path.Invalidate();

            _drives.BeginUpdate();
            _drives.Items.Clear();
            foreach (var d in DriveInfo.GetDrives())
                if (d.DriveType is DriveType.Fixed or DriveType.Removable or DriveType.Network)
                    _drives.Items.Add(d.Name.TrimEnd('\\'));
            _drives.EndUpdate();

            _folders.BeginUpdate();
            _folders.Items.Clear();
            foreach (var dir in EnumerateDirs(path))
                _folders.Items.Add(Path.GetFileName(dir));
            _folders.EndUpdate();

            UpdatePreview();
        }
        catch (Exception ex)
        {
            _status.Text = ex.Message;
        }
    }

    private void SelectFolder(string name)
    {
        _selected = Path.Combine(_current, name);
        _status.Text = "";
        _empty.Visible = false;
        UpdatePreview();
    }

    private void OpenSelected()
    {
        if (_folders.SelectedItem is string f) GoTo(Path.Combine(_current, f));
    }

    private static IEnumerable<string> EnumerateDirs(string path)
    {
        string[] dirs;
        try { dirs = Directory.GetDirectories(path); }
        catch { yield break; }
        Array.Sort(dirs, (a, b) => string.Compare(Path.GetFileName(a), Path.GetFileName(b), StringComparison.OrdinalIgnoreCase));
        foreach (var d in dirs) yield return d;
    }

    private void UpdatePreview()
    {
        _preview.Image?.Dispose();
        _preview.Image = null;
        _status.Text = "";
        _empty.Visible = false;

        try
        {
            var files = Directory.EnumerateFiles(_current).Where(f => ImageExts.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase)).Take(200).ToList();
            _status.Text = Lang.Get("FilesCount", files.Count.ToString());
            if (files.Count == 0) { _empty.Visible = true; return; }
            _preview.Image = LoadThumb(files[0]);
        }
        catch (Exception ex)
        {
            _status.Text = ex.Message;
            _empty.Visible = true;
        }
    }

    private static Bitmap? LoadThumb(string file)
    {
        try
        {
            using var ms = new MemoryStream();
            using (var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                fs.CopyTo(ms, 1 << 20);
            ms.Position = 0;
            using var img = Image.FromStream(ms);
            var bmp = new Bitmap(346, 240);
            using var g = Graphics.FromImage(bmp);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(img, 0, 0, 346, 240);
            return bmp;
        }
        catch { return null; }
    }

    private void OnBrowse()
    {
        try { Process.Start("explorer.exe", _current); } catch { }
    }

    private void OnNewFolder()
    {
        using var dlg = new TextInputDialog(this, Lang.Get("NewFolderName"), Lang.Get("NewFolder"), "");
        if (dlg.ShowDialog() != DialogResult.OK || string.IsNullOrWhiteSpace(dlg.ResultText)) return;
        string name = dlg.ResultText.Trim();
        if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            DialogService.Warning(this, Lang.Get("NewFolder"), Lang.Get("FolderInvalidName", name));
            return;
        }
        try
        {
            string target = Path.Combine(_current, name);
            if (Directory.Exists(target))
            {
                DialogService.Warning(this, Lang.Get("NewFolder"), Lang.Get("FolderExists", name));
                return;
            }
            Directory.CreateDirectory(target);
            GoTo(target);
        }
        catch (Exception ex)
        {
            DialogService.Error(this, Lang.Get("NewFolder"), ex.Message);
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); return; }
        if (e.KeyCode == Keys.Back && _history.Count > 0)
        {
            string prev = _history.Pop();
            GoTo(prev, pushHistory: false);
            e.Handled = true;
            return;
        }
        if (e.KeyCode == Keys.Enter)
        {
            // Enter в любом месте диалога = «Выбрать» (кроме случая, когда Enter открывает папку в списке).
            if (!_folders.Focused && DialogResult == DialogResult.None) { DialogResult = DialogResult.OK; Close(); }
            else if (_folders.Focused) OpenSelected();
            e.Handled = true;
            return;
        }
        if (e.KeyCode == Keys.Up && _folders.Focused) { MoveFolder(-1); e.Handled = true; return; }
        if (e.KeyCode == Keys.Down && _folders.Focused) { MoveFolder(1); e.Handled = true; }
    }

    private void MoveFolder(int delta)
    {
        if (_folders.Items.Count == 0) return;
        int idx = _folders.SelectedIndex;
        if (idx < 0) idx = 0;
        else idx = Math.Clamp(idx + delta, 0, _folders.Items.Count - 1);
        _folders.SelectedIndex = idx;
        _folders.TopIndex = Math.Max(0, idx - 2);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _preview.Image?.Dispose();
        base.OnFormClosed(e);
    }
}

/// Небольшой диалог ввода текста (для «Новая папка»): поле + ОК/Отмена, в стиле приложения.
public sealed class TextInputDialog : Form
{
    public string ResultText => _input.Text;

    private TextBox _input = null!;

    public TextInputDialog(IWin32Window? owner, string title, string okText, string initial)
    {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Sx.BgDark;
        Font = Sx.FontBody;
        ShowInTaskbar = false;
        KeyPreview = true;
        TopMost = true;
        ClientSize = new Size(420, 170);

        var bar = DialogHelpers.CreateTitleBar(this, title);
        Controls.Add(bar);

        _input = new TextBox
        {
            BackColor = Sx.InputBg,
            ForeColor = Sx.TextPrimary,
            BorderStyle = BorderStyle.None,
            Font = Sx.FontBody,
            Location = new Point(24, 52),
            Width = 372,
            Height = 30,
            Text = initial,
        };
        Controls.Add(_input);
        _input.Paint += (s, e) =>
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int radius = Css.CssSkin.Int("input", "border-radius", 6, tag: "input");
            using var path = Sx.Round(new Rectangle(0, 0, _input.Width - 1, _input.Height - 1), radius);
            using (var b = new SolidBrush(Sx.InputBg)) g.FillPath(b, path);
            Color border = _input.Focused ? Sx.FocusRing : Sx.BorderUi;
            using (var pen = new Pen(border)) g.DrawPath(pen, path);
        };

        var ok = new RoundButton { Text = okText, Width = 120, Height = 34, Variant = RoundButton.Style.Primary };
        ok.Click += (s, e) => { DialogResult = DialogResult.OK; Close(); };
        ok.Location = new Point(ClientSize.Width - 24 - 120, ClientSize.Height - 52);
        var cancel = new RoundButton { Text = Lang.Get("Cancel"), Width = 110, Height = 34 };
        cancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
        cancel.Location = new Point(ok.Left - 110 - 10, ClientSize.Height - 52);
        Controls.Add(ok); Controls.Add(cancel);

        Shown += (s, e) => { _input.Focus(); _input.SelectAll(); };
        KeyDown += (s, e) =>
        {
            // RoundButton — не IButtonControl; Enter подтверждает (KeyPreview=true), Esc отменяет.
            if (e.KeyCode == Keys.Enter) { DialogResult = DialogResult.OK; Close(); e.Handled = true; }
            else if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); }
        };
        DialogHelpers.ApplyRoundedCorners(this);
        DialogHelpers.EnableFadeIn(this);
    }
}