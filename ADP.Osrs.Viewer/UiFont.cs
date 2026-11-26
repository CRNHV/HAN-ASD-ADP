using System.Numerics;
using Raylib_cs;

namespace ADP.Osrs.Viewer;

/// <summary>
/// The text font of the viewer: a system TrueType font when one is found, otherwise raylib's built-in font
/// (which only knows basic characters, so a few symbols are replaced by ASCII look-alikes).
/// </summary>
internal static class UiFont
{
    private static Font _font;
    private static bool _isTrueType;

    /// <summary>The text size to draw at, in pixels.</summary>
    public static float Size { get; private set; } = 20f;

    public static float LineHeight => Size + 5f;

    /// <summary>Call once, after the window exists.</summary>
    public static void Load()
    {
        const int trueTypeSize = 18;
        int[] codepoints = BuildCodepoints();

        foreach (var path in CandidatePaths())
        {
            if (!File.Exists(path))
            {
                continue;
            }

            var font = Raylib.LoadFontEx(path, trueTypeSize, codepoints, codepoints.Length);
            if (Raylib.IsFontValid(font) && font.GlyphCount >= codepoints.Length)
            {
                Raylib.SetTextureFilter(font.Texture, TextureFilter.Bilinear);
                _font = font;
                _isTrueType = true;
                Size = trueTypeSize;
                return;
            }
        }

        _font = Raylib.GetFontDefault();
        _isTrueType = false;
        Size = 20f;
    }

    public static void Unload()
    {
        if (_isTrueType)
        {
            Raylib.UnloadFont(_font);
            _isTrueType = false;
        }
    }

    public static void Draw(string text, float x, float y, Color color, float scale = 1f)
    {
        float size = Size * scale;
        Raylib.DrawTextEx(_font, Clean(text), new Vector2(MathF.Round(x), MathF.Round(y)), size, Spacing(size), color);
    }

    public static Vector2 Measure(string text, float scale = 1f)
    {
        float size = Size * scale;
        return Raylib.MeasureTextEx(_font, Clean(text), size, Spacing(size));
    }

    private static float Spacing(float size) => _isTrueType ? 0f : size / 10f;

    private static string Clean(string text)
    {
        if (_isTrueType)
        {
            return text;
        }

        return text
            .Replace("—", "-")    // em dash
            .Replace("–", "-")    // en dash
            .Replace("→", "->")   // right arrow
            .Replace("×", "x")    // multiplication sign
            .Replace("÷", "/")    // division sign
            .Replace("…", "...")  // ellipsis
            .Replace("’", "'");   // right single quote
    }

    private static int[] BuildCodepoints()
    {
        var codepoints = new List<int>();
        for (int c = 32; c <= 126; c++)
        {
            codepoints.Add(c);
        }

        for (int c = 160; c <= 255; c++)
        {
            codepoints.Add(c);
        }

        codepoints.AddRange(new[] { 0x2013, 0x2014, 0x2019, 0x2026, 0x2192 });
        return codepoints.ToArray();
    }

    private static IEnumerable<string> CandidatePaths()
    {
        string windowsFonts = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
        if (!string.IsNullOrEmpty(windowsFonts))
        {
            yield return Path.Combine(windowsFonts, "segoeui.ttf");
            yield return Path.Combine(windowsFonts, "arial.ttf");
        }

        yield return "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf";
        yield return "/usr/share/fonts/TTF/DejaVuSans.ttf";
        yield return "/usr/share/fonts/truetype/liberation/LiberationSans-Regular.ttf";
        yield return "/System/Library/Fonts/Supplemental/Arial.ttf";
        yield return "/Library/Fonts/Arial.ttf";
    }
}
