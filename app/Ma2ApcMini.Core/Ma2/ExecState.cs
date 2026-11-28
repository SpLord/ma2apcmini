using System.Text.Json;
using Ma2ApcMini.Core.Device;

namespace Ma2ApcMini.Core.Ma2;

/// <summary>State of one executor as reported in a "playbacks" response.</summary>
public sealed record ExecState(string Color, bool IsRun, bool IsEmpty)
{
    public const string EmptyGray = "#3D3D3D";
    public const string EmptyGray2 = "#404040";
    /// <summary>Border color of a programmed executor without appearance.</summary>
    public const string NoAppearance = "#FFFF80";

    public static readonly ExecState Missing = new("#000000", false, true);

    public bool HasAppearance => !IsEmpty && !string.Equals(Color, NoAppearance, StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Turns the item groups of a "playbacks" response into execIndex → state.
/// The web remote sends executors in blocks of five; a combined executor is
/// one item with combinedItems = n that covers n slots (never across a block).
/// </summary>
public static class PlaybacksParser
{
    private const int BlockSize = 5;

    public static Dictionary<int, ExecState> Parse(JsonElement response, int startIndex)
    {
        var result = new Dictionary<int, ExecState>();
        if (!response.TryGetProperty("itemGroups", out var groups) || groups.ValueKind != JsonValueKind.Array) return result;
        if (groups.GetArrayLength() == 0) return result;
        if (!groups[0].TryGetProperty("items", out var blocks) || blocks.ValueKind != JsonValueKind.Array) return result;

        var blockIndex = 0;
        foreach (var block in blocks.EnumerateArray())
        {
            var blockStart = startIndex + blockIndex * BlockSize;
            var blockEnd = blockStart + BlockSize;
            blockIndex++;
            if (block.ValueKind != JsonValueKind.Array) continue;

            var pos = blockStart;
            foreach (var item in block.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object) continue;
                var width = Math.Max(1, GetInt(item, "combinedItems") ?? 1);
                var exec = GetInt(item, "iExec");
                if (exec is { } e && e >= blockStart && e < blockEnd) pos = e;

                var state = ToState(item);
                for (var w = 0; w < width && pos < blockEnd; w++, pos++)
                {
                    result[pos] = state;
                }
            }
        }
        return result;
    }

    internal static ExecState ToState(JsonElement item)
    {
        var bdC = GetString(item, "bdC");
        string? textColor = null;
        if (item.TryGetProperty("i", out var i) && i.ValueKind == JsonValueKind.Object) textColor = GetString(i, "c");

        var isRun = (GetInt(item, "isRun") ?? 0) == 1;
        bool empty;
        if (bdC is not null)
        {
            empty = bdC.Equals(ExecState.EmptyGray, StringComparison.OrdinalIgnoreCase)
                || bdC.Equals(ExecState.EmptyGray2, StringComparison.OrdinalIgnoreCase);
        }
        else
        {
            // older desks: no border color, an empty executor has black text
            empty = textColor is null || textColor.Equals("#000000", StringComparison.OrdinalIgnoreCase);
        }
        var color = Palette.NormalizeHex(bdC) ?? (empty ? ExecState.EmptyGray : ExecState.NoAppearance);
        return new ExecState(color, isRun, empty && !isRun);
    }

    private static int? GetInt(JsonElement obj, string name)
    {
        if (!obj.TryGetProperty(name, out var v)) return null;
        return v.ValueKind switch
        {
            JsonValueKind.Number when v.TryGetInt32(out var n) => n,
            JsonValueKind.String when int.TryParse(v.GetString(), out var n) => n,
            JsonValueKind.True => 1,
            JsonValueKind.False => 0,
            _ => null,
        };
    }

    private static string? GetString(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
