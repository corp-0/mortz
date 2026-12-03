namespace Mortz.Core.Match.Configuration;

public static class GameModes
{
    public static bool IsSameMode(ModeRulesSnapshot mode, ModeRulesSnapshot rules)
    {
        if (mode.Teams != rules.Teams)
            return false;
        if (mode.EndCondition.GetType() != rules.EndCondition.GetType())
            return false;
        if (mode.Objective.GetType() != rules.Objective.GetType())
            return false;
        return mode.Respawn.GetType() == rules.Respawn.GetType();
    }
}
