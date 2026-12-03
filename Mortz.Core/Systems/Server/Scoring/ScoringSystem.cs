using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Match.Configuration;
using Mortz.Core.Match.Scoring;
using Mortz.Core.Sim;
using Death = Mortz.Core.Components.Death;

namespace Mortz.Core.Systems.Server.Scoring;

[System(Stage.RULES, typeof(ObjectiveSystem))]
internal sealed class ScoringSystem : ISystem
{
    public void Run(StageContext stage)
    {
        if (stage.World.FindSingle<MatchPhase>() is not (Entity match, _))
            return;
        World world = stage.World;
        ModeRulesSnapshot rules = match.Get<ModeRulesSetting>().Value;
        int elapsed = stage.Tick - match.Get<PlayStart>().Tick;
        Decide(world, match, rules, elapsed, null);
        foreach ((Entity death, Death _) in world.Query<Death>())
        {
            if (death.Has<DeathCause>())
                continue;
            Score(world, rules, death);
            Decide(world, match, rules, elapsed, death);
        }

        CallMatchPoint(world, match, rules);
    }

    private static void Decide(World world, Entity match, ModeRulesSnapshot rules, int elapsed, Entity? death)
    {
        if (match.FindTarget<Winner>() is not null)
            return;
        Dictionary<Victor, Entity> contenders = [];
        if (rules.EndCondition.Winner(elapsed, ReadScores(world, rules, contenders)) is not { } victor)
            return;
        match.Relate<Winner>(contenders[victor]);
        if (death is { } finalBlow && rules.FinalReplay)
            finalBlow.Relate<FinalBlow>(match);
    }

    private static void CallMatchPoint(World world, Entity match, ModeRulesSnapshot rules)
    {
        Dictionary<Victor, Entity> contenders = [];
        MatchPoint? point = null;
        if (match.FindTarget<Winner>() is null)
            point = rules.EndCondition.MatchPoint(ReadScores(world, rules, contenders));
        Entity? leader = null;
        if (point?.Leader is { } victor)
            leader = contenders[victor];
        foreach (Entity previous in match.Targets<Leader>())
        {
            if (previous != leader)
                match.Unrelate<Leader>(previous);
        }

        if (leader is { } led)
            match.Relate<Leader>(led);
        if (point is null)
            match.RemoveIfPresent<OnMatchPoint>();
        else
            match.Set(new OnMatchPoint(point.Remaining));
    }

    private static Scores ReadScores(World world, ModeRulesSnapshot rules, Dictionary<Victor, Entity> contenders)
    {
        bool isKills = rules.Score == ScoreMetric.KILLS;
        List<ContenderScore> values = [];
        if (rules.Teams)
        {
            foreach ((Entity team, TeamSide side) in world.Query<TeamSide>())
            {
                if (!HasSeatedMember(team))
                    continue;
                Victor victor = new Victor.Team(side.Value);
                contenders[victor] = team;
                values.Add(new ContenderScore(victor, Pick(team, isKills)));
            }

            return new Scores(values, rules.Score.HigherIsBetter());
        }

        foreach ((Entity body, Entity player) in world.Relations<Owner>())
        {
            Victor victor = new Victor.Player(player.Id.Value);
            contenders[victor] = player;
            values.Add(new ContenderScore(victor, Pick(body, isKills)));
        }

        values.Sort((a, b) => ((Victor.Player)a.Contender).Id.CompareTo(((Victor.Player)b.Contender).Id));
        return new Scores(values, rules.Score.HigherIsBetter());
    }

    private static bool HasSeatedMember(Entity team)
    {
        foreach (Entity member in team.TargetedBy<Squad>())
        {
            if (member.Body is not null)
                return true;
        }

        return false;
    }

    private static int Pick(Entity holder, bool isKills)
    {
        if (isKills)
            return holder.Find<Kills>()?.Value ?? 0;
        return holder.Find<DeathCount>()?.Value ?? 0;
    }

    private static void Score(World world, ModeRulesSnapshot rules, Entity death)
    {
        Entity victim = death.GetTarget<Victim>();
        Entity? killer = death.FindTarget<Actor>();
        DeathKind kind = Classify(death, victim, killer);
        death.Set(new DeathCause(kind));
        if (victim.Body is { } victimBody)
            victimBody.Set(new DeathCount((victimBody.Find<DeathCount>()?.Value ?? 0) + 1));
        if (victim.FindTarget<Squad>() is { } victimTeam)
            victimTeam.Set(new DeathCount((victimTeam.Find<DeathCount>()?.Value ?? 0) + 1));
        if (kind == DeathKind.KILL && killer is { } credited)
            AddKills(credited, +1);

        if (kind is DeathKind.FALL or DeathKind.SUICIDE)
            Penalize(world, rules, death, victim);
    }

    private static DeathKind Classify(Entity death, Entity victim, Entity? killer)
    {
        if (death.Has<Fell>())
            return DeathKind.FALL;
        if (killer is not { } credited)
            return DeathKind.UNCREDITED;
        if (credited == victim)
            return DeathKind.SUICIDE;
        if (credited.FindTarget<Squad>() is { } side && victim.FindTarget<Squad>() == side)
            return DeathKind.TEAM_KILL;
        return DeathKind.KILL;
    }

    private static void Penalize(World world, ModeRulesSnapshot rules, Entity death, Entity victim)
    {
        switch (rules.SuicidePenalty)
        {
            case SuicidePenalty.NONE:
                return;
            case SuicidePenalty.KILL_NO_NEGATIVE:
                if (victim.Body is { } body && (body.Find<Kills>()?.Value ?? 0) > 0)
                    AddKills(victim, -1);
                return;
            case SuicidePenalty.KILL:
                AddKills(victim, -1);
                return;
            case SuicidePenalty.REWARD_CLOSEST_ENEMY:
                if (FindNearestEnemy(world, victim, death.Get<Position>().Value) is { } enemy)
                    AddKills(enemy, +1);
                return;
        }
    }

    private static void AddKills(Entity player, int delta)
    {
        if (player.Body is { } body)
            body.Set(new Kills((body.Find<Kills>()?.Value ?? 0) + delta));

        if (player.FindTarget<Squad>() is { } team)
            team.Set(new Kills((team.Find<Kills>()?.Value ?? 0) + delta));
    }

    private static Entity? FindNearestEnemy(World world, Entity victim, Vec2 at)
    {
        Entity? victimTeam = victim.FindTarget<Squad>();
        Entity? nearest = null;
        float best = float.MaxValue;
        foreach ((Entity body, BodyBox _, Position position) in world.QueryWithout<Dead, BodyBox, Position>())
        {
            Entity player = body.GetTarget<Owner>();
            if (player == victim)
                continue;
            if (victimTeam is { } side && player.FindTarget<Squad>() == side)
                continue;
            float distance = (position.Value - at).LengthSquared();
            if (distance >= best)
                continue;
            best = distance;
            nearest = player;
        }

        return nearest;
    }
}
