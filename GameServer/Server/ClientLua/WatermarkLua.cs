using System.Globalization;
using System.Text;
using March7thHoney.Configuration;
using March7thHoney.Util;

namespace March7thHoney.GameServer.Server.ClientLua;

/// <summary>
///     Builds the Lua that rewrites the client's VersionText overlay with the lines configured in
///     <c>ServerOption.Watermark</c>.
/// </summary>
public static class WatermarkLua
{
    // Line 1 fades from pale blossom to rose pink; the default two-colour gradient of line 2
    // runs between the same ends, so that both lines match.
    private static readonly string[] Line1Colors = ["#FFE6EE", "#F9BDCF", "#E88BAA"];

    /// <summary>The script for <paramref name="player" />; null when the watermark is off or both lines are blank.</summary>
    public static string? Build(PlayerInstance player)
    {
        var watermark = ConfigManager.Config.ServerOption.Watermark;
        if (!watermark.Enabled) return null;

        var nickname = player.Data.Name ?? "";
        var uid = player.Uid.ToString();
        var version = string.IsNullOrEmpty(ClientVersionCache.LatestVersion)
            ? $"WIN{GameConstants.GAME_VERSION}"
            : ClientVersionCache.LatestVersion;

        var line1 = BuildLine(watermark.Line1Template, nickname, uid, version, watermark, Line1Colors);
        var line2 = BuildLine(watermark.Line2Template, nickname, uid, version, watermark,
            [watermark.GradientStartColor, watermark.GradientEndColor]);

        var lines = new List<string>();
        if (!string.IsNullOrWhiteSpace(line1)) lines.Add(line1);
        if (!string.IsNullOrWhiteSpace(line2)) lines.Add(line2);
        if (lines.Count == 0) return null;

        var luaText = EscapeLuaString(string.Join("\n", lines));
        var fontSize = watermark.FontSize.ToString(CultureInfo.InvariantCulture);

        var lua =
            "local function modify_texts()\n" +
            "    local vGo = CS.UnityEngine.GameObject.Find(\"VersionText\")\n" +
            "    if vGo == nil then return end\n" +
            "    local vt = vGo:GetComponent(\"Text\")\n" +
            "    vt.supportRichText = true\n" +
            "    vt.text = \"" + luaText + "\"\n" +
            "    vt.fontSize = " + fontSize + "\n" +
            "end\n" +
            "\n" +
            "local function on_error(err)\n" +
            "    local files = io.open(\"./error.txt\", \"w\")\n" +
            "    files:write(err)\n" +
            "    files:close()\n" +
            "end\n" +
            "\n" +
            "local status, err = pcall(modify_texts)\n" +
            "if not status then on_error(err) end\n";

        return lua;
    }

    private static string BuildLine(string template, string nickname, string uid, string version,
        WatermarkConfig watermark, IReadOnlyList<string> colors)
    {
        var line = template
            .Replace("{nickname}", nickname, StringComparison.Ordinal)
            .Replace("{uid}", uid, StringComparison.Ordinal)
            .Replace("{version}", version, StringComparison.Ordinal)
            .Replace("{serverName}", ConfigManager.Config.GameServer.GameServerName, StringComparison.Ordinal)
            .Replace("{serverId}", ConfigManager.Config.GameServer.GameServerId, StringComparison.Ordinal);

        return watermark.UseGradient ? ApplyGradient(line, colors) : line;
    }

    /// <summary>Colours each visible character along the evenly spaced <paramref name="colors" />.</summary>
    private static string ApplyGradient(string line, IReadOnlyList<string> colors)
    {
        var stops = new List<(int R, int G, int B)>(colors.Count);
        foreach (var color in colors)
        {
            if (!TryParseHexColor(color, out var r, out var g, out var b)) return line;
            stops.Add((r, g, b));
        }

        var visible = 0;
        foreach (var c in line)
            if (c != ' ') visible++;

        var sb = new StringBuilder(line.Length * 24);
        var idx = 0;
        foreach (var c in line)
        {
            if (c == ' ')
            {
                sb.Append(' ');
                continue;
            }
            var position = visible <= 1 ? 0.0 : (double)idx / (visible - 1) * (stops.Count - 1);
            var segment = Math.Min((int)position, stops.Count - 2);
            var t = position - segment;
            var (from, to) = (stops[segment], stops[segment + 1]);
            var r = (int)(from.R + (to.R - from.R) * t);
            var g = (int)(from.G + (to.G - from.G) * t);
            var b = (int)(from.B + (to.B - from.B) * t);
            sb.Append($"<color=#{r:X2}{g:X2}{b:X2}>").Append(c).Append("</color>");
            idx++;
        }
        return sb.ToString();
    }

    private static bool TryParseHexColor(string value, out int r, out int g, out int b)
    {
        r = g = b = 0;
        var hex = value.Trim();
        if (hex.StartsWith("#", StringComparison.Ordinal))
            hex = hex[1..];

        if (hex.Length != 6) return false;
        if (!int.TryParse(hex[..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out r)) return false;
        if (!int.TryParse(hex.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out g))
            return false;
        return int.TryParse(hex.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out b);
    }

    private static string EscapeLuaString(string s)
    {
        return s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", "");
    }
}
