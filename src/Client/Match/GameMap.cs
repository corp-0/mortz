using Chickensoft.AutoInject;
using Chickensoft.Introspection;
using Godot;
using Mortz.Client.Content;
using Mortz.Client.Logging;
using Mortz.Client.Presentation;
using Mortz.Client.Session;
using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Terrain;
using Mortz.Extensions;
using Serilog;

namespace Mortz.Client.Match;

/// <summary>The loaded map on screen: layer sprites, collision mask, and carve events.</summary>
[Meta(typeof(IAutoNode))]
public partial class GameMap : Node2D
{
    private const double BLAST_MEMORY_SECONDS = 3;
    private const int MAX_REMEMBERED_CARVES = 16;

    private static readonly ILogger _log = MortzLog.For("client");

    private static readonly Color _hole = new(0, 0, 0, 0);

    public override void _Notification(int what) => this.Notify(what);

    [Export] private Sprite2D _background = null!;
    [Export] private Sprite2D _solid = null!;
    [Export] private Sprite2D _destructible = null!;
    [Export] private Sprite2D _replayTerrain = null!;
    [Export] private BloodOverlay _blood = null!;

    public TerrainMask Mask => Session.World.Terrain!;
    public BloodOverlay Blood => _blood;

    public event Action<EntityId, Vector2, int>? Exploded;

    public event Action<EntityId?, Vector2, List<(Vector2 Position, Color Color)>>? GroundRemoved;

    [Dependency] private ClientSession Session => this.DependOn<ClientSession>();

    private readonly Dictionary<BlastKey, PresentedBlast> _presentedBlasts = [];
    private ZoneOverlay? _zoneOverlay;
    private MapPackage _map = null!;

    private Image _destructibleImage = null!;
    private ImageTexture _destructibleTexture = null!;
    private Image _replayTerrainImage = null!;
    private ImageTexture _replayTerrainTexture = null!;
    private readonly List<(BlastKey Blast, List<(Vector2 Position, Color Color)> Pixels)> _recentCarves = [];
    private List<(Vector2 Position, Color Color)> _activeReplayPixels = [];

    /// <summary>Must be called right after instantiating, before entering the tree.</summary>
    public void Initialize(MapPackage map)
    {
        _map = map;
        _destructibleImage = (Image)map.Destructible.Duplicate();
        _destructibleTexture = ImageTexture.CreateFromImage(_destructibleImage);
        _replayTerrainImage = Image.CreateEmpty(map.Width, map.Height, false, Image.Format.Rgba8);
        _replayTerrainTexture = ImageTexture.CreateFromImage(_replayTerrainImage);

        _background.Texture = ImageTexture.CreateFromImage(map.Background);
        _solid.Texture = ImageTexture.CreateFromImage(map.Solid);
        _destructible.Texture = _destructibleTexture;
        _replayTerrain.Texture = _replayTerrainTexture;
        _blood.Initialize(map.Width, map.Height);

        if (map.Zones.All.Count > 0)
        {
            _zoneOverlay = new ZoneOverlay { Visible = false };
            _zoneOverlay.Initialize(map.Zones);
            AddChild(_zoneOverlay);
        }
    }

    /// <summary>Zones are debug/editor markup, not part of the normal map art.</summary>
    public void SetZonesVisible(bool visible)
    {
        if (_zoneOverlay != null)
            _zoneOverlay.Visible = visible;
    }

    public void OnResolved()
    {
        RedrawAll();
        this.Subscribe(() => Session.WorldChanged += OnWorldChanged, () => Session.WorldChanged -= OnWorldChanged);
        this.Subscribe(() => Session.TerrainTouched += OnTerrainTouched,
            () => Session.TerrainTouched -= OnTerrainTouched);
    }

    public override void _Process(double delta)
    {
        ForgetOldBlasts(delta);
        PresentPredictedBlasts();
    }

    public List<(Vector2 Position, Color Color)> FindCarvePixels(EntityId explosion)
    {
        Entity entity = Session.World[explosion];
        if (!entity.Exists || !entity.TryGet(out Explosion blast))
            return [];
        BlastKey key = new(entity.FindTarget<Shooter>()?.Id, blast.CarveSeq);
        int index = _recentCarves.FindLastIndex(carve => carve.Blast == key);
        if (index < 0)
            return [];
        return _recentCarves[index].Pixels;
    }

    private void ForgetOldBlasts(double delta)
    {
        List<BlastKey> keys = [.. _presentedBlasts.Keys];
        foreach (BlastKey key in keys)
        {
            PresentedBlast blast = _presentedBlasts[key];
            double age = blast.Age + delta;
            if (age > BLAST_MEMORY_SECONDS)
                _presentedBlasts.Remove(key);
            else
                _presentedBlasts[key] = blast with { Age = age };
        }
    }

    private void PresentPredictedBlasts()
    {
        if (Session.World.Terrain is null)
            return;
        foreach ((Entity explosion, Explosion blast, Position position) in Session.World.Query<Explosion, Position>())
        {
            if (explosion.Id.Value >= 0)
                continue;
            BlastKey key = new(explosion.FindTarget<Shooter>()?.Id, blast.CarveSeq);
            if (_presentedBlasts.ContainsKey(key))
                continue;
            Vector2 center = position.Value.ToVector2();
            _presentedBlasts[key] = new PresentedBlast(center, 0);
            PresentBlast(explosion.Id, center, blast.Radius);
        }
    }

    private bool WasPresented(Entity explosion, Explosion blast, Vector2 center)
    {
        BlastKey key = new(explosion.FindTarget<Shooter>()?.Id, blast.CarveSeq);
        if (!_presentedBlasts.TryGetValue(key, out PresentedBlast presented))
            return false;
        return presented.At.DistanceSquaredTo(center) <= blast.Radius * blast.Radius;
    }

    private void PresentBlast(EntityId explosion, Vector2 center, int radius)
    {
        Exploded?.Invoke(explosion, center, radius);
        EraseLooseBlood((int)center.X, (int)center.Y, radius);
    }

    private void OnWorldChanged(Dirty changed)
    {
        if (changed.IsTerrainReset)
            ResetTerrain();

        foreach (EntityId id in changed.Spawns)
        {
            Entity entity = Session.World[id];
            if (!entity.TryGet(out Explosion explosion) || !entity.TryGet(out Position position))
                continue;
            Vector2 center = position.Value.ToVector2();
            if (WasPresented(entity, explosion, center))
                continue;
            PresentBlast(id, center, explosion.Radius);
        }
    }

    private void OnTerrainTouched(IReadOnlyList<TerrainCarved> circles)
    {
        bool hasChanged = false;
        foreach (TerrainCarved circle in circles)
        {
            List<(Vector2 Position, Color Color)> debris = Repaint(circle, ref hasChanged);
            if (debris.Count == 0)
                continue;
            Entity? explosion = FindExplosionAt(circle);
            if (explosion is { } blast)
                RememberCarve(new BlastKey(blast.FindTarget<Shooter>()?.Id, blast.Get<Explosion>().CarveSeq), debris);
            GroundRemoved?.Invoke(explosion?.Id, new Vector2(circle.X, circle.Y), debris);
        }

        if (hasChanged)
            _destructibleTexture.Update(_destructibleImage);
    }

    private Entity? FindExplosionAt(TerrainCarved circle)
    {
        Entity? found = null;
        foreach ((Entity explosion, Explosion blast, Position position) in Session.World.Query<Explosion, Position>())
        {
            if (blast.Radius != circle.Radius)
                continue;
            if ((int)position.Value.X != circle.X || (int)position.Value.Y != circle.Y)
                continue;
            found = explosion;
        }

        return found;
    }

    private List<(Vector2 Position, Color Color)> Repaint(TerrainCarved circle, ref bool hasChanged)
    {
        List<(Vector2 Position, Color Color)> debris = [];
        for (int y = circle.Y - circle.Radius; y <= circle.Y + circle.Radius; y++)
        {
            for (int x = circle.X - circle.Radius; x <= circle.X + circle.Radius; x++)
            {
                if (x < 0 || y < 0 || x >= _map.Width || y >= _map.Height)
                    continue;
                Color shown = _destructibleImage.GetPixel(x, y);
                if (!Mask.IsSolid(x, y))
                {
                    if (shown.A <= 0)
                        continue;
                    debris.Add((new Vector2(x, y), shown));
                    _destructibleImage.SetPixel(x, y, _hole);
                    hasChanged = true;
                    continue;
                }

                if (shown.A > 0)
                    continue;
                Color original = _map.Destructible.GetPixel(x, y);
                if (original.A <= 0)
                    continue;
                _destructibleImage.SetPixel(x, y, original);
                hasChanged = true;
            }
        }

        return debris;
    }

    private void ResetTerrain()
    {
        _presentedBlasts.Clear();
        _recentCarves.Clear();
        RedrawAll();
    }

    private void RedrawAll()
    {
        if (Session.World.Terrain is not { } mask)
            return;
        _destructibleImage.CopyFrom(_map.Destructible);
        for (int y = 0; y < _map.Height; y++)
        {
            for (int x = 0; x < _map.Width; x++)
            {
                if (!mask.IsSolid(x, y))
                    _destructibleImage.SetPixel(x, y, _hole);
            }
        }

        _destructibleTexture.Update(_destructibleImage);
    }

    /// <summary>Visually rebuild the pixels the winning blast removed. Mask and
    /// image stay carved, only the overlay shows the pre-impact floor.</summary>
    public void BeginReplayTerrain(FinalKill final)
    {
        EndReplayTerrain();
        if (final.Explosion is not { } explosion)
            return;
        List<(Vector2 Position, Color Color)> pixels = FindCarvePixels(explosion);
        if (pixels.Count == 0)
            return;

        _activeReplayPixels = pixels;
        foreach ((Vector2 position, Color color) in _activeReplayPixels)
        {
            _replayTerrainImage.SetPixel((int)position.X, (int)position.Y, color);
        }
        _replayTerrainTexture.Update(_replayTerrainImage);
        _replayTerrain.Visible = true;
    }

    /// <summary>The replay reached the authoritative impact: reveal the real
    /// carved terrain underneath the temporary pre-impact pixels.</summary>
    public void ShowReplayImpact() => _replayTerrain.Visible = false;

    public void EndReplayTerrain()
    {
        _replayTerrain.Visible = false;
        if (_activeReplayPixels.Count == 0)
            return;
        foreach ((Vector2 position, Color _) in _activeReplayPixels)
        {
            _replayTerrainImage.SetPixel((int)position.X, (int)position.Y, _hole);
        }
        _replayTerrainTexture.Update(_replayTerrainImage);
        _activeReplayPixels = [];
    }

    private void RememberCarve(BlastKey blast, List<(Vector2 Position, Color Color)> pixels)
    {
        _recentCarves.Add((blast, pixels));
        if (_recentCarves.Count > MAX_REMEMBERED_CARVES)
            _recentCarves.RemoveAt(0);
    }

    /// <summary>Wipe blood off every blast cell with no ground left under it;
    /// stains on surviving rock stay.</summary>
    private void EraseLooseBlood(int x, int y, int radius)
    {
        int r2 = radius * radius;
        for (int py = y - radius; py <= y + radius; py++)
        {
            for (int px = x - radius; px <= x + radius; px++)
            {
                int dx = px - x, dy = py - y;
                if (dx * dx + dy * dy <= r2 && !Mask.IsSolid(px, py))
                    _blood.Erase(px, py);
            }
        }
    }

    private readonly record struct BlastKey(EntityId? Firer, int Seq);

    private readonly record struct PresentedBlast(Vector2 At, double Age);
}
