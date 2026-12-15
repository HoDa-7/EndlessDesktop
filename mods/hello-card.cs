using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using EndlessDesktop;

public sealed class HelloCard : IWidgetMod, IWidgetModInfo
{
    public string Name => "Hello Card";
    public string Author => "EndlessDesktop";
    public string Description => "Простейший пример мода: карточка с надписью. Хорошая заготовка для своего виджета.";
    public string Icon => "👋";
    public Size PreferredSize => new Size(200, 120);

    public void Update() { }

    public void Draw(Graphics g, WidgetData data, Rectangle r, float zoom)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;

        using var bg = new SolidBrush(data.BgColor);
        g.FillRectangle(bg, r);

        using var pen = new Pen(data.AccentColor, Math.Max(1f, 2 * zoom));
        g.DrawRectangle(pen, r.X + 2, r.Y + 2, r.Width - 4, r.Height - 4);

        using var brush = new SolidBrush(data.TextColor);
        using var font = new Font("Segoe UI", Math.Max(8f, r.Height * 0.22f), FontStyle.Bold, GraphicsUnit.Pixel);
        using var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString("Hello!", font, brush, r, fmt);
    }
}
new HelloCard();
