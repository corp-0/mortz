using Mortz.Core.Ecs;
using Mortz.Core.Match.Configuration;

namespace Mortz.Core.Components;

[Component]
public readonly record struct ModeRulesSetting(ModeRulesSnapshot Value);

[Component]
public readonly record struct PhysicsSetting(PhysicsSnapshot Value);

[Component]
public readonly record struct CombatSetting(CombatSnapshot Value);
