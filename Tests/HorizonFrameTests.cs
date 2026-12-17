using ClientPlugin;
using Xunit;

namespace GvkShipCamera.Tests;

// The INVERTED VIEW label draws when the HUD screen's Draw finishes, but only in a HUD draw where the
// horizon method ran, so it shows and hides with the HUD as it did when it drew inside that method.
public class HorizonFrameTests
{
    [Fact]
    public void NoLabelInAHudDrawWhereTheHorizonDidNotRun()
    {
        var frame = new HorizonFrame();
        Assert.False(frame.Take());
    }

    [Fact]
    public void TheLabelDrawsInTheHudDrawThatRanTheHorizon()
    {
        var frame = new HorizonFrame();
        frame.Mark();
        Assert.True(frame.Take());
    }

    [Fact]
    public void AMarkIsUsedOnceSoTheNextHudDrawWithoutTheHorizonShowsNoLabel()
    {
        var frame = new HorizonFrame();
        frame.Mark();
        Assert.True(frame.Take());
        Assert.False(frame.Take());
    }

    [Fact]
    public void ARepeatedMarkInOneHudDrawStillDrawsOneLabel()
    {
        var frame = new HorizonFrame();
        frame.Mark();
        frame.Mark();
        Assert.True(frame.Take());
        Assert.False(frame.Take());
    }
}
