using Godot;
using Mortz.Core.Sim;

namespace Mortz.Client.Views;

public partial class SimBox : Node2D
{
    public override void _Draw() =>
        DrawRect(new Rect2(
                -SimConfig.PLAYER_HALF_WIDTH, -SimConfig.PLAYER_HALF_HEIGHT,
                SimConfig.PLAYER_HALF_WIDTH * 2, SimConfig.PLAYER_HALF_HEIGHT * 2),
            Colors.Lime, filled: false);
}
