using Godot;
using Mortz.Core.Components;
using Mortz.Core.Ecs;

namespace Mortz.Client.Menus;

public partial class PlayerSlot : PanelContainer
{
    [Export] private Label _name = null!;
    [Export] private Label _wins = null!;
    [Export] private Label _ping = null!;
    [Export] private Label _state = null!;
    [Export] private Color _readyColor = new("86efac");
    [Export] private Color _waitingColor = new("94a3b8");

    public void Bind(Entity player, Entity? local)
    {
        string name = player.Get<PlayerName>().Value;
        if (player == local)
            name = $"{name} (you)";
        bool isReady = player.Has<Ready>();
        int wins = player.Find<Wins>()?.Count ?? 0;
        _name.Text = name;
        _wins.Text = wins == 1 ? "1 WIN" : $"{wins} WINS";
        _ping.Text = DescribePing(player);
        _state.Text = isReady ? "READY" : "WAITING";
        _state.Modulate = isReady ? _readyColor : _waitingColor;
    }

    private static string DescribePing(Entity player)
    {
        if (player.Find<Ping>() is not { } ping)
            return "... ms";
        return $"{ping.Ms} ms";
    }
}
