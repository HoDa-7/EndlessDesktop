using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace EndlessDesktop;

public static class StickyNoteExtensions
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false };

    public static List<SlideObject> ToObjects(this StickyNote note)
    {
        if (!string.IsNullOrWhiteSpace(note.Rtf) && note.Rtf.TrimStart().StartsWith("["))
        {
            try
            {
                var list = JsonSerializer.Deserialize<List<SlideObject>>(note.Rtf);
                if (list != null && list.Count > 0) return list;
            }
            catch { }
        }
        return new List<SlideObject>
        {
            new() {
                Type = "Text", Content = note.Text ?? "", X = 10, Y = 8,
                W = Math.Max(60, (int)note.W - 20), H = Math.Max(30, (int)note.H - 16),
                ColorArgb = note.TextColorArgb, FontName = note.FontName, FontSize = note.FontSize
            }
        };
    }

    public static void SaveObjects(this StickyNote note, List<SlideObject> objects)
    {
        note.CachedObjects = objects;
        note.Rtf = JsonSerializer.Serialize(objects, Json);
        note.Text = string.Join("\n", objects.Where(o => o.Type == "Text").Select(o => o.Content));
    }

    public static StickyNote CloneNote(this StickyNote n) => new()
    {
        Text = n.Text, Rtf = n.Rtf, X = n.X, Y = n.Y, W = n.W, H = n.H,
        ColorArgb = n.ColorArgb, FontName = n.FontName, FontSize = n.FontSize, TextColorArgb = n.TextColorArgb
    };
}