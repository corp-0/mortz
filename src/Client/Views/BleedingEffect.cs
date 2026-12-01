using Godot;
using Mortz.Client.Audio;
using Mortz.Client.Replication;
using Mortz.Core.Sim;

namespace Mortz.Client.Views;

[GlobalClass]
public partial class BleedingEffect : PlayerVfx
{
    [Export] private SpriteMirror _wounds = null!;
    [Export] private CpuParticles2D _blood = null!;

    [Export(PropertyHint.Range, "0.1,5.0,0.1")]
    private float _minimumBurstInterval = 0.7f;

    [Export(PropertyHint.Range, "0.1,5.0,0.1")]
    private float _maximumBurstInterval = 1.4f;

    private readonly RandomNumberGenerator _random = new();
    private bool _active;
    private byte _maxHealth;
    private float _untilBurst;

    public override void _Ready()
    {
        Visible = false;
        SetProcess(false);
    }

    public override void Attach(PlayerRig rig, ISfx sfx)
    {
        _random.Randomize();
        _wounds.Attach(rig);
        _wounds.SetShaderParameter("seed", _random.RandfRange(0f, 1000f));
    }

    public override void Configure(PlayerStats stats) => _maxHealth = stats.MaxHealth;

    public override void Apply(in RenderPlayer player, PlayerViewTransition transitions)
    {
        SetActive(player.Simulation.IsAtCriticalHealth(_maxHealth));
        if (_active)
            _wounds.Follow();
    }

    public override void _Process(double delta)
    {
        _untilBurst -= (float)delta;
        if (_untilBurst > 0f)
        {
            return;
        }

        _blood.Restart();
        ScheduleBurst();
    }

    private void SetActive(bool active)
    {
        if (_active == active)
        {
            return;
        }

        _active = active;
        Visible = active;
        SetProcess(active);
        if (active)
        {
            ScheduleBurst();
        }
        else
        {
            _blood.Emitting = false;
        }
    }

    private void ScheduleBurst() =>
        _untilBurst = _random.RandfRange(
            _minimumBurstInterval,
            MathF.Max(_minimumBurstInterval, _maximumBurstInterval));
}
