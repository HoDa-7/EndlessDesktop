using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using EndlessDesktop;

public sealed class MiniClock : IWidgetMod, IWidgetModInfo
{
    public string Name => "Mini Clock";
    public string Author => "EndlessDesktop";
    public string Description => "Минималистичные часы: время с секундами и дата.";
    public string Icon => "🕐";
    public Size PreferredSize => new Size(220, 110);

    private string _time = "";
    private string _date = "";

    public void Update()
    {
        var now = DateTime.Now;
        _time = now.ToString("HH:mm:ss");
        _date = now.ToString("dddd, d MMMM");
    }

    public void Draw(Graphics g, WidgetData data, Rectangle r, float zoom)
    {
        if (_time.Length == 0) Update();
        g.SmoothingMode = SmoothingMode.AntiAlias;

        using var bg = new SolidBrush(data.BgColor);
        g.FillRectangle(bg, r);

        using var pen = new Pen(data.AccentColor, Math.Max(1f, 2 * zoom));
        g.DrawLine(pen, r.X + 12, r.Bottom - 8, r.Right - 12, r.Bottom - 8);

        using var brush = new SolidBrush(data.TextColor);
        using var big = new Font("Segoe UI", Math.Max(8f, r.Height * 0.38f), FontStyle.Bold, GraphicsUnit.Pixel);
        using var small = new Font("Segoe UI", Math.Max(7f, r.Height * 0.14f), FontStyle.Regular, GraphicsUnit.Pixel);
        using var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };

        g.DrawString(_time, big, brush, new RectangleF(r.X, r.Y, r.Width, r.Height * 0.65f), fmt);
        g.DrawString(_date, small, brush, new RectangleF(r.X, r.Y + r.Height * 0.62f, r.Width, r.Height * 0.25f), fmt);
    }
}
new MiniClock();
