using Chickensoft.AutoInject;
using Chickensoft.Introspection;
using Godot;
using Mortz.Client.Audio;
using Mortz.Client.Replay;
using Mortz.Client.Session;
using Mortz.Client.Views;
using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Extensions;

namespace Mortz.Client.Match;

[Meta(typeof(IAutoNode))]
public partial class MortarClient : Node
{
    // Successive parries climb a pentatonic scale, louder each step since
    // pitching up thins the sound.
    private static readonly float[] _parryPitches =
        Array.ConvertAll([0, 2, 4, 7, 9, 12], st => Mathf.Pow(2f, st / 12f));

    private const float PARRY_GAIN_DB_PER_STEP = 1f;
    private const double PARRY_CHAIN_SECONDS = 2;

    [Export] private LocalPlayerController _localPlayer = null!;
    [Export] private MortarViewManager _views = null!;
    [Export] private FinalKillReplay _finalKillReplay = null!;

    [Dependency] private ISfx Sfx => this.DependOn<ISfx>();

    [Dependency] private ClientSession Session => this.DependOn<ClientSession>();

    private int _parryStep;
    private double _sinceParry = double.MaxValue;

    public MortarViewManager ViewManager => _views;

    public override void _Notification(int what) => this.Notify(what);

    public void OnResolved() =>
        this.Subscribe(() => Session.WorldChanged += OnWorldChanged, () => Session.WorldChanged -= OnWorldChanged);

    public override void _Process(double delta) => _sinceParry += delta;

    private void OnWorldChanged(Dirty changed)
    {
        foreach (EntityId id in changed.Spawns)
        {
            Entity entity = Session.World[id];
            if (id.Value < 0 || !entity.TryGet(out Position position))
                continue;
            if (IsFiredByOther(entity) && !changed.IsProjection)
                Sfx.PlayAt(Sfx.Sounds.MortarFire, position.Value.ToVector2());
            if (entity.Has<Deflection>())
                PlayParrySound(position.Value.ToVector2());
        }
    }

    private bool IsFiredByOther(Entity entity)
    {
        if (!entity.Has<ShellSeq>())
            return false;
        return entity.FindTarget<Shooter>() != Session.Player;
    }

    private void PlayParrySound(Vector2 at)
    {
        if (_sinceParry > PARRY_CHAIN_SECONDS)
            _parryStep = 0;
        _sinceParry = 0;
        int step = Math.Min(_parryStep, _parryPitches.Length - 1);
        _parryStep++;
        Sfx.PlayAt(Sfx.Sounds.ParrySuccess, at, _parryPitches[step], step * PARRY_GAIN_DB_PER_STEP);
    }
}
