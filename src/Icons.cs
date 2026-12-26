using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using Meitou.Data.Textures;
using Meitou.Data.Ui;
using Meitou.Game.Rendering.Gpu;
using Meitou.Game.Rendering.Ui;
using Meitou.Game.Ui.Kit;
using Meitou.Modding;

namespace AlarmBell;

// The icons in the mod's icons folder, drawn in one colour like the game's own. The pictures are white and get their colour here. The canvas mods get
// can't draw pictures, so this uses the game's canvas behind it. If a Meitou version changes that, the button is plain text again
sealed class Icons(ModContext context)
{
    static readonly FieldInfo? Behind = typeof(ModKitCanvasAdapter).GetField("<canvas>P", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

    readonly Dictionary<string, RgbaImage> _pictures = [];
    readonly Dictionary<(string Name, int Size), SampledTexture> _ready = [];
    MeitouUiRenderer? _madefor;
    bool _broken;

    // Everything is tried once here, so the drawing itself can't fail halfway
    public bool Works(IMeitouCanvas canvas)
    {
        if (_broken) return false;
        try
        {
            Check(canvas);
            return true;
        }
        catch (Exception e)
        {
            _broken = true;
            context.LogError("The icons don't work in this Meitou version: " + e.Message);
            return false;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    void Check(IMeitouCanvas canvas)
    {
        var renderer = Kit(canvas).Renderer;
        if (ReferenceEquals(renderer, _madefor)) return;
        _ready.Clear();     // a new interface, for example after changing the graphics settings
        _madefor = renderer;
        foreach (string name in (string[])["bell", "ringing", "fight", "hide"])
            _pictures[name] = TextureLoader.LoadImage(File.ReadAllBytes(Path.Combine(context.Folder, "icons", name + ".png")));
        Picture(renderer, "bell", 16);
    }

    static KitCanvas Kit(IMeitouCanvas canvas) => Behind?.GetValue(canvas) as KitCanvas ?? throw new InvalidOperationException("the canvas is different");

    // An icon and a word, together in the middle of a button
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Label(IMeitouCanvas canvas, UiRect rect, string icon, string text, Vector4 colour)
    {
        var renderer = Kit(canvas).Renderer;
        float s = canvas.Scale, px = 12 * s, space = 0.6f * s, gap = 5 * s;
        int size = (int)MathF.Round(15 * s);
        float width = renderer.MeasureText(text, px, space, true), x = MathF.Round(rect.X + (rect.Width - size - gap - width) / 2);
        Draw(renderer, icon, x, rect.Y + (rect.Height - size) / 2, size, colour);
        renderer.DrawText(text, x + size + gap, rect.Y + (rect.Height - renderer.LineHeight(px)) / 2, px, colour, space, true);
    }

    // A small dark plate with an icon in the top left corner of a portrait
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Badge(IMeitouCanvas canvas, UiRect portrait, string icon)
    {
        var renderer = Kit(canvas).Renderer;
        var t = canvas.Tokens;
        float s = canvas.Scale;
        int size = (int)MathF.Round(14 * s);
        float pad = MathF.Round(3 * s), x = MathF.Round(portrait.X + 2 * s), y = MathF.Round(portrait.Y + 2 * s);
        renderer.Rect(new UiRect(x, y, size + 2 * pad, size + 2 * pad), t.Plate with { W = 0.88f }, 3 * s, t.Main with { W = 0.3f }, 1);
        Draw(renderer, icon, x + pad, y + pad, size, t.PaperLight);
    }

    void Draw(MeitouUiRenderer renderer, string icon, float x, float y, int size, Vector4 colour) =>
        renderer.Texture(Picture(renderer, icon, size), new UiRect(MathF.Round(x), MathF.Round(y), size, size), new Vector4(0, 0, 1, 1), colour);

    // Made once for each size it's shown at, pixel for pixel, so it stays sharp at every interface scale
    SampledTexture Picture(MeitouUiRenderer renderer, string icon, int size)
    {
        if (!_ready.TryGetValue((icon, size), out var texture))
            _ready[(icon, size)] = texture = renderer.CreateRgbaTexture(Shrink(_pictures[icon], size), "AlarmBell " + icon).Sampled;
        return texture;
    }

    // Each new pixel is the mean of the area it covers. Only the alpha differs, the picture is white all over
    internal static RgbaImage Shrink(RgbaImage from, int size)
    {
        var pixels = new byte[size * size * 4];
        float step = (float)from.Width / size;
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float sum = 0, area = 0, x0 = x * step, x1 = x0 + step, y0 = y * step, y1 = y0 + step;
            for (int v = (int)y0; v < y1 && v < from.Height; v++)
            for (int u = (int)x0; u < x1 && u < from.Width; u++)
            {
                float part = (MathF.Min(x1, u + 1) - MathF.Max(x0, u)) * (MathF.Min(y1, v + 1) - MathF.Max(y0, v));
                sum += part * from.Pixels[(v * from.Width + u) * 4 + 3];
                area += part;
            }
            int at = (y * size + x) * 4;
            pixels[at] = pixels[at + 1] = pixels[at + 2] = 255;
            pixels[at + 3] = (byte)MathF.Round(sum / area);
        }
        return new RgbaImage(size, size, pixels);
    }
}
