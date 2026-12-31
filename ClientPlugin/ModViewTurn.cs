using VRageMath;

namespace ClientPlugin;

// A view turn a mod or script asks for, such as WW2-WitM Flight Assist's Free look only, which hands
// the cockpit's rotation input to the cockpit's view. In a seat with ship control the game turns the
// view only while looking around (MyDX9Gui.HandleInputAfterSimulation), so any other turn is a
// mod's, and free look on Alt treats it as Alt held. Kept free of game calls so the tests can reach it.
public struct ModViewTurn
{
    // A mod turns the view only on frames with input, so the look holds this long after its last
    // turn (half a second): a slow mouse or a quick lift of it doesn't start the swing back.
    public const int HoldFrames = 30;

    private bool turned;
    private int lastFrame;
    // This frame's rotation input before camera-relative steering, and what the cockpit was handed.
    private Vector2 unsteered;
    private Vector2 steered;

    public bool Active(int frame) => turned && frame - lastFrame <= HoldFrames;

    public void Steered(Vector2 before, Vector2 after)
    {
        unsteered = before;
        steered = after;
    }

    // One view turn of the driven cockpit; gamesOwn while looking around or in a seat without ship
    // control. Returns what to turn the camera by. A mod's first turn comes before steering has
    // paused, so the mod read the steered input from the cockpit: the camera gets the input as it
    // was before steering.
    public Vector2 Turn(Vector2 turn, bool gamesOwn, int frame)
    {
        if (gamesOwn || turn == Vector2.Zero)
            return turn;

        turned = true;
        lastFrame = frame;
        var own = turn == steered ? unsteered : turn;
        steered = Vector2.Zero;
        return own;
    }
}
