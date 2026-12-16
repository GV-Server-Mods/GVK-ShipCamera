using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Xml;
using VRageRender;
using Xunit;
using Xunit.Abstractions;

namespace GvkShipCamera.Tests;

// The plugin's Settings screen text, measured with the game's own font code (VRageRender.MyFont and
// the font files in the game's Content folder), at every screen shape. Owner, 2026-12-15: "Save my
// settings to this cockpit" ran past both ends of its button.
//
// How the game sizes them (decompiled 1.208):
// - MyGuiControlButton's Default style is one fixed texture, 281 by 62 pixels of the 1600 by 1200
//   GUI (MyGuiConstants.TEXTURE_BUTTON_DEFAULT_NORMAL), so the button never grows with its text. Its
//   text is drawn at scale 0.8 and is not shrunk to fit (the template's Button makes it without
//   autoscale). Draw allows the text the button's width less 0.009 when it fits text.
// - Text is measured as MyFont.MeasureString(text, scale * language text scale * height / 1080) in
//   pixels, over the safe GUI width, min(width, 4/3 height) (MyGuiManager.UpdateScreenSize and
//   MeasureString). The language text scale is 1 in every language (MyTexts.AddLanguage).
// - So the fit depends on the screen shape alone: narrower than 4:3 (5:4) makes text wider for the
//   same button. The game's interface has no scale setting of its own; resolution scales both.
// - Settings rows put a label before the control; a long label takes room from the slider or list
//   (Layouts.Simple), so it never overflows while it leaves the control a usable width.
public class SettingsTextFitTests
{
    private readonly ITestOutputHelper output;

    public SettingsTextFitTests(ITestOutputHelper output) => this.output = output;

    private const float ButtonWidth = 281f / 1600f;
    private const float ButtonTextRoom = ButtonWidth - 0.009f;
    private const float TextScale = 0.8f;

    // The settings dialog's rows (Layouts.Simple) are about 0.44 wide: the 0.49 panel less its padding,
    // scroll bar and the rows' margins. A label before a slider or list may take up to 0.29, leaving
    // the control about a third of the row; before a checkbox or alone (a heading) up to 0.38; before
    // the key button and its three modifier boxes up to 0.2.
    private static float RowLabelRoom(string kind) => kind switch
    {
        "Checkbox" or "Separator" => 0.38f,
        "Keybind" => 0.2f,
        _ => 0.29f,
    };

    private static readonly (int Width, int Height)[] Screens =
    {
        (1280, 1024), (1024, 768), (1600, 1200), (1280, 720), (1366, 768), (1920, 1080), (1920, 1200),
        (2560, 1080), (2560, 1440), (3440, 1440), (3840, 2160), (5120, 1440),
    };

    // English and the other Latin-script languages, Chinese, Japanese (Content/Data/Fonts.sbc, Blue
    // and White, the button's two fonts).
    private static readonly string[] FontFiles = { "FontDataPA.xml", "FontDataCH.xml", "FontDataJP.xml" };

    private static string Bin64 => typeof(SettingsTextFitTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .First(a => a.Key == "Bin64").Value;

    private static readonly Dictionary<string, MyFont> Fonts = new Dictionary<string, MyFont>();

    private static MyFont Font(string file)
    {
        lock (Fonts)
        {
            if (Fonts.TryGetValue(file, out var font))
                return font;

            // The game's own loader without its file system: the same XML read the same way.
            font = new MyFont(null, 1, dummyFont: true) { Spacing = 1 };
            var xml = new XmlDocument();
            xml.Load(Path.Combine(Bin64, "..", "Content", "Fonts", "white", file));
            typeof(MyFont).GetMethod("LoadFontXML", BindingFlags.NonPublic | BindingFlags.Instance, null, new[] { typeof(XmlNodeList) }, null)
                .Invoke(font, new object[] { xml.ChildNodes });
            Fonts[file] = font;
            return font;
        }
    }

    // The widest the text draws, in GUI widths, over every screen shape.
    private static float Widest(string text, string file, float scale) =>
        Screens.Max(s => Font(file).MeasureString(text, scale * s.Height / 1080f).X / Math.Min(s.Width, (int)(s.Height * 1.3333334f)));

    private static string Config([CallerFilePath] string here = "") =>
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(here), "..", "ClientPlugin", "Config.cs"));

    public static IEnumerable<object[]> Buttons() =>
        Regex.Matches(Config(), "\\[Button\\(\"([^\"]+)\"").Select(m => new object[] { m.Groups[1].Value });

    // Every row label: a label given in the attribute, else the property's name in words
    // (Tools.GetLabelOrDefault), and the section headings.
    public static IEnumerable<object[]> RowLabels()
    {
        var source = Config();
        foreach (Match m in Regex.Matches(source, "\\[(Checkbox|Slider|Dropdown|Keybind|Textbox|Color)\\((.*?)\\)\\]\\s*public\\s+\\S+\\s+(\\w+)", RegexOptions.Singleline))
        {
            var given = Regex.Match(m.Groups[2].Value, "label:\\s*\"([^\"]+)\"");
            yield return new object[] { m.Groups[1].Value, given.Success ? given.Groups[1].Value : Words(m.Groups[3].Value) };
        }

        foreach (Match m in Regex.Matches(source, "\\[Separator\\(\"([^\"]+)\""))
            yield return new object[] { "Separator", m.Groups[1].Value };
    }

    private static string Words(string name)
    {
        var words = Regex.Matches(name, "[A-Z][a-z]*").Select(w => w.Value).ToArray();
        return string.Join(" ", words.Select((w, i) => i == 0 ? w : w.ToLower()));
    }

    [Theory]
    [MemberData(nameof(Buttons))]
    public void ButtonTextFitsItsButton(string label)
    {
        foreach (var file in FontFiles)
        {
            var width = Widest(label, file, TextScale);
            output.WriteLine($"{file}: {width:F4} of {ButtonTextRoom:F4}");
            Assert.True(width <= ButtonTextRoom, $"\"{label}\" is {width:F4} wide in {file}, the button has {ButtonTextRoom:F4}");
        }
    }

    [Theory]
    [MemberData(nameof(RowLabels))]
    public void RowLabelLeavesTheControlRoom(string kind, string label)
    {
        var room = RowLabelRoom(kind);
        foreach (var file in FontFiles)
        {
            var width = Widest(label, file, TextScale);
            output.WriteLine($"{file}: {width:F4} of {room:F4}");
            Assert.True(width <= room, $"\"{label}\" is {width:F4} wide in {file}, a {kind} row's label has {room:F4}");
        }
    }

    // Review of main, 2026-12-15: every dropdown's items, as the template's Dropdown names them (the
    // enum's names split into words), with the row's label before the list.
    // MyGuiControlCombobox (decompiled 1.208) draws the selected item at scale 0.72 in an area its
    // width less the scroll bar thumb (46 of 1600), its margins (3 of 1600) and the 0.01 text offset,
    // clipped there (no shrink or ellipsis unless asked). The list fills the row after its label,
    // which takes at least Control.LabelMinWidth (0.18).
    private const float RowWidth = 0.44f;
    private const float LabelMinWidth = 0.18f;
    private const float ItemTextScale = 0.72f;
    private const float ComboboxTextInset = 46f / 1600f + 3f / 1600f + 0.01f;

    public static IEnumerable<object[]> DropdownItems()
    {
        foreach (Match m in Regex.Matches(Config(), "\\[Dropdown\\((.*?)\\)\\]\\s*public\\s+(\\w+)\\s+(\\w+)", RegexOptions.Singleline))
        {
            var given = Regex.Match(m.Groups[1].Value, "label:\\s*\"([^\"]+)\"");
            var label = given.Success ? given.Groups[1].Value : Words(m.Groups[3].Value);
            var type = typeof(ClientPlugin.MouseMode).Assembly.GetType("ClientPlugin." + m.Groups[2].Value, true);
            foreach (var name in Enum.GetNames(type))
                yield return new object[] { label, UnCamelCase(name) };
        }
    }

    // The template's Settings/Elements/Dropdown.cs UnCamelCase.
    private static string UnCamelCase(string text) =>
        Regex.Replace(Regex.Replace(text, @"(\P{Ll})(\P{Ll}\p{Ll})", "$1 $2"), @"(\p{Ll})(\P{Ll})", "$1 $2");

    [Theory]
    [MemberData(nameof(DropdownItems))]
    public void DropdownItemFitsItsList(string label, string item)
    {
        foreach (var file in FontFiles)
        {
            var room = RowWidth - Math.Max(LabelMinWidth, Widest(label, file, TextScale)) - ComboboxTextInset;
            var width = Widest(item, file, ItemTextScale);
            output.WriteLine($"{file}: \"{item}\" {width:F4} of {room:F4}");
            Assert.True(width <= room, $"\"{item}\" is {width:F4} wide in {file}, the \"{label}\" list has {room:F4}");
        }
    }

    // The measure itself: the old label ran past its button at every screen shape, by about a
    // fifth at 16:9 (the owner's report).
    [Fact]
    public void TheOldSaveLabelOverflowed()
    {
        var width = Widest("Save my settings to this cockpit", "FontDataPA.xml", TextScale);
        output.WriteLine($"{width:F4} of {ButtonTextRoom:F4}");
        Assert.True(width > ButtonTextRoom, $"{width:F4}");
    }
}
