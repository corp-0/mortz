using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Match.Configuration;
using Mortz.Core.Match.Objectives;
using Mortz.Core.Sim;
using Mortz.Core.Sim.Modifiers;
using Mortz.Core.Systems.Helpers;

namespace Mortz.Core.Systems.Server.Scoring;

[System(Stage.RULES)]
internal sealed class ObjectiveSystem : ISystem
{
    public void Run(StageContext stage)
    {
        if (stage.World.FindSingle<MatchPhase>() is not (Entity match, _) || match.FindTarget<Winner>() is not null)
            return;
        if (match.Get<ModeRulesSetting>().Value.Objective is not DeadlockObjectiveRulesSnapshot rules)
            return;
        if (stage.World.Query<TeamSide>() is not [(Entity blue, _), (Entity red, _)])
            return;
        bool isBlueIn = IsOccupying(stage.World, blue);
        bool isRedIn = IsOccupying(stage.World, red);
        Advance(rules, blue, red, isBlueIn, isRedIn);
        decimal capacity = DeadlockObjective.CAPACITY;
        if (blue.Get<CaptureProgress>().Value == capacity)
            match.Relate<Winner>(blue);
        else if (red.Get<CaptureProgress>().Value == capacity)
            match.Relate<Winner>(red);
    }

    private static bool IsOccupying(World world, Entity team)
    {
        foreach (Entity member in team.TargetedBy<Squad>())
        {
            if (member.Body is not { } body)
                continue;
            if (body.Has<Dead>() || !body.TryGet(out Position position))
                continue;
            if (IsInControlZone(world.Zones, BodyShape.FindCenter(position.Value)))
                return true;
        }

        return false;
    }

    private static bool IsInControlZone(MapZones zones, Vec2 center)
    {
        foreach (MapZone zone in zones.All)
        {
            if (zone.HasTag(DeadlockObjectiveRules.CONTROL_TAG) && zone.Shape.Contains(center))
                return true;
        }

        return false;
    }

    private static void Advance(DeadlockObjectiveRulesSnapshot rules, Entity blueTally, Entity redTally,
        bool isBlueIn, bool isRedIn)
    {
        decimal capacity = DeadlockObjective.CAPACITY;
        int capture = rules.CaptureSpeed;
        bool isBlueDecaying = SampleAbsence(blueTally, isBlueIn, rules.AbsenceDelayTicks);
        bool isRedDecaying = SampleAbsence(redTally, isRedIn, rules.AbsenceDelayTicks);
        decimal blue = blueTally.Find<CaptureProgress>()?.Value ?? 0;
        decimal red = redTally.Find<CaptureProgress>()?.Value ?? 0;
        if (isBlueDecaying)
            blue = Math.Max(0, blue - rules.DecaySpeed);
        if (isRedDecaying)
            red = Math.Max(0, red - rules.DecaySpeed);
        decimal gap = capacity - blue - red;
        if (isBlueIn && isRedIn && gap <= 2m * capture)
        {
            decimal difference = blue - red;
            blue = (capacity + difference) / 2;
            red = (capacity - difference) / 2;
        }
        else if (isBlueIn && isRedIn)
        {
            blue += capture;
            red += capture;
        }
        else if (isBlueIn)
        {
            blue = Math.Min(blue + capture, capacity - red);
        }
        else if (isRedIn)
        {
            red = Math.Min(red + capture, capacity - blue);
        }

        Write(blueTally, blue, isBlueIn, isBlueDecaying);
        Write(redTally, red, isRedIn, isRedDecaying);
    }

    private static bool SampleAbsence(Entity tally, bool isIn, int grace)
    {
        if (isIn)
        {
            tally.Set(new Absence(0));
            return false;
        }

        int absence = tally.Find<Absence>()?.Ticks ?? 0;
        if (absence == grace)
            return true;
        tally.Set(new Absence(absence + 1));
        return false;
    }

    private static void Write(Entity tally, decimal progress, bool isIn, bool isDecaying)
    {
        tally.Set(new CaptureProgress(progress));
        tally.Toggle<Occupying>(isIn);
        tally.Toggle<Decaying>(isDecaying);
    }
}
