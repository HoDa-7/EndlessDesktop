using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace EndlessDesktop;

/// Одна команда палитры. Group — заголовок секции, Key — подсказка клавиш, Icon — значок.
public sealed record PaletteCommand(string Title, string Subtitle, Action Action)
{
    public string Group { get; init; } = "";
    public string Key { get; init; } = "";
    public UiIcon? Icon { get; init; }
}

/// Палитра команд в общем стиле приложения: заголовок, поиск с иконкой, сгруппированный список,
/// подсказки клавиш справа и футер с навигацией. Раньше это был «голый» ListBox без рамки и анимации.
public class CommandPaletteForm : Form
{
    private readonly List<PaletteCommand> _all;
    private readonly List<object> _view = new();          // строки списка: заголовок секции (string) или команда
    private readonly TextField _search = new();
    private readonly ListBox _list = new();
    private bool _ran;

    public CommandPaletteForm(List<PaletteCommand> commands)
    {
        _all = commands ?? new List<PaletteCommand>();

        FormBorderStyle = FormBorderStyle.None;
        Size = new Size(680, 480);
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Sx.BgDark;
        Font = Sx.FontBody;
        KeyPreview = true;
        ShowInTaskbar = false;
        DoubleBuffered = true;

        var title = DialogHelpers.CreateTitleBar(this, Lang.Tr("Палитра команд", "Command palette"));

        var head = new Panel { Dock = DockStyle.Top, Height = 62, BackColor = Sx.BgDark, Padding = new Padding(18, 12, 18, 8) };
        _search.Dock = DockStyle.Fill;
        _search.Placeholder = Lang.Tr("Найти команду…", "Type a command…");
        _search.TextChanged += (s, e) => Refill();
        _search.Box.KeyDown += SearchKeyDown;
        head.Controls.Add(_search);

        _list.Dock = DockStyle.Fill;
        _list.BackColor = Sx.BgDark;
        _list.ForeColor = Sx.TextPrimary;
        _list.BorderStyle = BorderStyle.None;
        _list.DrawMode = DrawMode.OwnerDrawFixed;
        _list.ItemHeight = 46;
        _list.IntegralHeight = false;
        _list.DrawItem += DrawRow;
        _list.DoubleClick += (s, e) => Run();
        _list.KeyDown += ListKeyDown;
        _list.TabStop = false;

        var foot = new Panel { Dock = DockStyle.Bottom, Height = 38, BackColor = Sx.SidebarDark };
        foot.Paint += (s, e) => { using var p = new Pen(Sx.BorderDark); e.Graphics.DrawLine(p, 0, 0, foot.Width, 0); };
        foot.Controls.Add(new Label
        {
            Text = Lang.Tr("↑↓ — выбор     Enter — выполнить     Esc — закрыть",
                           "↑↓ select      Enter run      Esc close"),
            Font = Sx.FontSmall, ForeColor = Sx.TextMuted, BackColor = Sx.SidebarDark,
            AutoSize = true, Location = new Point(18, 11)
        });

        Controls.Add(_list);
        Controls.Add(head);
        Controls.Add(foot);
        Controls.Add(title);

        Load += (s, e) =>
        {
            DialogHelpers.ApplyRoundedCorners(this);
            Refill();
            _search.Box.Focus();
        };
        KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) Close(); };
        DialogHelpers.EnableFadeIn(this);
    }

    // ═══════════════════════════════════════════════════════════
    //  Список
    // ═══════════════════════════════════════════════════════════

    private void SearchKeyDown(object? sender, KeyEventArgs e)
    {
        switch (e.KeyCode)
        {
            case Keys.Down: MoveSelection(1); e.Handled = e.SuppressKeyPress = true; break;
            case Keys.Up: MoveSelection(-1); e.Handled = e.SuppressKeyPress = true; break;
            case Keys.Enter: Run(); e.Handled = e.SuppressKeyPress = true; break;
            case Keys.Escape: Close(); break;
        }
    }

    private void ListKeyDown(object? sender, KeyEventArgs e)
    {
        switch (e.KeyCode)
        {
            case Keys.Enter: Run(); e.Handled = e.SuppressKeyPress = true; break;
            case Keys.Escape: Close(); break;
            case Keys.Back:
                // Продолжаем печатать в поиске, не возвращаясь мышью.
                _search.Box.Focus();
                _search.Box.SelectionStart = _search.Text.Length;
                _search.Box.SelectionLength = 0;
                e.Handled = true;
                break;
        }
    }

    private void MoveSelection(int delta)
    {
        if (_list.Items.Count == 0) return;
        int i = _list.SelectedIndex;
        for (int step = 0; step < _list.Items.Count; step++)
        {
            i = Math.Clamp(i + delta, 0, _list.Items.Count - 1);
            if (_list.Items[i] is PaletteCommand) { _list.SelectedIndex = i; return; }
            if (i == 0 || i == _list.Items.Count - 1) return;
        }
    }

    private void Refill()
    {
        string q = _search.Text.Trim().ToLowerInvariant();
        var matched = _all.Where(c => q.Length == 0 || (c.Title + " " + c.Subtitle + " " + c.Group).ToLowerInvariant().Contains(q)).ToList();

        _view.Clear();
        _list.BeginUpdate();
        _list.Items.Clear();
        foreach (var group in matched.GroupBy(c => c.Group))
        {
            if (!string.IsNullOrEmpty(group.Key))
            {
                _view.Add(group.Key);                 // заголовок секции
                _list.Items.Add(group.Key);
            }
            foreach (var c in group)
            {
                _view.Add(c);
                _list.Items.Add(c);
            }
        }
        if (_view.Count == 0)
        {
            _view.Add(Lang.Tr("Ничего не найдено", "No matches"));
            _list.Items.Add(_view[^1]);
            _empty = true;
        }
        else _empty = false;
        _list.EndUpdate();

        int first = _view.FindIndex(x => x is PaletteCommand);
        _list.SelectedIndex = first >= 0 ? first : 0;
    }

    private bool _empty;

    // ═══════════════════════════════════════════════════════════
    //  Отрисовка
    // ═══════════════════════════════════════════════════════════

    private void DrawRow(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= _view.Count) return;
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        using (var bg = new SolidBrush(Sx.BgDark)) g.FillRectangle(bg, e.Bounds);

        // Заголовок группы — мелкий текст с отступом.
        if (_view[e.Index] is string header)
        {
            bool muted = _empty;
            TextRenderer.DrawText(g, header.ToUpperInvariant(), Sx.FontSmall,
                new Rectangle(22, e.Bounds.Y + 8, _list.Width - 44, e.Bounds.Height - 8),
                muted ? Sx.TextMuted : Color.FromArgb(150, Sx.Accent),
                TextFormatFlags.Left | TextFormatFlags.Bottom | TextFormatFlags.EndEllipsis);
            return;
        }

        var cmd = (PaletteCommand)_view[e.Index];
        bool selected = (e.State & DrawItemState.Selected) != 0;

        if (selected)
        {
            using var path = Sx.Round(new Rectangle(8, e.Bounds.Y + 2, _list.Width - 16, e.Bounds.Height - 6), Sx.Radius);
            using var b = new SolidBrush(Sx.SelectedItem);
            g.FillPath(b, path);
            using var ab = new SolidBrush(Sx.Accent);
            g.FillRectangle(ab, 10, e.Bounds.Y + 10, 3, e.Bounds.Height - 22);
        }

        int left = 22;
        // Иконка команды (если задана) — в круге.
        if (cmd.Icon is { } icon)
        {
            var ir = new Rectangle(22, e.Bounds.Y + 11, 24, 24);
            using (var ib = new SolidBrush(selected ? Color.FromArgb(60, Sx.Accent) : Sx.CardDark))
                ModKit.FillRound(g, ib, ir, 8);
            UiIcons.Draw(g, icon, ir, selected ? Sx.Accent : Sx.TextMuted);
            left = 56;
        }

        int right = _list.Width - 22;
        // Подсказка клавиш — «чипом» справа.
        if (!string.IsNullOrEmpty(cmd.Key))
        {
            var keySize = TextRenderer.MeasureText(cmd.Key, Sx.FontSmall);
            var keyRect = new Rectangle(right - keySize.Width - 16, e.Bounds.Y + 13, keySize.Width + 16, 20);
            using (var kb = new SolidBrush(Sx.InputBg)) ModKit.FillRound(g, kb, keyRect, 6);
            TextRenderer.DrawText(g, cmd.Key, Sx.FontSmall, keyRect, Sx.TextMuted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            right = keyRect.Left - 10;
        }

        TextRenderer.DrawText(g, cmd.Title, Sx.FontBodyBold,
            new Rectangle(left, e.Bounds.Y + 5, Math.Max(20, right - left), 20), Sx.TextPrimary,
            TextFormatFlags.Left | TextFormatFlags.EndEllipsis);

        if (!string.IsNullOrEmpty(cmd.Subtitle))
            TextRenderer.DrawText(g, cmd.Subtitle, Sx.FontSmall,
                new Rectangle(left, e.Bounds.Y + 25, Math.Max(20, right - left), 16), Sx.TextMuted,
                TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
    }

    private void Run()
    {
        if (_ran) return;
        if (_list.SelectedItem is not PaletteCommand cmd) return;
        _ran = true;
        Close();

        // Команда выполняется уже после закрытия палитры, но ошибка не теряется в логе.
        try { cmd.Action(); }
        catch (Exception ex)
        {
            Logger.Error("Palette.Run", ex);
            DialogService.Error(this.Owner ?? this, Lang.Tr("Не удалось выполнить команду", "The command failed"), ex.Message);
        }
    }
}
