using Godot;
using Mortz.Core.Components;
using Mortz.Core.Ecs;

namespace Mortz.Client.Menus;

public partial class TeamPlayerSlot : PanelContainer
{
    [Signal] public delegate void SwapPressedEventHandler();

    [Export] private Label _name = null!;
    [Export] private Label _wins = null!;
    [Export] private Label _readyDot = null!;
    [Export] private Button _swap = null!;
    [Export] private Color _readyColor = new("86efac");
    [Export] private Color _waitingColor = new("94a3b8");

    public void Bind(Entity player, Entity? local, bool canSwap)
    {
        string name = player.Get<PlayerName>().Value;
        if (player == local)
            name = $"{name} (you)";
        bool isReady = player.Has<Ready>();
        _name.Text = name;
        _wins.Text = $"{player.Find<Wins>()?.Count ?? 0}W";
        _readyDot.Modulate = isReady ? _readyColor : _waitingColor;
        TooltipText = $"{name}\n{DescribePing(player)}";
        Entity? offerer = canSwap ? local : null;
        _swap.Visible = offerer is not null;
        if (offerer is { } self)
            BindSwap(self, player);
    }

    public void OnSwapPressed() => EmitSignal(SignalName.SwapPressed);

    private void BindSwap(Entity local, Entity opponent)
    {
        bool isOutgoing = local.Relates<SwapPartner>(opponent);
        bool isIncoming = opponent.Relates<SwapPartner>(local);
        string text = "SWAP";
        Color modulate = Colors.White;
        if (isOutgoing)
        {
            text = "CANCEL";
        }
        else if (isIncoming)
        {
            text = "ACCEPT";
            modulate = _readyColor;
        }

        _swap.Text = text;
        _swap.Modulate = modulate;
    }

    private static string DescribePing(Entity player)
    {
        if (player.Find<Ping>() is not { } ping)
            return "... ms";
        return $"{ping.Ms} ms";
    }
}
