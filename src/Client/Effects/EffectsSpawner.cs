using Chickensoft.AutoInject;
using Chickensoft.Introspection;
using Godot;
using Mortz.Client.Audio;
using Mortz.Client.Match;
using Mortz.Client.Presentation;
using Mortz.Client.Replay;
using Mortz.Client.Session;
using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Extensions;

namespace Mortz.Client.Effects;

/// <summary>
/// Spawns the one-shot cosmetic bursts (explosions, terrain debris, death
/// gibs) as its own children, keeping particles out of the terrain and player
/// nodes. The presentation controller chooses when decisive effects play.
/// </summary>
[Meta(typeof(IAutoNode))]
public partial class EffectsSpawner : Node2D
{
    private Node2D _liveEffects = null!;
    private Node2D _replayEffects = null!;
    private List<(Vector2 Position, Color Color)> _replayDebris = [];

    [Dependency]
    private GameMap Map => this.DependOn<GameMap>();

    [Dependency]
    private ISfx Sfx => this.DependOn<ISfx>();

    [Dependency]
    private ClientSession Session => this.DependOn<ClientSession>();

    public override void _Notification(int what) => this.Notify(what);

    public void OnReady()
    {
        _liveEffects = NewContainer("LiveEffects");
        _replayEffects = NewContainer("ReplayEffects");
    }

    public void OnResolved()
    {
        this.Subscribe(() => Session.WorldChanged += OnWorldChanged, () => Session.WorldChanged -= OnWorldChanged);
        this.Subscribe(() => Map.Exploded += OnExploded, () => Map.Exploded -= OnExploded);
        this.Subscribe(() => Map.GroundRemoved += OnGroundRemoved,
            () => Map.GroundRemoved -= OnGroundRemoved);
    }

    private void OnExploded(EntityId explosion, Vector2 center, int radius)
    {
        if (IsFinalBlast(explosion))
            return;
        Sfx.PlayAt(Sfx.Sounds.ShellImpact, center);
        _liveEffects.AddChild(CarveBurst.Explosion(center, radius));
    }

    private void OnGroundRemoved(EntityId? explosion, Vector2 center, List<(Vector2 Position, Color Color)> debris)
    {
        if (explosion is { } id && IsFinalBlast(id))
            return;
        _liveEffects.AddChild(CarveBurst.Create(center, debris));
    }

    private void OnWorldChanged(Dirty changed)
    {
        foreach (EntityId id in changed.Spawns)
        {
            Entity entity = Session.World[id];
            if (!entity.Has<Death>() || !entity.TryGet(out Position position))
                continue;
            if (IsFinalBlow(id))
                continue;
            Vector2 at = position.Value.ToVector2();
            Sfx.PlayAt(Sfx.Sounds.DeathScream, at);
            _liveEffects.AddChild(GibBurst.Create(at, Map.Mask, Map.Blood.Paint));
        }
    }

    public void BeginReplay(FinalKill final)
    {
        ReplaceContainer(ref _liveEffects, "LiveEffects");
        ClearReplayPass();
        _replayDebris = FindReplayDebris(final);
    }

    private void ClearReplayPass() => ReplaceContainer(ref _replayEffects, "ReplayEffects");

    public void PlayReplayImpact(FinalKill final)
    {
        Vector2 death = final.DeathAt.ToVector2();
        if (final.ImpactAt is { } impactAt)
        {
            Vector2 impact = impactAt.ToVector2();
            Sfx.PlayAt(Sfx.Sounds.ShellImpact, impact);
            CarveBurst explosion = CarveBurst.Explosion(impact, final.BlastRadius);
            explosion.PlaybackSpeed = ClientClock.TimeScale;
            _replayEffects.AddChild(explosion);
            if (_replayDebris.Count > 0)
            {
                CarveBurst debris = CarveBurst.Create(impact, _replayDebris);
                debris.PlaybackSpeed = ClientClock.TimeScale;
                _replayEffects.AddChild(debris);
            }
        }
        Sfx.PlayAt(Sfx.Sounds.DeathScream, death);
        GibBurst gibs = GibBurst.Create(death, Map.Mask, (_, _, _) => { });
        gibs.PlaybackSpeed = ClientClock.TimeScale;
        _replayEffects.AddChild(gibs);
    }

    public void EndReplay()
    {
        // Keep the impact visible after the normal camera is restored; normal
        // node cleanup owns the remaining cosmetic particles.
        _replayDebris = [];
    }

    public void PlayWithoutReplay(FinalKill final)
    {
        ClearReplayPass();
        _replayDebris = FindReplayDebris(final);
        PlayReplayImpact(final);
        _replayDebris = [];
    }

    private List<(Vector2 Position, Color Color)> FindReplayDebris(FinalKill final)
    {
        if (final.Explosion is not { } explosion)
            return [];
        return Map.FindCarvePixels(explosion);
    }

    private bool IsFinalBlow(EntityId death) => ReadFinalKill() is { } final && final.Death == death;

    private bool IsFinalBlast(EntityId explosion) => ReadFinalKill() is { } final && final.Explosion == explosion;

    private FinalKill? ReadFinalKill() => FinalKill.Read(Session.World, Session.World.Tick);

    private Node2D NewContainer(string name)
    {
        Node2D container = new() { Name = name };
        AddChild(container);
        return container;
    }

    private void ReplaceContainer(ref Node2D container, string name)
    {
        container.Visible = false;
        container.QueueFree();
        container = NewContainer(name);
    }
}
