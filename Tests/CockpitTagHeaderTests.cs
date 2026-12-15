using ClientPlugin;
using VRage.Game.ModAPI.Ingame.Utilities;
using Xunit;

namespace GvkShipCamera.Tests;

// Owner, 2026-12-14: "can you tag it as [Rover/Plane Camera]? then its more intuitive which modes people
// can at least type in (rover/plane). Also does it accept capital letters?" The header the button writes
// is [Rover/Plane Camera]; [ShipCamera] and [RoverCamera] still read. Section names, keys and words are
// read in any letter case.
public class CockpitTagHeaderTests
{
    private static readonly CameraValues Player = new CameraValues
    {
        Type = CameraType.Plane,
        InvertedView = false,
        NoseUp = 70f,
        NoseDown = 65f,
        ZoomMin = 2f,
        ZoomMax = 6f,
        PositionLag = 0.3f,
        PitchMin = -45f,
        PitchMax = 80f,
        RollLag = 0.45f,
        BankShare = 40f,
    };

    [Theory]
    [InlineData("[Rover/Plane Camera]")]
    [InlineData("[rover/plane camera]")]
    [InlineData("[ROVER/PLANE CAMERA]")]
    [InlineData("[rOvEr/PlAnE cAmErA]")]
    [InlineData("[Rover / Plane Camera]")]
    [InlineData("[Rover /Plane Camera]")]
    [InlineData("[Rover/ Plane Camera]")]
    [InlineData("[Rover/Plane  Camera]")]
    [InlineData("[ Rover / Plane Camera ]")]
    [InlineData("  [Rover/Plane Camera]  ")]
    [InlineData("[ShipCamera]")]
    [InlineData("[SHIPCAMERA]")]
    [InlineData("[shipcamera]")]
    [InlineData("[RoverCamera]")]
    [InlineData("[ROVERCAMERA]")]
    [InlineData("[roverCamera]")]
    public void EveryHeaderReadsInAnyCase(string header)
    {
        var tags = CockpitTags.Parse(header + "\nprofile=plane");
        Assert.True(tags.Found, header);
        Assert.Equal(CameraType.Plane, tags.Type);
    }

    [Theory]
    [InlineData("[Rover Plane Camera]")]
    [InlineData("[Rover/PlaneCamera]")]
    [InlineData("[Rover/Plane]")]
    [InlineData("[Plane/Rover Camera]")]
    [InlineData("[Rover/Plane Camera")]
    [InlineData("[Rover/Plane Cameras]")]
    [InlineData("[Rover//Plane Camera]")]
    [InlineData("[Rover Camera]")]
    public void OtherHeadersAreNotOurs(string header) =>
        Assert.False(CockpitTags.Parse(header + "\nprofile=plane").Found, header);

    // Keys and the words rover, plane, on, off, true, false, yes, no in any letter case.
    [Theory]
    [InlineData("Profile=PLANE")]
    [InlineData("PROFILE=Plane")]
    [InlineData("profile=pLaNe")]
    public void ProfileInAnyCase(string line)
    {
        var tags = CockpitTags.Parse("[ROVER/PLANE CAMERA]\n" + line);
        Assert.True(tags.HasType);
        Assert.Equal(CameraType.Plane, tags.Type);
        Assert.Null(tags.BadKey);
        Assert.Equal(CameraType.Rover, CockpitTags.Parse("[Rover/Plane Camera]\n" + line.Replace("PLANE", "ROVER").Replace("Plane", "Rover").Replace("pLaNe", "rOvEr")).Type);
    }

    [Theory]
    [InlineData("Inverted=On", true)]
    [InlineData("INVERTED=ON", true)]
    [InlineData("inverted=oN", true)]
    [InlineData("Inverted=OFF", false)]
    [InlineData("Inverted=Off", false)]
    [InlineData("Inverted=TRUE", true)]
    [InlineData("Inverted=True", true)]
    [InlineData("Inverted=FALSE", false)]
    [InlineData("Inverted=False", false)]
    [InlineData("Inverted=YES", true)]
    [InlineData("Inverted=Yes", true)]
    [InlineData("Inverted=NO", false)]
    [InlineData("Inverted=No", false)]
    public void OnOffWordsInAnyCase(string line, bool expected)
    {
        var tags = CockpitTags.Parse("[Rover/Plane Camera]\n" + line);
        Assert.True(tags.HasInverted, line);
        Assert.Equal(expected, tags.Inverted);
        Assert.Null(tags.BadKey);
    }

    [Theory]
    [InlineData("NOSEUP=70")]
    [InlineData("NoseUp=70")]
    [InlineData("NOSEDOWN=65")]
    [InlineData("NoseDown=65")]
    [InlineData("ZOOM=2-6")]
    [InlineData("Zoom=2-6")]
    [InlineData("LAG=0.1")]
    [InlineData("Lag=0.1")]
    [InlineData("LOOK=-45,80")]
    [InlineData("Look=-45,80")]
    public void KeysInAnyCase(string line)
    {
        var tags = CockpitTags.Parse("[Rover/Plane Camera]\n" + line);
        Assert.True(tags.Any, line);
        Assert.Null(tags.BadKey);
    }

    // The README's example before the rename still reads.
    [Fact]
    public void TheOldReadmeExampleStillReads()
    {
        var old = "[ShipCamera]\nprofile=plane\ninverted=off\nnoseup=70\nnosedown=65\nzoom=2-6\nlag=0.1\nlook=-45,80\n";
        var tags = CockpitTags.Parse(old);
        Assert.Null(tags.BadKey);
        var applied = CockpitTags.Apply(Player, tags, true);
        var expected = Player;
        expected.PositionLag = 0.1f;
        Assert.Equal(expected, applied);
    }

    [Fact]
    public void TheNewReadmeExampleReads()
    {
        var tags = CockpitTags.Parse("[Rover/Plane Camera]\nprofile=plane\n");
        Assert.True(tags.HasType);
        Assert.Equal(CameraType.Plane, tags.Type);
    }

    // ---- The writer and the header ----

    [Fact]
    public void ANewSectionGetsTheNewHeader()
    {
        Assert.Equal("[Rover/Plane Camera]", CockpitTags.Header);
        Assert.True(CockpitTags.Write("", Player, out var text) == CockpitTags.WriteResult.Written);
        Assert.StartsWith("[Rover/Plane Camera]\n", text);
        Assert.True(CockpitTags.Write("[Script]\nx=1\n", Player, out text) == CockpitTags.WriteResult.Written);
        Assert.Equal("[Script]\nx=1\n\n[Rover/Plane Camera]\n" + CockpitTags.Body(Player, "\n"), text);
    }

    // An existing section keeps its header exactly as typed, under any of the three names; a second
    // press leaves the text alone.
    [Theory]
    [InlineData("[ROVER / PLANE CAMERA]")]
    [InlineData("[rover/plane camera]")]
    [InlineData("  [ Rover/Plane  Camera ]")]
    [InlineData("[ShipCamera]")]
    [InlineData("[shipCAMERA]")]
    [InlineData("[RoverCamera]")]
    public void AnExistingHeaderIsKept(string header)
    {
        var before = "[Script]\nx=1\n\n" + header + "\nprofile=rover\n\n[End]\n";
        Assert.Equal(CockpitTags.WriteResult.Written, CockpitTags.Write(before, Player, out var once));
        Assert.Equal("[Script]\nx=1\n\n" + header + "\n" + CockpitTags.Body(Player, "\n") + "\n[End]\n", once);
        Assert.Equal(CockpitTags.WriteResult.Unchanged, CockpitTags.Write(once, Player, out var twice));
        Assert.Same(once, twice);
        Assert.Equal(Player, CockpitTags.Apply(Player, CockpitTags.Parse(once), true));
    }

    [Fact]
    public void TheClipboardUsesTheNewHeader()
    {
        var copied = CockpitTags.ClipboardText(Player);
        Assert.StartsWith("[Rover/Plane Camera]\r\n", copied);
        Assert.Equal(Player, CockpitTags.Apply(Player, CockpitTags.Parse(copied), true));
    }

    // ---- The game's own INI reader (MyIni), as programmable block scripts use it ----

    // MyIni reads a Custom Data holding our section beside a script's: the whole text parses, our
    // section comes through as a section of its own (by its name in any case), and the script's keys
    // are untouched by it.
    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public void MyIniReadsCustomDataWithOurSection(string newline)
    {
        CockpitTags.Write("[Script]" + newline + "speed=12" + newline + "name=Hauler" + newline, Player, out var text);
        var ini = new MyIni();
        Assert.True(ini.TryParse(text, out var result), result.ToString());
        Assert.True(ini.ContainsSection("Rover/Plane Camera"));
        Assert.True(ini.ContainsSection("ROVER/PLANE CAMERA"));
        Assert.Equal(12, ini.Get("Script", "speed").ToInt32());
        Assert.Equal("Hauler", ini.Get("Script", "name").ToString());
        Assert.Equal("plane", ini.Get("Rover/Plane Camera", "profile").ToString());
        Assert.Equal("2-6", ini.Get("Rover/Plane Camera", "zoom").ToString());

        // A script that reads only its own section, and one that saves its settings back, leave ours alone.
        var own = new MyIni();
        Assert.True(own.TryParse(text, "Script", out result), result.ToString());
        Assert.Equal(12, own.Get("Script", "speed").ToInt32());
        ini.Set("Script", "speed", 14);
        var saved = ini.ToString();
        var tags = CockpitTags.Parse(saved);
        Assert.Equal(Player, CockpitTags.Apply(Player, tags, true));
    }

    // The README's advice: a '#' comment line stops MyIni reading the whole text, a ';' one doesn't.
    [Fact]
    public void MyIniTakesSemicolonCommentsOnly()
    {
        Assert.True(new MyIni().TryParse("[Rover/Plane Camera]\n; jets\nprofile=plane\n[Script]\nx=1\n"));
        Assert.False(new MyIni().TryParse("[Rover/Plane Camera]\n# jets\nprofile=plane\n[Script]\nx=1\n"));
        Assert.Equal(CameraType.Plane, CockpitTags.Parse("[Rover/Plane Camera]\n# jets\nprofile=plane\n").Type);
    }

    // With spaces around the slash too.
    [Fact]
    public void MyIniTakesSpacesAroundTheSlash()
    {
        var ini = new MyIni();
        Assert.True(ini.TryParse("[Rover / Plane Camera]\nprofile=plane\n[Script]\nx=1\n", out var result), result.ToString());
        Assert.True(ini.ContainsSection("Rover / Plane Camera"));
        Assert.Equal(1, ini.Get("Script", "x").ToInt32());
    }
}
