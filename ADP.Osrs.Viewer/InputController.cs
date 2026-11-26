using Raylib_cs;

namespace ADP.Osrs.Viewer;

/// <summary>Everything the keyboard can do. Mouse clicks and camera movement are handled separately.</summary>
internal enum ViewerAction
{
    PlaneUp,
    PlaneDown,
    NextAlgorithm,
    NextTransportMode,
    TogglePause,
    StepOne,
    SpeedUp,
    SlowDown,
    FinishReplay,
    Clear,
    Benchmark,
    ToggleTiles,
    ToggleWalls,
    ToggleBands,
    Home,
    ToggleHelp,
    DebugPattern,
}

/// <summary>Reads keyboard and mouse each frame and tells the app what to do.</summary>
internal sealed class InputController
{
    /// <summary>Key, the name used in the help overlay and by --press, the action, and whether holding the key repeats it.</summary>
    private static readonly (KeyboardKey Key, string Name, ViewerAction Action, bool Repeats)[] Bindings =
    {
        (KeyboardKey.PageUp, "PageUp", ViewerAction.PlaneUp, false),
        (KeyboardKey.PageDown, "PageDown", ViewerAction.PlaneDown, false),
        (KeyboardKey.Tab, "Tab", ViewerAction.NextAlgorithm, false),
        (KeyboardKey.T, "T", ViewerAction.NextTransportMode, false),
        (KeyboardKey.Space, "Space", ViewerAction.TogglePause, false),
        (KeyboardKey.N, "N", ViewerAction.StepOne, true),
        (KeyboardKey.RightBracket, "]", ViewerAction.SpeedUp, true),
        (KeyboardKey.LeftBracket, "[", ViewerAction.SlowDown, true),
        (KeyboardKey.End, "End", ViewerAction.FinishReplay, false),
        (KeyboardKey.R, "R", ViewerAction.Clear, false),
        (KeyboardKey.Backspace, "Backspace", ViewerAction.Clear, false),
        (KeyboardKey.B, "B", ViewerAction.Benchmark, false),
        (KeyboardKey.M, "M", ViewerAction.ToggleTiles, false),
        (KeyboardKey.W, "W", ViewerAction.ToggleWalls, false),
        (KeyboardKey.D, "D", ViewerAction.ToggleBands, false),
        (KeyboardKey.Home, "Home", ViewerAction.Home, false),
        (KeyboardKey.F1, "F1", ViewerAction.ToggleHelp, false),
        (KeyboardKey.F9, "F9", ViewerAction.DebugPattern, false),
    };

    public static IEnumerable<string> KeyNames => Bindings.Select(binding => binding.Name);

    /// <summary>Translates a key name such as "F9" or "]" to its action (used by --press).</summary>
    public static bool TryParseKey(string name, out ViewerAction action)
    {
        foreach (var binding in Bindings)
        {
            if (string.Equals(binding.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                action = binding.Action;
                return true;
            }
        }

        action = default;
        return false;
    }

    public void Update(ViewerApp app)
    {
        app.Camera.UpdateFromMouse();

        foreach (var binding in Bindings)
        {
            if (Raylib.IsKeyPressed(binding.Key) || (binding.Repeats && Raylib.IsKeyPressedRepeat(binding.Key)))
            {
                app.Do(binding.Action);
            }
        }

        if (Raylib.IsMouseButtonPressed(MouseButton.Left))
        {
            app.ClickTile(app.Camera.TileAt(Raylib.GetMousePosition()));
        }
    }
}
