namespace ClientPlugin;

// Whether the HUD's artificial horizon method ran in the current HUD draw. The INVERTED VIEW label
// draws once the HUD screen's Draw finishes (HudDrawPatch), not inside the horizon method: other
// plugins that smooth the horizon tag the first text drawn inside that method as the altitude readout
// (SmoothFrames, PluginHub review of 1.2.0), so a label drawn there took the tag. The label still
// shows only in the HUD draws where vanilla draws the horizon: not in the minimal HUD or a cutscene,
// and only where there is natural gravity.
public sealed class HorizonFrame
{
    private bool drawn;

    public void Mark() => drawn = true;

    // True once per Mark: the label draws in the same HUD draw that ran the horizon, and never again
    // from a stale mark.
    public bool Take()
    {
        var was = drawn;
        drawn = false;
        return was;
    }
}
