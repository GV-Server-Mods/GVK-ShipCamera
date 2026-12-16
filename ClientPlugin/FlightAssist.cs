using System;

namespace ClientPlugin;

// Owner, 2026-12-15: a cockpit whose Custom Data has a [Flight Assist] section (the settings of
// WW2-WitM Flight Assist, Workshop 3793621303) always steers by the picture, whatever the
// Camera-relative steering setting (MouseModes.Effective). Its mouse aim moves an aim point by the
// cockpit's mouse input and takes roll from the keys only, so camera-relative steering moves the
// point the way the mouse moves on screen at any camera type, bank share and roll lag. With
// "Mouse aim (true/false)" off the script turns the plane by the cockpit's mouse and roll input
// directly, and the remap's roll would roll it, so the setting applies then.
// Pure text, no game calls, so the tests reach it; the section is only read, never written.
public static class FlightAssist
{
    public const string Section = "Flight Assist";
    public const string MouseAimKey = "Mouse aim (true/false)";

    // As the script finds it: a "[Flight Assist]" line in any letter case, read up to the next
    // section or a "---" line (where MyIni's free text starts); the key's value as MyIni reads a
    // boolean (true/yes/1/on, false/no/0/off), anything else leaves mouse aim on, its default.
    public static bool SteersByPicture(string customData)
    {
        if (string.IsNullOrEmpty(customData))
            return false;

        var found = false;
        var inSection = false;
        var mouseAim = true;
        for (var pos = 0; pos < customData.Length;)
        {
            var lineEnd = customData.IndexOf('\n', pos);
            var start = pos;
            var stop = lineEnd < 0 ? customData.Length : lineEnd;
            pos = lineEnd < 0 ? customData.Length : lineEnd + 1;
            var line = customData.Substring(start, stop - start).Trim();
            if (line.Length == 0)
                continue;

            if (line == "---")
                break;

            if (line[0] == '[')
            {
                inSection = string.Equals(line, "[" + Section + "]", StringComparison.OrdinalIgnoreCase);
                found |= inSection;
                continue;
            }

            if (!inSection || line[0] == ';')
                continue;

            var equals = line.IndexOf('=');
            if (equals < 0 || !string.Equals(line.Substring(0, equals).Trim(), MouseAimKey, StringComparison.OrdinalIgnoreCase))
                continue;

            var value = line.Substring(equals + 1).Trim();
            if (IsAny(value, "false", "no", "0", "off"))
                mouseAim = false;
            else if (IsAny(value, "true", "yes", "1", "on"))
                mouseAim = true;
        }

        return found && mouseAim;
    }

    private static bool IsAny(string value, string a, string b, string c, string d) =>
        string.Equals(value, a, StringComparison.OrdinalIgnoreCase) || string.Equals(value, b, StringComparison.OrdinalIgnoreCase)
        || string.Equals(value, c, StringComparison.OrdinalIgnoreCase) || string.Equals(value, d, StringComparison.OrdinalIgnoreCase);
}

// The seat's answer, read again only when its Custom Data changes. The game stores a new string on
// every edit, so unchanged text costs one reference check and allocates nothing.
public sealed class FlightAssistReader
{
    private long block;
    private string text;
    private bool steersByPicture;

    public bool Read(long blockId, string customData)
    {
        if (text != null && blockId == block && ReferenceEquals(customData, text))
            return steersByPicture;

        block = blockId;
        text = customData ?? string.Empty;
        steersByPicture = FlightAssist.SteersByPicture(text);
        return steersByPicture;
    }
}
