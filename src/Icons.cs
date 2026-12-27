using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using Meitou.Data.Ui;
using Meitou.Modding;

namespace AlarmBell;

// The icons in the mod's icons folder, drawn in one colour like the game's own. The pictures are white and get their colour here.
// Older Meitou versions can't draw pictures for mods. There the button is plain text and the portraits get no icon
sealed class Icons(ModContext context)
{
    static readonly bool CanDraw = typeof(IMeitouCanvas).GetMethod("Image") is not null;

    // The game looks for a picture in the folder of the mod whose turn it is. In the shared Mods row that can be another mod's turn
    static readonly FieldInfo? Turn = typeof(ModKitCanvasAdapter).GetField("_modId", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

    public bool Works => CanDraw;

    // An icon and a word, together in the middle of a button
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Label(IMeitouCanvas canvas, UiRect rect, string icon, string text, Vector4 colour)
    {
        const float px = 12, lineHeight = 1.25f;
        float s = canvas.Scale, gap = 5 * s, size = MathF.Round(15 * s);
        float width = canvas.MeasureText(text, px, true), x = MathF.Round(rect.X + (rect.Width - size - gap - width) / 2);
        Draw(canvas, icon, x, rect.Y + (rect.Height - size) / 2, size, colour);
        canvas.Text(text, x + size + gap, rect.Y + (rect.Height - px * lineHeight * s) / 2, px, colour, true);
    }

    // A small dark plate with an icon in the top left corner of a portrait
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Badge(IMeitouCanvas canvas, UiRect portrait, string icon)
    {
        var t = canvas.Tokens;
        float s = canvas.Scale, size = MathF.Round(14 * s), pad = MathF.Round(3 * s), x = MathF.Round(portrait.X + 2 * s), y = MathF.Round(portrait.Y + 2 * s);
        canvas.Fill(new UiRect(x, y, size + 2 * pad, size + 2 * pad), t.Plate with { W = 0.88f }, 3, t.Main with { W = 0.3f });
        Draw(canvas, icon, x + pad, y + pad, size, t.PaperLight);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    void Draw(IMeitouCanvas canvas, string icon, float x, float y, float size, Vector4 colour)
    {
        var turn = Turn?.DeclaringType == canvas.GetType() ? Turn : null;
        object? was = turn?.GetValue(canvas);
        turn?.SetValue(canvas, context.Id);
        try { canvas.Image("icons/" + icon + ".png", new UiRect(MathF.Round(x), MathF.Round(y), size, size), colour); }
        finally { turn?.SetValue(canvas, was); }
    }
}
