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
    // Review of main, 2026-12-15: reads the first CockpitTags.TextLimit characters, as the cockpit tag
    // reader does, by index, allocating nothing: a script rewriting the Custom Data runs it each time.
    public static bool SteersByPicture(string customData)
    {
        if (string.IsNullOrEmpty(customData))
            return false;

        const string header = "[" + Section + "]";
        var end = Math.Min(customData.Length, CockpitTags.TextLimit);
        var found = false;
        var inSection = false;
        var mouseAim = true;
        for (var pos = 0; pos < end;)
        {
            var lineEnd = customData.IndexOf('\n', pos, end - pos);
            if (lineEnd < 0)
                lineEnd = end;
            var start = pos;
            var stop = lineEnd;
            pos = lineEnd + 1;
            CockpitTags.Trim(customData, ref start, ref stop);
            if (start == stop)
                continue;

            if (CockpitTags.Is(customData, start, stop, "---"))
                break;

            if (customData[start] == '[')
            {
                inSection = CockpitTags.Is(customData, start, stop, header);
                found |= inSection;
                continue;
            }

            if (!inSection || customData[start] == ';')
                continue;

            var equals = customData.IndexOf('=', start, stop - start);
            if (equals < 0)
                continue;

            var keyStart = start;
            var keyStop = equals;
            CockpitTags.Trim(customData, ref keyStart, ref keyStop);
            if (!CockpitTags.Is(customData, keyStart, keyStop, MouseAimKey))
                continue;

            var valueStart = equals + 1;
            var valueStop = stop;
            CockpitTags.Trim(customData, ref valueStart, ref valueStop);
            if (IsAny(customData, valueStart, valueStop, "false", "no", "0", "off"))
                mouseAim = false;
            else if (IsAny(customData, valueStart, valueStop, "true", "yes", "1", "on"))
                mouseAim = true;
        }

        return found && mouseAim;
    }

    private static bool IsAny(string text, int start, int stop, string a, string b, string c, string d) =>
        CockpitTags.Is(text, start, stop, a) || CockpitTags.Is(text, start, stop, b)
        || CockpitTags.Is(text, start, stop, c) || CockpitTags.Is(text, start, stop, d);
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

    // Drops the last seat's text, so a closed world's Custom Data isn't kept after it unloads.
    public void Clear()
    {
        block = 0;
        text = null;
        steersByPicture = false;
    }
}
