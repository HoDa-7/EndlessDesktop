using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace EndlessDesktop;

public enum UiIcon
{
    Close, Plus, Minus, Check, Pin, PinFilled, Expand, Undo, Redo, Trash,
    Pencil, Brush, Marker, Eraser, Line, Arrow, Rect, RoundRect, Ellipse, Fill, Dropper,
    Open, Info, Back, Forward, Settings, Star, Folder, Refresh
}

/// Векторные значки вместо эмодзи: рисуются кистью нужного цвета и масштабируются с холстом.
public static class UiIcons
{
    public static void Draw(Graphics g, UiIcon icon, RectangleF bounds, Color color, float width = 1.7f)
    {
        float s = Math.Min(bounds.Width, bounds.Height);
        if (s < 6f) return;

        var box = new RectangleF(bounds.X + (bounds.Width - s) / 2f + s * 0.2f,
                                 bounds.Y + (bounds.Height - s) / 2f + s * 0.2f, s * 0.6f, s * 0.6f);
        PointF P(float x, float y) => new(box.X + box.Width * x, box.Y + box.Height * y);

        var old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var pen = new Pen(color, Math.Max(1f, width * Math.Clamp(s / 24f, 0.7f, 2.2f)))
        { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        using var fill = new SolidBrush(color);

        switch (icon)
        {
            case UiIcon.Close:
                g.DrawLine(pen, P(0, 0), P(1, 1));
                g.DrawLine(pen, P(1, 0), P(0, 1));
                break;

            case UiIcon.Plus:
                g.DrawLine(pen, P(0.5f, 0), P(0.5f, 1));
                g.DrawLine(pen, P(0, 0.5f), P(1, 0.5f));
                break;

            case UiIcon.Minus:
                g.DrawLine(pen, P(0, 0.5f), P(1, 0.5f));
                break;

            case UiIcon.Check:
                g.DrawLines(pen, new[] { P(0, 0.55f), P(0.38f, 0.95f), P(1, 0.1f) });
                break;

            case UiIcon.Pin:
            case UiIcon.PinFilled:
            {
                var head = new RectangleF(P(0.25f, 0).X, P(0.25f, 0).Y, box.Width * 0.5f, box.Height * 0.5f);
                if (icon == UiIcon.PinFilled) g.FillEllipse(fill, head); else g.DrawEllipse(pen, head);
                g.DrawLine(pen, P(0.12f, 0.58f), P(0.88f, 0.58f));
                g.DrawLine(pen, P(0.5f, 0.58f), P(0.5f, 1f));
                break;
            }

            case UiIcon.Expand:
                g.DrawLines(pen, new[] { P(0.55f, 0), P(1, 0), P(1, 0.45f) });
                g.DrawLines(pen, new[] { P(0, 0.55f), P(0, 1), P(0.45f, 1) });
                g.DrawLine(pen, P(0.2f, 0.8f), P(0.8f, 0.2f));
                break;

            case UiIcon.Undo:
            case UiIcon.Redo:
            {
                bool redo = icon == UiIcon.Redo;
                float X(float x) => redo ? 1f - x : x;
                g.DrawBezier(pen, P(X(0.05f), 0.4f), P(X(0.85f), 0.1f), P(X(1.0f), 0.95f), P(X(0.4f), 0.95f));
                g.DrawLines(pen, new[] { P(X(0.3f), 0.1f), P(X(0.05f), 0.4f), P(X(0.38f), 0.62f) });
                break;
            }

            case UiIcon.Trash:
                g.DrawLine(pen, P(0.05f, 0.2f), P(0.95f, 0.2f));
                g.DrawLines(pen, new[] { P(0.38f, 0.2f), P(0.38f, 0.06f), P(0.62f, 0.06f), P(0.62f, 0.2f) });
                g.DrawLines(pen, new[] { P(0.17f, 0.2f), P(0.25f, 1f), P(0.75f, 1f), P(0.83f, 0.2f) });
                break;

            case UiIcon.Pencil:
                g.DrawPolygon(pen, new[] { P(0.08f, 0.92f), P(0.14f, 0.66f), P(0.7f, 0.1f), P(0.9f, 0.3f), P(0.34f, 0.86f) });
                g.DrawLine(pen, P(0.14f, 0.66f), P(0.34f, 0.86f));
                break;

            case UiIcon.Brush:
                g.DrawLine(pen, P(0.95f, 0.05f), P(0.5f, 0.5f));
                g.FillEllipse(fill, new RectangleF(P(0.05f, 0.45f).X, P(0.05f, 0.45f).Y, box.Width * 0.5f, box.Height * 0.5f));
                break;

            case UiIcon.Marker:
                g.DrawPolygon(pen, new[] { P(0.1f, 0.62f), P(0.62f, 0.1f), P(0.9f, 0.38f), P(0.38f, 0.9f) });
                g.DrawLine(pen, P(0.1f, 0.62f), P(0.02f, 0.98f));
                g.DrawLine(pen, P(0.02f, 0.98f), P(0.38f, 0.9f));
                break;

            case UiIcon.Eraser:
                g.DrawPolygon(pen, new[] { P(0.08f, 0.6f), P(0.5f, 0.1f), P(0.94f, 0.48f), P(0.52f, 0.98f) });
                g.DrawLine(pen, P(0.3f, 0.36f), P(0.72f, 0.74f));
                break;

            case UiIcon.Line:
                g.DrawLine(pen, P(0.05f, 0.95f), P(0.95f, 0.05f));
                break;

            case UiIcon.Arrow:
                g.DrawLine(pen, P(0.05f, 0.95f), P(0.95f, 0.05f));
                g.DrawLines(pen, new[] { P(0.5f, 0.05f), P(0.95f, 0.05f), P(0.95f, 0.5f) });
                break;

            case UiIcon.Rect:
                g.DrawRectangle(pen, box.X, box.Y + box.Height * 0.1f, box.Width, box.Height * 0.8f);
                break;

            case UiIcon.RoundRect:
            {
                using var p = ModKit.Round(new RectangleF(box.X, box.Y + box.Height * 0.1f, box.Width, box.Height * 0.8f), box.Width * 0.25f);
                g.DrawPath(pen, p);
                break;
            }

            case UiIcon.Ellipse:
                g.DrawEllipse(pen, box.X, box.Y + box.Height * 0.1f, box.Width, box.Height * 0.8f);
                break;

            case UiIcon.Fill:
                g.DrawPolygon(pen, new[] { P(0.45f, 0.02f), P(0.88f, 0.45f), P(0.45f, 0.88f), P(0.02f, 0.45f) });
                g.DrawLine(pen, P(0.02f, 0.45f), P(0.88f, 0.45f));
                g.FillEllipse(fill, new RectangleF(P(0.86f, 0.66f).X, P(0.86f, 0.66f).Y, box.Width * 0.14f, box.Height * 0.26f));
                break;

            case UiIcon.Dropper:
                g.DrawLine(pen, P(0.08f, 0.92f), P(0.62f, 0.38f));
                g.DrawEllipse(pen, new RectangleF(P(0.56f, 0.02f).X, P(0.56f, 0.02f).Y, box.Width * 0.42f, box.Height * 0.42f));
                break;

            case UiIcon.Open:
                g.DrawPolygon(pen, new[] { P(0.05f, 0.15f), P(0.42f, 0.15f), P(0.55f, 0.32f), P(0.95f, 0.32f), P(0.95f, 0.9f), P(0.05f, 0.9f) });
                break;

            case UiIcon.Info:
                g.DrawEllipse(pen, box.X, box.Y, box.Width, box.Height);
                g.DrawLine(pen, P(0.5f, 0.42f), P(0.5f, 0.78f));
                g.FillEllipse(fill, new RectangleF(P(0.44f, 0.18f).X, P(0.44f, 0.18f).Y, box.Width * 0.12f, box.Height * 0.12f));
                break;

            case UiIcon.Back:
                g.DrawLines(pen, new[] { P(0.55f, 0.1f), P(0.15f, 0.5f), P(0.55f, 0.9f) });
                break;

            case UiIcon.Forward:
                g.DrawLines(pen, new[] { P(0.45f, 0.1f), P(0.85f, 0.5f), P(0.45f, 0.9f) });
                break;

            case UiIcon.Settings:
                g.DrawEllipse(pen, new RectangleF(P(0.3f, 0.3f).X, P(0.3f, 0.3f).Y, box.Width * 0.4f, box.Height * 0.4f));
                for (int i = 0; i < 6; i++)
                {
                    float ang = i * MathF.PI / 3f;
                    g.DrawLine(pen,
                        new PointF(P(0.5f, 0.5f).X + MathF.Cos(ang) * box.Width * 0.5f, P(0.5f, 0.5f).Y + MathF.Sin(ang) * box.Height * 0.5f),
                        new PointF(P(0.5f, 0.5f).X + MathF.Cos(ang) * box.Width * 0.34f, P(0.5f, 0.5f).Y + MathF.Sin(ang) * box.Height * 0.34f));
                }
                break;

            case UiIcon.Star:
            {
                var pts = new PointF[10];
                for (int i = 0; i < 10; i++)
                {
                    float ang = -MathF.PI / 2f + i * MathF.PI / 5f;
                    float rr = i % 2 == 0 ? 0.5f : 0.21f;
                    pts[i] = P(0.5f + MathF.Cos(ang) * rr, 0.5f + MathF.Sin(ang) * rr);
                }
                g.DrawPolygon(pen, pts);
                break;
            }

            case UiIcon.Folder:
                g.DrawPolygon(pen, new[] { P(0.05f, 0.2f), P(0.45f, 0.2f), P(0.55f, 0.34f), P(0.95f, 0.34f), P(0.95f, 0.86f), P(0.05f, 0.86f) });
                break;

            case UiIcon.Refresh:
                g.DrawArc(pen, box.X, box.Y, box.Width, box.Height, 40, 280);
                g.DrawLines(pen, new[] { P(0.72f, 0.02f), P(0.98f, 0.18f), P(0.74f, 0.36f) });
                break;
        }
        g.SmoothingMode = old;
    }

    /// Буква в скруглённом квадрате — вместо эмодзи-значка мода.
    public static void Monogram(Graphics g, RectangleF r, string name, Color accent, Font font, Color text)
    {
        var old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var p = ModKit.Round(r, Math.Max(4f, r.Width * 0.24f)))
        using (var b = new SolidBrush(Color.FromArgb(48, accent)))
        using (var pen = new Pen(Color.FromArgb(110, accent), 1f))
        {
            g.FillPath(b, p);
            g.DrawPath(pen, p);
        }
        string letter = string.IsNullOrWhiteSpace(name) ? "?" : name.Trim().Substring(0, 1).ToUpperInvariant();
        using var tb = new SolidBrush(text);
        g.DrawString(letter, font, tb, r, ModKit.Center);
        g.SmoothingMode = old;
    }
}
