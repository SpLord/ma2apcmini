using System.Globalization;

namespace Ma2ApcMini.Core.Device;

/// <summary>APC mini mk2 color palette (note velocity → color) and color helpers.</summary>
public static class Palette
{
    /// <summary>Appearance color → mk2 velocity, taken over from ma2apcmini 2.x.</summary>
    private static readonly (string Hex, int Velocity)[] ColorToVelocity =
    [
        ("#000000", 0),
        ("#1E1E1E", 1),
        ("#7F7F7F", 2),
        ("#FFFFFF", 3),
        ("#FF4C4C", 4),
        ("#FF0000", 5),
        ("#590000", 6),
        ("#190000", 7),
        ("#FFBD6C", 8),
        ("#FF5400", 9),
        ("#591D00", 10),
        ("#271B00", 11),
        ("#FFFF4C", 12),
        ("#FFFF00", 13),
        ("#595900", 14),
        ("#191900", 15),
        ("#88FF4C", 16),
        ("#54FF00", 17),
        ("#1D5900", 18),
        ("#142B00", 19),
        ("#4CFF4C", 20),
        ("#00FF00", 21),
        ("#005900", 22),
        ("#001900", 23),
        ("#4CFF5E", 24),
        ("#00FF19", 25),
        ("#00590D", 26),
        ("#001902", 27),
        ("#4CFF88", 28),
        ("#00FF55", 29),
        ("#00591D", 30),
        ("#001F12", 31),
        ("#4CFFB7", 32),
        ("#00FF99", 33),
        ("#005935", 34),
        ("#001912", 35),
        ("#4CC3FF", 36),
        ("#00A9FF", 37),
        ("#004152", 38),
        ("#001019", 39),
        ("#4C88FF", 40),
        ("#0055FF", 41),
        ("#001D59", 42),
        ("#000819", 43),
        ("#4C4CFF", 44),
        ("#0000FF", 45),
        ("#000059", 46),
        ("#000019", 47),
        ("#874CFF", 48),
        ("#5400FF", 49),
        ("#190064", 50),
        ("#0F0030", 51),
        ("#FF4CFF", 52),
        ("#FF00FF", 53),
        ("#590059", 54),
        ("#190019", 55),
        ("#FF4C87", 56),
        ("#FF0054", 57),
        ("#59001D", 58),
        ("#220013", 59),
        ("#FF1500", 60),
        ("#993500", 61),
        ("#795100", 62),
        ("#436400", 63),
        ("#033900", 64),
        ("#005735", 65),
        ("#00547F", 66),
        ("#00454F", 68),
        ("#2500CC", 69),
        ("#202020", 71),
        ("#BDFF2D", 73),
        ("#AFED06", 74),
        ("#64FF09", 75),
        ("#108B00", 76),
        ("#00FF87", 77),
        ("#002AFF", 79),
        ("#3F00FF", 80),
        ("#7A00FF", 81),
        ("#B21A7D", 82),
        ("#402100", 83),
        ("#FF4A00", 84),
        ("#88E106", 85),
        ("#72FF15", 86),
        ("#3BFF26", 88),
        ("#59FF71", 89),
        ("#38FFCC", 90),
        ("#5B8AFF", 91),
        ("#3151C6", 92),
        ("#877FE9", 93),
        ("#D31DFF", 94),
        ("#FF005D", 95),
        ("#FF7F00", 96),
        ("#B9B000", 97),
        ("#90FF00", 98),
        ("#835D07", 99),
        ("#392b00", 100),
        ("#144C10", 101),
        ("#0D5038", 102),
        ("#15152A", 103),
        ("#16205A", 104),
        ("#693C1C", 105),
        ("#A8000A", 106),
        ("#DE513D", 107),
        ("#D86A1C", 108),
        ("#FFE126", 109),
        ("#9EE12F", 110),
        ("#67B50F", 111),
        ("#1E1E30", 112),
        ("#DCFF6B", 113),
        ("#80FFBD", 114),
        ("#9A99FF", 115),
        ("#8E66FF", 116),
        ("#757575", 118),
        ("#E0FFFF", 119),
        ("#A00000", 120),
        ("#350000", 121),
        ("#1AD000", 122),
        ("#074200", 123),
        ("#3F3100", 125),
        ("#B35F00", 126),
        ("#4B1502", 127),
        ("#3D3D3D", 0),
        ("#404040", 0),
    ];

    private static readonly (int R, int G, int B, int Velocity)[] Rgb =
        ColorToVelocity.Select(e => { var (r, g, b) = ToRgb(e.Hex); return (r, g, b, e.Velocity); }).ToArray();

    private static readonly string[] VelocityToHex = BuildVelocityTable();

    /// <summary>Nearest palette entry (Manhattan distance in RGB), as the Node version did.</summary>
    public static int ClosestVelocity(string hex)
    {
        var (r, g, b) = ToRgb(hex);
        var best = 0;
        var bestDistance = int.MaxValue;
        foreach (var e in Rgb)
        {
            var d = Math.Abs(e.R - r) + Math.Abs(e.G - g) + Math.Abs(e.B - b);
            if (d < bestDistance)
            {
                bestDistance = d;
                best = e.Velocity;
            }
        }
        return best;
    }

    /// <summary>Color that the mk2 shows for a palette velocity at full brightness.</summary>
    public static string HexForVelocity(int velocity) =>
        velocity >= 0 && velocity < VelocityToHex.Length ? VelocityToHex[velocity] : "#000000";

    /// <summary>Scales a color by step/9 (step 1..9), used for pulsing running pads.</summary>
    public static string Dim(string hex, int step)
    {
        var f = Math.Clamp(step / 9.0, 0, 1);
        var (r, g, b) = ToRgb(hex);
        return ToHex((int)Math.Round(r * f, MidpointRounding.AwayFromZero),
                     (int)Math.Round(g * f, MidpointRounding.AwayFromZero),
                     (int)Math.Round(b * f, MidpointRounding.AwayFromZero));
    }

    public static (int R, int G, int B) ToRgb(string hex)
    {
        var h = NormalizeHex(hex) ?? "#000000";
        var v = int.Parse(h.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return ((v >> 16) & 255, (v >> 8) & 255, v & 255);
    }

    public static string ToHex(int r, int g, int b) =>
        $"#{Math.Clamp(r, 0, 255):X2}{Math.Clamp(g, 0, 255):X2}{Math.Clamp(b, 0, 255):X2}";

    /// <summary>Returns "#RRGGBB" in upper case, expands "#RGB", or null if not a color.</summary>
    public static string? NormalizeHex(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex)) return null;
        var h = hex.Trim().TrimStart('#');
        if (h.Length == 3) h = string.Concat(h.Select(c => new string(c, 2)));
        if (h.Length != 6 || !h.All(Uri.IsHexDigit)) return null;
        return "#" + h.ToUpperInvariant();
    }

    private static string[] BuildVelocityTable()
    {
        var table = new string[128];
        foreach (var (hex, velocity) in ColorToVelocity)
        {
            // first entry wins; #3D3D3D/#404040 also map to 0 but 0 is black
            table[velocity] ??= NormalizeHex(hex)!;
        }
        table[0] = "#000000";
        for (var v = 1; v < table.Length; v++)
        {
            // a few velocities are not in the table: show them like their neighbour
            table[v] ??= table[v - 1];
        }
        return table;
    }
}

/// <summary>Fader position (MIDI 0-127) → executor fader value, curve from ma2apcmini 2.x.</summary>
public static class FaderCurve
{
    private static readonly double[] Values =
    [
        0, 0, 0, 0, 0.002, 0.006, 0.01, 0.014, 0.018, 0.022, 0.026, 0.03,
        0.034, 0.038, 0.042, 0.046, 0.05, 0.053, 0.057, 0.061, 0.065, 0.069, 0.073, 0.077,
        0.081, 0.085, 0.089, 0.093, 0.097, 0.1, 0.104, 0.108, 0.112, 0.116, 0.12, 0.124,
        0.128, 0.132, 0.136, 0.14, 0.15, 0.16, 0.17, 0.18, 0.19, 0.2, 0.21, 0.22,
        0.23, 0.24, 0.25, 0.26, 0.27, 0.28, 0.29, 0.3, 0.31, 0.32, 0.33, 0.34,
        0.35, 0.36, 0.37, 0.38, 0.39, 0.4, 0.41, 0.42, 0.43, 0.44, 0.45, 0.46,
        0.47, 0.48, 0.49, 0.5, 0.51, 0.52, 0.53, 0.54, 0.55, 0.56, 0.57, 0.58,
        0.59, 0.6, 0.61, 0.62, 0.63, 0.64, 0.65, 0.66, 0.67, 0.68, 0.69, 0.7,
        0.71, 0.72, 0.73, 0.74, 0.75, 0.76, 0.77, 0.78, 0.79, 0.8, 0.81, 0.82,
        0.83, 0.84, 0.85, 0.86, 0.87, 0.88, 0.89, 0.9, 0.91, 0.92, 0.93, 0.94,
        0.95, 0.96, 0.97, 0.98, 0.99, 1, 1, 1,
    ];

    public static double ValueFor(int midi) => Values[Math.Clamp(midi, 0, Values.Length - 1)];
}
