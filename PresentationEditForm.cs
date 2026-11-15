using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows.Forms;

namespace EndlessDesktop;

public class PresentationEditForm : Form
{
    public StickyNote ResultNote { get; private set; } = null!;
    private StickyNote _note;
    private CanvasPanel _canvas;
    private bool _isSaved = false;

    private ModernSearchCombo _cmbFont = null!;
    private ModernNumeric _numSize = null!;
    private ColorSwatch _swColor = null!;
    private FormatButton _btnBold = null!, _btnItalic = null!, _btnUnderline = null!;
    private FormatButton _btnAlignLeft = null!, _btnAlignCenter = null!, _btnAlignRight = null!;

    public PresentationEditForm(StickyNote note)
    {
        _note = note.CloneNote();
        FormBorderStyle = FormBorderStyle.None;
        Size = new Size(950, 650); 
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Sx.BgDark;
        Font = Sx.FontBody;
        TopMost = true;

        DialogHelpers.EnableFadeIn(this);

        var scroll = new CustomScrollPanel { Dock = DockStyle.Fill, BackColor = Sx.BgDark, Padding = new Padding(20) };
        _canvas = new CanvasPanel { Width = 2000, Height = 2000, BackColor = Sx.InputBg };
        _canvas.LoadFromJson(_note.Rtf);
        _canvas.SelectionChanged += () => UpdateToolbar();
        scroll.Content.Controls.Add(_canvas);

        var toolbar = new Panel { Dock = DockStyle.Top, Height = 50, BackColor = Sx.SidebarDark };
        
        int x = 15, y = 9;

        _cmbFont = new ModernSearchCombo { Width = 140, Location = new Point(x, y) };
        var fonts = FontFamily.Families.Select(f => f.Name).ToArray();
        _cmbFont.SetItems(fonts);
        _cmbFont.Text = "Segoe UI";
        _cmbFont.TextChanged += (s, e) => ApplyFont();
        
        _numSize = new ModernNumeric(8, 144) { Width = 60, Location = new Point(x += 150, y), Value = 14 };
        _numSize.ValueChanged += (s, e) => ApplyFont();

        _btnBold = new FormatButton { Glyph = "\uE8DD", Location = new Point(x += 70, y) };
        _btnBold.Click += (s, e) => ToggleStyle(FontStyle.Bold);

        _btnItalic = new FormatButton { Glyph = "\uE8DB", Location = new Point(x += 32, y) };
        _btnItalic.Click += (s, e) => ToggleStyle(FontStyle.Italic);

        _btnUnderline = new FormatButton { Glyph = "\uE8DC", Location = new Point(x += 32, y) };
        _btnUnderline.Click += (s, e) => ToggleStyle(FontStyle.Underline);

        _swColor = new ColorSwatch { Width = 30, Location = new Point(x += 40, y + 2) };
        _swColor.SelectedColor = Color.White;
        _swColor.Click += (s, e) =>
        {
            using var dlg = new ModernColorDialog { Color = _swColor.SelectedColor };
            if (dlg.ShowDialog(this) != DialogResult.OK) return;
            _swColor.SelectedColor = dlg.Color;
            _swColor.Invalidate();
            ApplyColor();
        };

        _btnAlignLeft = new FormatButton { Glyph = "\uE8E4", Location = new Point(x += 50, y) };
        _btnAlignLeft.Click += (s, e) => ApplyAlignment(HorizontalAlignment.Left);

        _btnAlignCenter = new FormatButton { Glyph = "\uE8E3", Location = new Point(x += 32, y) };
        _btnAlignCenter.Click += (s, e) => ApplyAlignment(HorizontalAlignment.Center);

        _btnAlignRight = new FormatButton { Glyph = "\uE8E2", Location = new Point(x += 32, y) };
        _btnAlignRight.Click += (s, e) => ApplyAlignment(HorizontalAlignment.Right);

        var btnAddText = new RoundButton { Text = Lang.Get("AddText"), Width = 90, Height = 32, Location = new Point(x += 60, y) };
        btnAddText.Click += (s, e) => _canvas.AddText();

        var btnAddImage = new RoundButton { Text = Lang.Get("AddImage"), Width = 90, Height = 32, Location = new Point(x += 100, y) };
        btnAddImage.Click += (s, e) => {
            using var dlg = new OpenFileDialog { Filter = "Images|*.jpg;*.png;*.bmp" };
            if (dlg.ShowDialog() == DialogResult.OK) _canvas.AddImage(dlg.FileName);
        };

        var btnDelete = new RoundButton { Text = Lang.Get("Delete"), Width = 90, Height = 32, Location = new Point(x += 100, y) };
        btnDelete.Click += (s, e) => _canvas.DeleteSelected();

        toolbar.Controls.AddRange(new Control[] { _cmbFont, _numSize, _btnBold, _btnItalic, _btnUnderline, _swColor, _btnAlignLeft, _btnAlignCenter, _btnAlignRight, btnAddText, btnAddImage, btnDelete });

        var footer = DialogHelpers.CreateFooter(
            this,
            onSave: () =>
            {
                _canvas.StopEditing();
                _note.Rtf = _canvas.SaveToJson();
                _note.Text = "Presentation Slide";
                _note.CachedObjects = null;
                ResultNote = _note;
                _isSaved = true;
                DialogResult = DialogResult.OK;
                Close();
            },
            onReset: () => _canvas.Clear());

        var titleBar = DialogHelpers.CreateTitleBar(this, Lang.Get("PresentationEditor"));

        Controls.Add(scroll);
        Controls.Add(footer);
        Controls.Add(toolbar);
        Controls.Add(titleBar);

        Load += (s, e) => DialogHelpers.ApplyRoundedCorners(this);
        Resize += (s, e) => DialogHelpers.ApplyRoundedCorners(this);
        FormClosed += (s, e) => { if (!_isSaved) _canvas.DisposeResources(); };
    }

    private void UpdateToolbar()
    {
        if (_canvas.ActiveEditor != null)
        {
            var editor = _canvas.ActiveEditor;
            if (editor.SelectionFont != null)
            {
                _cmbFont.Text = editor.SelectionFont.Name;
                _numSize.Value = (decimal)editor.SelectionFont.Size;
                _btnBold.Checked = editor.SelectionFont.Bold;
                _btnItalic.Checked = editor.SelectionFont.Italic;
                _btnUnderline.Checked = editor.SelectionFont.Underline;
            }
            _swColor.SelectedColor = editor.SelectionColor;
            _swColor.Invalidate();
            
            _btnAlignLeft.Checked = editor.SelectionAlignment == HorizontalAlignment.Left;
            _btnAlignCenter.Checked = editor.SelectionAlignment == HorizontalAlignment.Center;
            _btnAlignRight.Checked = editor.SelectionAlignment == HorizontalAlignment.Right;
        }
        else if (_canvas.SelectedObject != null && _canvas.SelectedObject.Type == "Text")
        {
            var obj = _canvas.SelectedObject;
            _cmbFont.Text = obj.FontName ?? "Segoe UI";
            _numSize.Value = (decimal)obj.FontSize;
            _btnBold.Checked = obj.IsBold;
            _btnItalic.Checked = obj.IsItalic;
            _btnUnderline.Checked = obj.IsUnderline;
            _swColor.SelectedColor = Color.FromArgb(obj.ColorArgb);
            _swColor.Invalidate();
            
            _btnAlignLeft.Checked = obj.Alignment == 0;
            _btnAlignCenter.Checked = obj.Alignment == 1;
            _btnAlignRight.Checked = obj.Alignment == 2;
        }
    }

    private void ApplyFont()
    {
        if (_canvas.ActiveEditor != null)
        {
            var editor = _canvas.ActiveEditor;
            if (editor.SelectionFont != null)
            {
                var currentStyle = editor.SelectionFont.Style;
                editor.SelectionFont = new Font(_cmbFont.Text ?? "Segoe UI", (float)_numSize.Value, currentStyle);
            }
        }
        else if (_canvas.SelectedObject != null && _canvas.SelectedObject.Type == "Text")
        {
            var obj = _canvas.SelectedObject;
            obj.FontName = _cmbFont.Text ?? "Segoe UI";
            obj.FontSize = (float)_numSize.Value;
            _canvas.RefreshCanvas();
        }
    }

    private void ToggleStyle(FontStyle style)
    {
        if (_canvas.ActiveEditor != null)
        {
            var editor = _canvas.ActiveEditor;
            if (editor.SelectionFont != null)
            {
                var currentStyle = editor.SelectionFont.Style;
                var newStyle = currentStyle ^ style;
                editor.SelectionFont = new Font(editor.SelectionFont, newStyle);
            }
        }
        else if (_canvas.SelectedObject != null && _canvas.SelectedObject.Type == "Text")
        {
            var obj = _canvas.SelectedObject;
            if (style == FontStyle.Bold) obj.IsBold = !obj.IsBold;
            if (style == FontStyle.Italic) obj.IsItalic = !obj.IsItalic;
            if (style == FontStyle.Underline) obj.IsUnderline = !obj.IsUnderline;
            _canvas.RefreshCanvas();
        }
        UpdateToolbar();
    }

    private void ApplyColor()
    {
        if (_canvas.ActiveEditor != null)
        {
            _canvas.ActiveEditor.SelectionColor = _swColor.SelectedColor;
        }
        else if (_canvas.SelectedObject != null && _canvas.SelectedObject.Type == "Text")
        {
            _canvas.SelectedObject.ColorArgb = _swColor.SelectedColor.ToArgb();
            _canvas.RefreshCanvas();
        }
    }

    private void ApplyAlignment(HorizontalAlignment align)
    {
        if (_canvas.ActiveEditor != null)
        {
            _canvas.ActiveEditor.SelectionAlignment = align;
        }
        else if (_canvas.SelectedObject != null && _canvas.SelectedObject.Type == "Text")
        {
            _canvas.SelectedObject.Alignment = (int)align;
            _canvas.RefreshCanvas();
        }
        UpdateToolbar();
    }
}

public class CanvasPanel : Panel
{
    public event Action? SelectionChanged;
    public RichTextBox? ActiveEditor { get; private set; }
    public SlideObject? SelectedObject => _selectedObject;

    private List<SlideObject> _objects = new();
    private SlideObject? _selectedObject;
    private Control? _selectedControl;
    private SlideObject? _editingObject = null;

    private bool _isResizing = false;
    private Point _resizeStartMouse;
    private Size _resizeStartSize;
    private Point _dragMouseStart;
    private Point _dragControlStart;

    private static string ImagesFolder => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Images");

    public CanvasPanel() 
    { 
        DoubleBuffered = true; 
        AllowDrop = true;
        if (!Directory.Exists(ImagesFolder)) Directory.CreateDirectory(ImagesFolder);
        Click += (s, e) => { if (ActiveEditor == null) { _selectedObject = null; RefreshCanvas(); } };
    }

    public void DisposeResources()
    {
        StopEditing();
        foreach (var obj in _objects) obj.CachedBitmap?.Dispose();
        _objects.Clear();
        foreach (Control c in Controls)
        {
            if (c is PictureBox pb) pb.Image = null;
            c.Dispose();
        }
        Controls.Clear();
    }

    public void Clear() { DisposeResources(); RefreshCanvas(); }
    
    public void AddText() 
    {
        _objects.Add(new SlideObject { Type = "Text", Content = "Новый текст", X = 50, Y = 50 });
        RefreshCanvas();
    }
    
    public void AddImage(string path)
    {
        try
        {
            string ext = Path.GetExtension(path);
            string fileName = $"img_{Guid.NewGuid().ToString("N").Substring(0, 8)}{ext}";
            string destPath = Path.Combine(ImagesFolder, fileName);
            
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read))
            using (var img = Image.FromStream(fs))
            {
                img.Save(destPath, System.Drawing.Imaging.ImageFormat.Png);
            }

            _objects.Add(new SlideObject { Type = "Image", Content = fileName, X = 100, Y = 100, W = 200, H = 200 });
            RefreshCanvas();
        }
        catch (Exception ex) { MessageBox.Show("Ошибка: " + ex.Message); }
    }
    
    public void DeleteSelected()
    {
        if (_selectedObject != null) 
        { 
            _selectedObject.CachedBitmap?.Dispose();
            _objects.Remove(_selectedObject); 
            _selectedObject = null;
            RefreshCanvas(); 
        }
    }

    public string SaveToJson() => JsonSerializer.Serialize(_objects);

    public void LoadFromJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json) || !json.TrimStart().StartsWith("[")) return;
        try { _objects = JsonSerializer.Deserialize<List<SlideObject>>(json) ?? new(); } catch { _objects = new(); }
        RefreshCanvas();
    }

    public void StartInlineEdit(SlideObject obj, Control originalControl)
    {
        if (ActiveEditor != null) StopEditing();

        _editingObject = obj;
        ActiveEditor = new RichTextBox
        {
            Bounds = originalControl.Bounds,
            Text = obj.Content,
            Font = new Font(obj.FontName ?? "Segoe UI", obj.FontSize, GetFontStyle(obj)),
            ForeColor = Color.FromArgb(obj.ColorArgb),
            BackColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle,
            ScrollBars = RichTextBoxScrollBars.None
        };

        ActiveEditor.LostFocus += (s, e) => StopEditing();
        ActiveEditor.KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) StopEditing(); };
        ActiveEditor.SelectionAlignment = (HorizontalAlignment)obj.Alignment;

        originalControl.Visible = false;
        Controls.Add(ActiveEditor);
        ActiveEditor.BringToFront();
        ActiveEditor.Focus();
        SelectionChanged?.Invoke();
    }

    public void StopEditing()
    {
        if (ActiveEditor == null || _editingObject == null) return;

        var obj = _editingObject;
        obj.Content = ActiveEditor.Text;
        
        if (ActiveEditor.SelectionFont != null)
        {
            obj.FontName = ActiveEditor.SelectionFont.Name;
            obj.FontSize = ActiveEditor.SelectionFont.Size;
            obj.IsBold = ActiveEditor.SelectionFont.Bold;
            obj.IsItalic = ActiveEditor.SelectionFont.Italic;
            obj.IsUnderline = ActiveEditor.SelectionFont.Underline;
        }
        obj.ColorArgb = ActiveEditor.SelectionColor.ToArgb();
        obj.Alignment = (int)ActiveEditor.SelectionAlignment;

        ActiveEditor.Dispose();
        ActiveEditor = null;
        _editingObject = null;
        
        RefreshCanvas();
        SelectionChanged?.Invoke();
    }

    public void RefreshCanvas()
    {
        if (ActiveEditor != null) StopEditing();

        foreach (Control c in Controls)
        {
            if (c is PictureBox pb) pb.Image = null;
            c.Dispose();
        }
        Controls.Clear();
        _selectedControl = null;

        foreach (var obj in _objects)
        {
            Control c;
            if (obj.Type == "Text")
            {
                var lbl = new Label
                {
                    Text = obj.Content,
                    Bounds = new Rectangle(obj.X, obj.Y, obj.W, obj.H),
                    Font = new Font(obj.FontName ?? "Segoe UI", obj.FontSize, GetFontStyle(obj)),
                    ForeColor = Color.FromArgb(obj.ColorArgb),
                    BackColor = Color.Transparent,
                    TextAlign = GetAlignment(obj.Alignment)
                };
                lbl.MouseDoubleClick += (s, e) => StartInlineEdit(obj, lbl);
                c = lbl;
            }
            else
            {
                if (obj.CachedBitmap == null)
                {
                    string path = Path.Combine(ImagesFolder, obj.Content);
                    if (File.Exists(path))
                    {
                        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read);
                        using var img = Image.FromStream(fs);
                        obj.CachedBitmap = new Bitmap(img);
                    }
                }
                c = new PictureBox { Image = obj.CachedBitmap, SizeMode = PictureBoxSizeMode.Zoom };
            }

            c.Bounds = new Rectangle(obj.X, obj.Y, obj.W, obj.H);
            
            c.Paint += (s, e) => {
                if (obj != _selectedObject) return;
                using var brush = new SolidBrush(Color.FromArgb(150, Sx.Accent));
                e.Graphics.FillPolygon(brush, new[] {
                    new Point(c.Width, c.Height - 15),
                    new Point(c.Width, c.Height),
                    new Point(c.Width - 15, c.Height)
                });
            };

            c.MouseDown += (s, e) => {
                if (e.Button != MouseButtons.Left || ActiveEditor != null) return;

                if (_selectedObject != obj)
                {
                    _objects.Remove(obj);
                    _objects.Add(obj); 
                }

                if (obj == _selectedObject && e.X > c.Width - 15 && e.Y > c.Height - 15)
                {
                    _isResizing = true;
                    _resizeStartMouse = Cursor.Position;
                    _resizeStartSize = new Size(obj.W, obj.H);
                    c.Capture = true;
                    return;
                }

                _selectedObject = obj;
                _selectedControl = c;
                c.BringToFront();
                c.Capture = true;
                c.Cursor = Cursors.SizeAll;
                
                _dragMouseStart = Cursor.Position;
                _dragControlStart = c.Location;
                
                c.Invalidate();
                SelectionChanged?.Invoke();
            };

            c.MouseMove += (s, e) => {
                if (!c.Capture) return;

                if (_isResizing)
                {
                    var delta = new Size(Cursor.Position.X - _resizeStartMouse.X, Cursor.Position.Y - _resizeStartMouse.Y);
                    float ratio = (float)Math.Max(30, _resizeStartSize.Height + delta.Height) / _resizeStartSize.Height;
                    
                    obj.W = Math.Max(30, _resizeStartSize.Width + delta.Width);
                    obj.H = Math.Max(30, _resizeStartSize.Height + delta.Height);
                    c.Size = new Size(obj.W, obj.H);

                    if (obj.Type == "Text" && c is Label lbl)
                    {
                        obj.FontSize = Math.Max(6, obj.FontSize * ratio);
                        lbl.Font = new Font(lbl.Font.Name, obj.FontSize, lbl.Font.Style);
                        _resizeStartSize = new Size(obj.W, obj.H);
                    }
                }
                else 
                {
                    var delta = new Size(Cursor.Position.X - _dragMouseStart.X, Cursor.Position.Y - _dragMouseStart.Y);
                    int newX = _dragControlStart.X + delta.Width;
                    int newY = _dragControlStart.Y + delta.Height;

                    newX = Math.Clamp(newX, 0, Width - c.Width);
                    newY = Math.Clamp(newY, 0, Height - c.Height);

                    c.Location = new Point(newX, newY);
                    obj.X = newX; 
                    obj.Y = newY;
                }
                c.Invalidate();
            };

            c.MouseUp += (s, e) => { 
                c.Capture = false; 
                c.Cursor = Cursors.Default; 
                _isResizing = false; 
            };
            
            c.MouseCaptureChanged += (s, e) => {
                if (!c.Capture) { c.Cursor = Cursors.Default; _isResizing = false; }
            };

            Controls.Add(c);
        }
    }

    private FontStyle GetFontStyle(SlideObject obj)
    {
        FontStyle style = FontStyle.Regular;
        if (obj.IsBold) style |= FontStyle.Bold;
        if (obj.IsItalic) style |= FontStyle.Italic;
        if (obj.IsUnderline) style |= FontStyle.Underline;
        return style;
    }

    private ContentAlignment GetAlignment(int alignment)
    {
        return alignment switch
        {
            1 => ContentAlignment.MiddleCenter,
            2 => ContentAlignment.MiddleRight,
            _ => ContentAlignment.MiddleLeft
        };
    }
}