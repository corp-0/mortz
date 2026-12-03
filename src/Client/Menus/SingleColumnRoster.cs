using Chickensoft.AutoInject;
using Chickensoft.Introspection;
using Godot;
using Mortz.Client.Session;
using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Extensions;

namespace Mortz.Client.Menus;

/// <summary>Free-for-all lobby roster: one slot per player, one column.</summary>
[Meta(typeof(IAutoNode))]
public partial class SingleColumnRoster : ScrollContainer
{
    [Export] private VBoxContainer _players = null!;
    [Export] private PackedScene _slotScene = null!;

    [Dependency] private ClientSession Session => this.DependOn<ClientSession>();

    private readonly Dictionary<EntityId, PlayerSlot> _slots = [];

    public override void _Notification(int what) => this.Notify(what);

    public void OnResolved()
    {
        this.Subscribe(() => Session.WorldChanged += OnWorldChanged, () => Session.WorldChanged -= OnWorldChanged);
        Render();
    }

    private void OnWorldChanged(Dirty changed) => Render();

    private void Render()
    {
        if (!IsInsideTree())
            return;
        IReadOnlyList<(Entity Entity, PlayerName A)> players = Session.World.Query<PlayerName>();
        RemoveDepartedSlots(players);
        Entity? local = Session.Player;
        int index = 0;
        foreach ((Entity player, _) in players)
        {
            PlayerSlot slot = GetOrAddSlot(player.Id);
            slot.Bind(player, local);
            _players.MoveChild(slot, index);
            index++;
        }
    }

    private void RemoveDepartedSlots(IReadOnlyList<(Entity Entity, PlayerName A)> players)
    {
        HashSet<EntityId> present = [];
        foreach ((Entity player, _) in players)
        {
            present.Add(player.Id);
        }

        foreach ((EntityId id, PlayerSlot slot) in _slots.ToArray())
        {
            if (present.Contains(id))
                continue;
            _slots.Remove(id);
            _players.RemoveChild(slot);
            slot.QueueFree();
        }
    }

    private PlayerSlot GetOrAddSlot(EntityId id)
    {
        if (_slots.TryGetValue(id, out PlayerSlot? slot))
            return slot;
        slot = _slotScene.Instantiate<PlayerSlot>();
        _players.AddChild(slot);
        _slots.Add(id, slot);
        return slot;
    }
}
