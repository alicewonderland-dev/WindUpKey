using WindUpKey.Protocol;
using WindUpKey.Quest;

namespace WindUpKey.Tests;

/// <summary>Rewards other plugins give over IPC: the daily allowance, and springs kept apart from the board's.</summary>
public class PluginRewardTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 16, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(PluginRewardRules.MaxWindHoursPerDay + 1)]
    public void BadWind_IsInvalid_AndUsesNothing(double hours)
    {
        var usage = new PluginRewardUsage();
        Assert.Equal(PluginRewardResult.InvalidAmount, PluginRewardRules.TakeWind(usage, hours, Now));
        Assert.Equal(0, usage.WindHours);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(int.MinValue)]
    [InlineData(int.MaxValue)]
    public void BadSprings_AreInvalid_AndUseNothing(int springs)
    {
        var usage = new PluginRewardUsage();
        Assert.Equal(PluginRewardResult.InvalidAmount, PluginRewardRules.TakeSprings(usage, springs, Now));
        Assert.Equal(0, usage.Springs);
    }

    [Fact]
    public void Wind_IsAllOrNothing_UntilTheDailyReset()
    {
        var usage = new PluginRewardUsage();
        Assert.Equal(PluginRewardResult.Ok, PluginRewardRules.TakeWind(usage, 20, Now));
        Assert.Equal(PluginRewardResult.DailyLimit, PluginRewardRules.TakeWind(usage, 5, Now));
        Assert.Equal(PluginRewardResult.Ok, PluginRewardRules.TakeWind(usage, 4, Now));
        Assert.Equal(PluginRewardResult.DailyLimit, PluginRewardRules.TakeWind(usage, 0.5, Now));

        // 15:00 UTC the next day.
        Assert.Equal(PluginRewardResult.DailyLimit, PluginRewardRules.TakeWind(usage, 1, Now.AddHours(22)));
        Assert.Equal(PluginRewardResult.Ok, PluginRewardRules.TakeWind(usage, 24, Now.AddHours(23)));
    }

    [Fact]
    public void FractionsAddingUpToTheLimit_AllFit()
    {
        var usage = new PluginRewardUsage();
        for (var i = 0; i < 240; i++)
            Assert.Equal(PluginRewardResult.Ok, PluginRewardRules.TakeWind(usage, 0.1, Now));
        Assert.Equal(PluginRewardResult.DailyLimit, PluginRewardRules.TakeWind(usage, 0.1, Now));
    }

    [Fact]
    public void Springs_HaveTheirOwnAllowance_AndAClockSetBackGivesNoMore()
    {
        var usage = new PluginRewardUsage();
        Assert.Equal(PluginRewardResult.Ok, PluginRewardRules.TakeWind(usage, 24, Now));
        Assert.Equal(PluginRewardResult.Ok, PluginRewardRules.TakeSprings(usage, PluginRewardRules.MaxSpringsPerDay, Now));
        Assert.Equal(PluginRewardResult.DailyLimit, PluginRewardRules.TakeSprings(usage, 1, Now));
        Assert.Equal(PluginRewardResult.DailyLimit, PluginRewardRules.TakeSprings(usage, 1, Now.AddDays(-2)));
        Assert.Equal(PluginRewardResult.Ok, PluginRewardRules.TakeSprings(usage, 1, Now.AddDays(1)));
    }

    [Fact]
    public void ThePluginAllowance_LeavesTheBoardMostOfTheRelaysDay() =>
        Assert.True(PluginRewardRules.MaxSpringsPerDay <= SpringRules.MaxQuestLinesPerDay / 4);

    [Fact]
    public void PluginSprings_NeverShareABatchWithTheBoardOrEachOther()
    {
        var state = new QuestBoardState();
        var id = 0;
        string NewId() => $"g{++id}";
        QuestBoardEngine.AddSpringLines(state, 1, NewId);
        QuestBoardEngine.AddSpringLines(state, 2, NewId, "A");
        QuestBoardEngine.AddSpringLines(state, 1, NewId, "B");
        QuestBoardEngine.AddSpringLines(state, 1, NewId, "A");
        QuestBoardEngine.AddSpringLines(state, 1, NewId);

        Assert.Equal([(null, 2), ("A", 3), ("B", 1)], state.PendingSpringGrants.Select(g => (g.Source, g.Lines)));
        Assert.Equal([null, "A", "B"], state.Clone().PendingSpringGrants.Select(g => g.Source));
    }

    [Fact]
    public void Usage_IsClonedWithTheBoard_AndRestoredWhenMissing()
    {
        var state = new QuestBoardState();
        PluginRewardRules.TakeSprings(state.PluginRewards, 2, Now);
        var clone = state.Clone();
        PluginRewardRules.TakeSprings(state.PluginRewards, 1, Now);
        Assert.Equal(2, clone.PluginRewards.Springs);

        state.PluginRewards = null!;
        Assert.NotNull(state.Clone().PluginRewards);
        state.Normalize();
        Assert.NotNull(state.PluginRewards);
    }

    /// <summary>The numbers are the IPC contract.</summary>
    [Fact]
    public void ResultCodes_NeverChange() =>
        Assert.Equal(
            ["Ok=0", "Disabled=1", "NotReady=2", "NotADoll=3", "OnVacation=4", "InvalidAmount=5", "DailyLimit=6", "WrongThread=7"],
            Enum.GetValues<PluginRewardResult>().Select(r => $"{r}={(int)r}"));
}
