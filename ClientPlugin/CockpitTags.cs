using System;
using System.Collections.Generic;
using System.Globalization;

namespace ClientPlugin;

// The camera settings a cockpit tag may set. The player's controls (mouse mode, the / key, Vanilla,
// camera-relative steering) are not here, so no tag can change them.
public struct CameraValues
{
    public CameraType Type;
    public bool InvertedView;
    public float NoseUp;
    public float NoseDown;
    public float ZoomMin;
    public float ZoomMax;
    public float PositionLag;
    public float PitchMin;
    public float PitchMax;
    // The plane camera's roll lag (seconds) and bank share (percent): CameraTypes.
    public float RollLag;
    public float BankShare;
    // The plane camera's speed pull-back (percent, CameraMath.PullBackTarget).
    public float PullBack;
}

// Owner, 2026-12-13: per-cockpit camera profiles, read from a [Rover/Plane Camera] section (older names
// [ShipCamera] and [RoverCamera] still read; owner, 2026-12-14: the header names the two profiles)
// in the cockpit's Custom Data, INI style, beside any programmable block script's sections. Pure, so
// the tests can reach it. Precedence: the player's Use cockpit tags switch, then the player's controls
// (never in CameraValues), then the tags, then the player's settings for whatever the tags leave out.
// Position lag, roll lag, bank share and speed pull-back (and any shake or wider view added later) can only be lowered
// by a tag: a builder must not make a player motion sick.
public static class CockpitTags
{
    // The header the button writes. Section names, keys and words are read in any letter case.
    public const string Header = "[Rover/Plane Camera]";

    // MyTerminalBlock.DATA_CHARACTER_LIMIT: the game never stores more, and the parser reads no more.
    public const int TextLimit = 64000;

    // The sliders' ranges (Config uses them), which every tag value is kept in.
    public const float ZoomMinLow = 0.5f;
    public const float ZoomMinHigh = 5f;
    public const float ZoomMaxLow = 2f;
    public const float ZoomMaxHigh = 20f;
    public const float LagMax = 1f;
    public const float LookDownLow = -89f;
    public const float LookUpHigh = 89f;
    public const float RollLagMax = CameraTypes.RollLagMax;
    public const float BankShareMax = CameraTypes.BankShareMax;
    public const float PullBackMax = CameraMath.PullBackMax;

    // A key shown in a note is cut to this length.
    private const int NoteKeyLength = 24;

    public struct Tags
    {
        // The section is in the text, even if it sets nothing.
        public bool Found;
        public bool HasType;
        public CameraType Type;
        public bool HasInverted;
        public bool Inverted;
        public bool HasNoseUp;
        public float NoseUp;
        public bool HasNoseDown;
        public float NoseDown;
        public bool HasZoom;
        public float ZoomMin;
        public float ZoomMax;
        public bool HasLag;
        public float Lag;
        public bool HasLook;
        public float LookDown;
        public float LookUp;
        public bool HasRollLag;
        public float RollLag;
        public bool HasBank;
        public float Bank;
        public bool HasPullBack;
        public float PullBack;
        // The first key in the section that was not understood (an unknown key or a bad value), or null.
        public string BadKey;

        public bool Any => HasType || HasInverted || HasNoseUp || HasNoseDown || HasZoom || HasLag || HasLook || HasRollLag || HasBank || HasPullBack;
    }

    // The camera settings in use: the player's, with the tags on top while the switch is on.
    public static CameraValues Apply(CameraValues player, in Tags tags, bool useTags)
    {
        if (!useTags || !tags.Found)
            return player;

        var values = player;
        if (tags.HasType)
            values.Type = tags.Type;
        if (tags.HasInverted)
            values.InvertedView = tags.Inverted;
        if (tags.HasNoseUp)
            values.NoseUp = tags.NoseUp;
        if (tags.HasNoseDown)
            values.NoseDown = tags.NoseDown;
        if (tags.HasZoom)
        {
            values.ZoomMin = tags.ZoomMin;
            values.ZoomMax = tags.ZoomMax;
        }

        // Lowered, never raised past the player's own setting.
        if (tags.HasLag)
            values.PositionLag = Math.Min(player.PositionLag, tags.Lag);
        if (tags.HasRollLag)
            values.RollLag = Math.Min(player.RollLag, tags.RollLag);
        if (tags.HasBank)
            values.BankShare = Math.Min(player.BankShare, tags.Bank);
        if (tags.HasPullBack)
            values.PullBack = Math.Min(player.PullBack, tags.PullBack);
        if (tags.HasLook)
        {
            values.PitchMin = tags.LookDown;
            values.PitchMax = tags.LookUp;
        }

        return values;
    }

    // Reads the first [Rover/Plane Camera], [ShipCamera] or [RoverCamera] section of the text, up to
    // the next section or a "---" line (where MyIni stops). Lines starting with ; or # are comments,
    // and so is anything after a ; or # in a value. Unknown keys and bad values are skipped. Allocates
    // only for the keys and values it reads, so call it only when the text changed.
    public static Tags Parse(string text)
    {
        var tags = new Tags();
        if (string.IsNullOrEmpty(text))
            return tags;

        var end = Math.Min(text.Length, TextLimit);
        var inSection = false;
        for (var pos = 0; pos < end;)
        {
            var lineEnd = text.IndexOf('\n', pos, end - pos);
            if (lineEnd < 0)
                lineEnd = end;
            var start = pos;
            var stop = lineEnd;
            pos = lineEnd + 1;
            Trim(text, ref start, ref stop);
            if (start == stop)
                continue;

            if (text[start] == '[')
            {
                if (inSection)
                    break;
                if (IsOurSection(text, start, stop))
                    inSection = tags.Found = true;
                continue;
            }

            if (!inSection || text[start] == ';' || text[start] == '#')
                continue;
            if (stop - start == 3 && string.CompareOrdinal(text, start, "---", 0, 3) == 0)
                break;

            var equals = text.IndexOf('=', start, stop - start);
            if (equals < 0)
            {
                Bad(ref tags, text.Substring(start, stop - start));
                continue;
            }

            var keyStop = equals;
            var keyStart = start;
            Trim(text, ref keyStart, ref keyStop);
            var valueStart = equals + 1;
            var valueStop = stop;
            var comment = text.IndexOfAny(CommentMarks, valueStart, valueStop - valueStart);
            if (comment >= 0)
                valueStop = comment;
            Trim(text, ref valueStart, ref valueStop);

            var key = text.Substring(keyStart, keyStop - keyStart);
            if (!Read(ref tags, key, text.Substring(valueStart, valueStop - valueStart)))
                Bad(ref tags, key.Length > 0 ? key : "=");
        }

        return tags;
    }

    private static readonly char[] CommentMarks = { ';', '#' };

    private static bool IsOurSection(string text, int start, int stop)
    {
        if (text[stop - 1] != ']')
            return false;
        var nameStart = start + 1;
        var nameStop = stop - 1;
        Trim(text, ref nameStart, ref nameStop);
        return IsMainName(text, nameStart, nameStop) || Is(text, nameStart, nameStop, "ShipCamera") || Is(text, nameStart, nameStop, "RoverCamera");
    }

    // "Rover/Plane Camera" in any letter case, with any spaces around the slash and between the words.
    // MyIni takes the slash and spaces in a section name (it refuses only line breaks, [, ], | and =).
    private static bool IsMainName(string text, int start, int stop)
    {
        var at = start;
        return Word(text, ref at, stop, "Rover") && Spaces(text, ref at, stop, false)
            && at < stop && text[at++] == '/' && Spaces(text, ref at, stop, false)
            && Word(text, ref at, stop, "Plane") && Spaces(text, ref at, stop, true)
            && Word(text, ref at, stop, "Camera") && at == stop;
    }

    private static bool Word(string text, ref int at, int stop, string word)
    {
        if (stop - at < word.Length || string.Compare(text, at, word, 0, word.Length, StringComparison.OrdinalIgnoreCase) != 0)
            return false;
        at += word.Length;
        return true;
    }

    private static bool Spaces(string text, ref int at, int stop, bool needed)
    {
        var from = at;
        while (at < stop && (text[at] == ' ' || text[at] == '\t'))
            at++;
        return !needed || at > from;
    }

    // Also used by FlightAssist.SteersByPicture.
    internal static bool Is(string text, int start, int stop, string word) =>
        stop - start == word.Length && string.Compare(text, start, word, 0, word.Length, StringComparison.OrdinalIgnoreCase) == 0;

    internal static void Trim(string text, ref int start, ref int stop)
    {
        while (start < stop && char.IsWhiteSpace(text[start]))
            start++;
        while (stop > start && char.IsWhiteSpace(text[stop - 1]))
            stop--;
    }

    private static void Bad(ref Tags tags, string key)
    {
        if (tags.BadKey == null)
            tags.BadKey = key.Length > NoteKeyLength ? key.Substring(0, NoteKeyLength) : key;
    }

    // One key and its value; false when the key is unknown or the value bad.
    private static bool Read(ref Tags tags, string key, string value)
    {
        switch (key.ToLowerInvariant())
        {
            case "profile":
                if (Word(value, "rover"))
                    tags.Type = CameraType.Rover;
                else if (Word(value, "plane"))
                    tags.Type = CameraType.Plane;
                else
                    return false;
                return tags.HasType = true;

            case "inverted":
                if (!OnOff(value, out tags.Inverted))
                    return false;
                return tags.HasInverted = true;

            case "noseup":
                if (!Number(value, out var up))
                    return false;
                tags.NoseUp = Clamp(up, (float)CameraMath.ManeuverOverTopMinDeg, (float)CameraMath.ManeuverNoseUpMaxDeg);
                return tags.HasNoseUp = true;

            case "nosedown":
                if (!Number(value, out var down))
                    return false;
                tags.NoseDown = Clamp(down, (float)CameraMath.ManeuverOverTopMinDeg, (float)CameraMath.ManeuverNoseDownMaxDeg);
                return tags.HasNoseDown = true;

            case "zoom":
                // "closest-farthest": the dash after the first character, so a value can't start with one.
                var dash = value.Length > 1 ? value.IndexOf('-', 1) : -1;
                if (dash < 0 || !Number(value.Substring(0, dash), out var near) || !Number(value.Substring(dash + 1), out var far) || near > far)
                    return false;
                tags.ZoomMin = Clamp(near, ZoomMinLow, ZoomMinHigh);
                tags.ZoomMax = Clamp(far, ZoomMaxLow, ZoomMaxHigh);
                return tags.HasZoom = true;

            case "lag":
                if (!Number(value, out var lag))
                    return false;
                tags.Lag = Clamp(lag, 0f, LagMax);
                return tags.HasLag = true;

            case "look":
                // "down,up", as the look limits: -60,85.
                var comma = value.IndexOf(',');
                if (comma < 0 || !Number(value.Substring(0, comma), out var lookDown) || !Number(value.Substring(comma + 1), out var lookUp))
                    return false;
                tags.LookDown = Clamp(lookDown, LookDownLow, 0f);
                tags.LookUp = Clamp(lookUp, 0f, LookUpHigh);
                return tags.HasLook = true;

            case "rolllag":
                if (!Number(value, out var rollLag))
                    return false;
                tags.RollLag = Clamp(rollLag, 0f, RollLagMax);
                return tags.HasRollLag = true;

            case "bank":
                // Percent, with or without the % sign.
                if (!Number(value.EndsWith("%", StringComparison.Ordinal) ? value.Substring(0, value.Length - 1) : value, out var bank))
                    return false;
                tags.Bank = Clamp(bank, 0f, BankShareMax);
                return tags.HasBank = true;

            case "pullback":
                // Percent, with or without the % sign.
                if (!Number(value.EndsWith("%", StringComparison.Ordinal) ? value.Substring(0, value.Length - 1) : value, out var pullBack))
                    return false;
                tags.PullBack = Clamp(pullBack, 0f, PullBackMax);
                return tags.HasPullBack = true;

            default:
                return false;
        }
    }

    private static bool Word(string value, string word) => string.Equals(value, word, StringComparison.OrdinalIgnoreCase);

    private static bool OnOff(string value, out bool on)
    {
        on = Word(value, "on") || Word(value, "true") || Word(value, "yes") || value == "1";
        return on || Word(value, "off") || Word(value, "false") || Word(value, "no") || value == "0";
    }

    // A plain number, point as the decimal mark; NaN and infinity are bad values.
    private static bool Number(string value, out float number) =>
        float.TryParse(value.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out number)
        && !float.IsNaN(number) && !float.IsInfinity(number);

    private static float Clamp(float value, float min, float max) => Math.Max(min, Math.Min(max, value));

    // The tags in use: the seat's when its text has the section, else the flying cockpit's (fromMain:
    // the seat has none and another cockpit flies the grid).
    public static Tags Choose(in Tags seat, bool fromMain, in Tags main) => !seat.Found && fromMain ? main : seat;

    // A note when tags apply on sitting, and when a live edit adds tags, changes the profile, or
    // moves the tags to another cockpit. Edits to other values, or text rewritten unchanged by a
    // script, show nothing.
    public static bool ShowNote(in Tags before, bool beforeFromMain, in Tags now, bool fromMain, bool sitting) =>
        now.Any && (sitting || !before.Any || before.HasType != now.HasType || before.Type != now.Type || beforeFromMain != fromMain);

    // The note's text. fromMain: the tags are the flying cockpit's, read from a seat without its own.
    public static string Note(in Tags tags, bool fromMain)
    {
        var source = fromMain ? " (main cockpit)" : " (cockpit)";
        if (tags.HasType)
            return "Rover Camera: " + (tags.Type == CameraType.Plane ? "plane" : "rover") + " profile" + source;
        return "Rover Camera: camera tags" + source;
    }

    public static string BadKeyNote(string key) => "Rover Camera: cockpit tag \"" + key + "\" not understood, ignored";

    public enum WriteResult
    {
        // text is the new Custom Data.
        Written,
        // The section already reads as these settings: leave the text alone.
        Unchanged,
        // The text is past the game's limit, or would be with the section: the game would cut it short.
        TooLong,
    }

    public enum SaveOutcome
    {
        // Not in a seat: copied to the clipboard.
        CopyNotSeated,
        // The player may not change this block: copied to the clipboard.
        CopyRefused,
        // The Custom Data is too full: copied to the clipboard.
        CopyTooLong,
        // Write the new text into the seat's Custom Data.
        Write,
        // The seat already holds these settings.
        AlreadySaved,
    }

    // Review of PR #10, 2026-12-14: what the settings button does. mayChange is the terminal's own
    // check for changing the block (MyTerminalBlock.CanLocalPlayerChangeValue): a passenger seat, bed
    // or toilet has no owner of its own, so the grid's owners decide (them, their faction or an
    // admin), as for its Custom Data button in the terminal. The ownership check used before passed
    // every unowned block, so anyone could overwrite another faction's passenger seat.
    public static SaveOutcome Save(bool seated, bool mayChange, WriteResult result) =>
        !seated ? SaveOutcome.CopyNotSeated
        : !mayChange ? SaveOutcome.CopyRefused
        : result == WriteResult.TooLong ? SaveOutcome.CopyTooLong
        : result == WriteResult.Written ? SaveOutcome.Write
        : SaveOutcome.AlreadySaved;

    // Owner, 2026-12-14: the settings button writes the player's own camera settings into the seat's
    // Custom Data. Only the first section of ours (any of its three names) is replaced, keeping its header;
    // every other byte stays, other sections, free text and a "---" line included, and the text's line
    // endings are kept. Without a section, a new [Rover/Plane Camera] goes at the end after a blank line (before
    // a "---" line, where MyIni's free text starts). Writing the result again gives the same text.
    public static WriteResult Write(string current, in CameraValues player, out string text)
    {
        current = current ?? string.Empty;
        text = current;
        if (current.Length > TextLimit)
            return WriteResult.TooLong;

        var newline = current.IndexOf("\r\n", StringComparison.Ordinal) >= 0 ? "\r\n" : "\n";
        Find(current, out var headerStart, out var headerStop, out var sectionStop, out var dashes);

        string header;
        if (headerStart >= 0)
            header = current.Substring(headerStart, headerStop - headerStart);
        else
            header = Header;

        var section = header + newline + Body(player, newline);
        var existing = Parse(current);
        if (existing.Found && existing.BadKey == null && Same(existing, Parse(section)))
            return WriteResult.Unchanged;

        if (headerStart >= 0)
            text = current.Substring(0, headerStart) + section + current.Substring(sectionStop);
        else
        {
            var at = dashes >= 0 ? dashes : current.Length;
            var before = current.Substring(0, at);
            if (before.Length > 0 && !before.EndsWith("\n", StringComparison.Ordinal))
                before += newline;
            if (before.Length > 0 && !EndsWithBlankLine(before))
                before += newline;
            var after = current.Substring(at);
            text = before + section + (after.Length > 0 ? newline : string.Empty) + after;
        }

        if (text.Length > TextLimit)
        {
            text = current;
            return WriteResult.TooLong;
        }

        return WriteResult.Written;
    }

    // Owner, 2026-12-14: the section alone, for the clipboard when the button can't write (not seated, no
    // access, Custom Data full). Windows line breaks: the game's Custom Data window turns them into its
    // own when pasted (MyGuiControlMultilineText.PasteText).
    public static string ClipboardText(in CameraValues player) => Header + "\r\n" + Body(player, "\r\n");

    // The section's keys, one a line, each in the form Parse reads.
    public static string Body(in CameraValues v, string newline) =>
        "profile=" + (CameraTypes.Known(v.Type) == CameraType.Plane ? "plane" : "rover") + newline
        + "inverted=" + (v.InvertedView ? "on" : "off") + newline
        + "noseup=" + Text(v.NoseUp) + newline
        + "nosedown=" + Text(v.NoseDown) + newline
        // Parse needs closest <= farthest; the sliders allow the other way round.
        + "zoom=" + Text(Math.Min(v.ZoomMin, v.ZoomMax)) + "-" + Text(v.ZoomMax) + newline
        + "lag=" + Text(v.PositionLag) + newline
        + "look=" + Text(v.PitchMin) + "," + Text(v.PitchMax) + newline
        + "rolllag=" + Text(v.RollLag) + newline
        + "bank=" + Text(v.BankShare) + newline
        + "pullback=" + Text(v.PullBack) + newline;

    private static string Text(float value) => value.ToString("R", CultureInfo.InvariantCulture);

    // The first section of ours, found as Parse finds it: its header line (without its line break),
    // and where the section's last non-blank line ends, line break included, so blank lines before
    // the next section stay. dashes: the first "---" line, when there is no section of ours.
    private static void Find(string text, out int headerStart, out int headerStop, out int sectionStop, out int dashes)
    {
        headerStart = headerStop = sectionStop = dashes = -1;
        for (var pos = 0; pos < text.Length;)
        {
            var lineEnd = text.IndexOf('\n', pos);
            var next = lineEnd < 0 ? text.Length : lineEnd + 1;
            var start = pos;
            var stop = lineEnd < 0 ? text.Length : lineEnd;
            var lineStart = pos;
            pos = next;
            Trim(text, ref start, ref stop);
            if (start == stop)
                continue;

            var isDashes = stop - start == 3 && string.CompareOrdinal(text, start, "---", 0, 3) == 0;
            if (headerStart < 0)
            {
                if (text[start] == '[' && IsOurSection(text, start, stop))
                {
                    headerStart = lineStart;
                    headerStop = lineEnd < 0 ? text.Length : lineEnd > 0 && text[lineEnd - 1] == '\r' ? lineEnd - 1 : lineEnd;
                    sectionStop = next;
                }
                else if (isDashes && dashes < 0)
                    dashes = lineStart;
                continue;
            }

            if (text[start] == '[' || isDashes)
                break;
            sectionStop = next;
        }

        if (headerStart >= 0)
            dashes = -1;
    }

    private static bool EndsWithBlankLine(string text) =>
        text.EndsWith("\n\n", StringComparison.Ordinal) || text.EndsWith("\n\r\n", StringComparison.Ordinal);

    // The same settings: every key set, to the same value.
    private static bool Same(in Tags a, in Tags b) =>
        a.HasType == b.HasType && a.Type == b.Type
        && a.HasInverted == b.HasInverted && a.Inverted == b.Inverted
        && a.HasNoseUp == b.HasNoseUp && a.NoseUp == b.NoseUp
        && a.HasNoseDown == b.HasNoseDown && a.NoseDown == b.NoseDown
        && a.HasZoom == b.HasZoom && a.ZoomMin == b.ZoomMin && a.ZoomMax == b.ZoomMax
        && a.HasLag == b.HasLag && a.Lag == b.Lag
        && a.HasLook == b.HasLook && a.LookDown == b.LookDown && a.LookUp == b.LookUp
        && a.HasRollLag == b.HasRollLag && a.RollLag == b.RollLag
        && a.HasBank == b.HasBank && a.Bank == b.Bank
        && a.HasPullBack == b.HasPullBack && a.PullBack == b.PullBack;
}

// Keeps one block's last Custom Data text and its tags. Read reparses only when the block or the text
// changed (a new string: the game stores a new one on every edit), so a poll of unchanged text
// allocates nothing.
public sealed class TagReader
{
    private long block;
    private string text;

    public CockpitTags.Tags Tags;

    // True when it reparsed.
    public bool Read(long blockId, string customData)
    {
        if (text != null && blockId == block && ReferenceEquals(customData, text))
            return false;

        block = blockId;
        text = customData ?? string.Empty;
        Tags = CockpitTags.Parse(text);
        return true;
    }

    public string Text => text;

    public void Clear()
    {
        block = 0;
        text = null;
        Tags = default;
    }
}

// One bad-key note per cockpit and text: a cockpit warns again only after its text changes.
public sealed class BadKeyNotes
{
    private readonly Dictionary<long, string> warned = new Dictionary<long, string>();

    public bool ShouldWarn(long blockId, string text)
    {
        if (warned.TryGetValue(blockId, out var last) && ReferenceEquals(last, text))
            return false;

        warned[blockId] = text;
        return true;
    }

    public void Clear() => warned.Clear();
}
