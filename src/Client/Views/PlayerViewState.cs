using Godot;
using Mortz.Protocol.Replication;

namespace Mortz.Client.Views;

/// <summary>Everything needed to present one player for one rendered frame.</summary>
public readonly record struct PlayerViewState(
    Vector2 Feet,
    byte Aim,
    byte Ammo,
    byte ReloadTicks,
    byte Health,
    ushort RespawnTicks,
    byte ParryTicks,
    byte DashCooldown,
    byte SpawnImmunityTicks,
    PlayerPresentationState Presentation = default,
    byte HelmetStyle = 0, byte BodyStyle = 0, byte ArmorColor = 0);
