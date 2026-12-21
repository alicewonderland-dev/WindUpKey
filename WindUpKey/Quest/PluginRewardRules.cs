using System;
using WindUpKey.Protocol;

namespace WindUpKey.Quest;

/// <summary>
/// What another plugin's reward request came to. The numbers are the IPC contract (docs in IPC.md): never renumber them,
/// only add. None may say how much wind a doll has, or whether a reward fit under max.
/// </summary>
public enum PluginRewardResult
{
    /// <summary>Accepted (or, for a status check, would be).</summary>
    Ok = 0,

    /// <summary>The player hasn't allowed rewards from other plugins.</summary>
    Disabled = 1,

    /// <summary>No character is ready, or (springs) the relay can't pay now. Try again later.</summary>
    NotReady = 2,

    /// <summary>Wind only: the player isn't a doll.</summary>
    NotADoll = 3,

    /// <summary>The doll is on vacation.</summary>
    OnVacation = 4,

    /// <summary>Zero, negative, not a number, or over the limit for one call.</summary>
    InvalidAmount = 5,

    /// <summary>More than is left of today's allowance (shared by every plugin). Nothing was given.</summary>
    DailyLimit = 6,

    /// <summary>Not called on the framework thread.</summary>
    WrongThread = 7,
}

/// <summary>What other plugins have given a character since the last daily reset.</summary>
[Serializable]
public sealed class PluginRewardUsage
{
    public DateTimeOffset? PeriodStartUtc { get; set; }

    public double WindHours { get; set; }

    public int Springs { get; set; }

    public PluginRewardUsage Clone() => (PluginRewardUsage)MemberwiseClone();
}

/// <summary>The daily allowance for rewards from other plugins, all of them together. No Dalamud dependency.</summary>
public static class PluginRewardRules
{
    public const double MaxWindHoursPerDay = 24;

    /// <summary>
    /// Before a winder's doubling. Well under the relay's <see cref="SpringRules.MaxQuestLinesPerDay"/>, which the quest
    /// board shares, so plugins can't use up what the board earns.
    /// </summary>
    public const int MaxSpringsPerDay = 5;

    /// <summary>Takes <paramref name="hours"/> from today's allowance: all of it, or nothing.</summary>
    public static PluginRewardResult TakeWind(PluginRewardUsage usage, double hours, DateTimeOffset now)
    {
        if (!double.IsFinite(hours) || hours <= 0 || hours > MaxWindHoursPerDay)
            return PluginRewardResult.InvalidAmount;

        StartPeriod(usage, now);
        // The hair lets fractions that add up to exactly the limit through.
        if (usage.WindHours + hours > MaxWindHoursPerDay + 1e-9)
            return PluginRewardResult.DailyLimit;

        usage.WindHours += hours;
        return PluginRewardResult.Ok;
    }

    /// <summary>Takes <paramref name="springs"/> from today's allowance: all of them, or none.</summary>
    public static PluginRewardResult TakeSprings(PluginRewardUsage usage, int springs, DateTimeOffset now)
    {
        if (springs <= 0 || springs > MaxSpringsPerDay)
            return PluginRewardResult.InvalidAmount;

        StartPeriod(usage, now);
        if (springs > MaxSpringsPerDay - usage.Springs)
            return PluginRewardResult.DailyLimit;

        usage.Springs += springs;
        return PluginRewardResult.Ok;
    }

    private static void StartPeriod(PluginRewardUsage usage, DateTimeOffset now)
    {
        // At or after: a PC clock set back doesn't hand out a second allowance.
        var period = SpringRules.DailyPeriodStart(now);
        if (usage.PeriodStartUtc >= period)
            return;

        usage.PeriodStartUtc = period;
        usage.WindHours = 0;
        usage.Springs = 0;
    }
}
