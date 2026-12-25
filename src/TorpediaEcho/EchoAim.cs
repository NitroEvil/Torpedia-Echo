using Brutal.ImGuiApi;
using Brutal.Numerics;
using Torpedia;
using Torpedia.App;
using Torpedia.Rendering;
using Torpedia.Ui;
using Torpedia.Util;

namespace TorpediaEcho;

/// <summary>
/// The aiming step between a tube's Fire order and its launch. The game's target reticle takes the place of the mouse
/// pointer over the world; a left click fires at that point, and a right click or Escape calls it off.
/// </summary>
internal static class EchoAim
{
    private const float _reticleSize = 44f;

    private static EchoTube? _tube;

    // False until the left button is seen up, so the click that chose Fire does not also pick the target.
    private static bool _armed;

    private static int _endedAt = -1;

    /// <summary>
    /// Whether mouse clicks on the world belong to the aiming. This includes the frame of the click that ended it.
    /// </summary>
    internal static bool HasMouse => _tube is not null || _endedAt == ImGui.GetFrameCount();

    internal static void Begin(EchoTube tube)
    {
        _tube = tube;
        _armed = false;
    }

    internal static void Draw()
    {
        if (_tube is not { } tube)
        {
            return;
        }
        if (tube.IsDestroying || !tube.CanFire || ImGui.IsMouseClicked(ImGuiMouseButton.Right) || ImGui.IsKeyPressed(ImGuiKey.Escape))
        {
            End();
            return;
        }
        if (!_armed)
        {
            _armed = !ImGui.IsMouseDown(ImGuiMouseButton.Left);
        }
        // Over a window the pointer is the player's again.
        if (ImGui.GetIO().WantCaptureMouse)
        {
            return;
        }
        ImGui.SetMouseCursor(ImGuiMouseCursor.None);
        TextureRef icon = Game.Instance.ImGuiManager.TargetReticleIcon;
        // Drawn from the point that will be fired at, so the two cannot differ.
        WorldPosition mouse = CursorManager.MouseWorldPosition;
        float2 target = new(mouse.X, mouse.Y);
        float2 centre = WorldDraw.WorldToScreen(target);
        float2 half = new(_reticleSize / 2f, _reticleSize / 2f);
        WorldDraw.DrawIconScreen(in icon, centre - half, centre + half, Colors.LightGreen);
        if (_armed && ImGui.IsMouseClicked(ImGuiMouseButton.Left))
        {
            tube.FireAt(target);
            End();
        }
    }

    private static void End()
    {
        _tube = null;
        _endedAt = ImGui.GetFrameCount();
    }
}
