using Mortz.Core.Match.Configuration;
using Xunit;

namespace Mortz.Runtime.Tests.Core.Match;

public class EscalatingRespawnTests
{
    [Theory]
    [InlineData(2, 1, 4, 1UL, 180)]
    [InlineData(2, 1, 4, ulong.MaxValue, 240)]
    [InlineData(0, 1, 4, 0UL, 1)]
    [InlineData(0.35f, 0, 1, 0UL, 21)]
    [InlineData(1, 1, 1092.25f, ulong.MaxValue, ushort.MaxValue)]
    public void DelayIsCappedBeforeConversion(float baseDelay, float increase, float maximum,
        ulong previousDeaths, int expected)
    {
        EscalatingRespawnRulesSnapshot rules = new EscalatingRespawnRules
        {
            BaseDelay = baseDelay,
            Increase = increase,
            MaximumDelay = maximum,
        }.ToSnapshot();
        Assert.Equal(expected, rules.DelayTicks(previousDeaths));
    }
}
