using System;

namespace HappyCheats.Core;

// Compiled into both the module and the in-game plugin.
internal static class DearbnbRules
{
    internal const string Version = "1.0.0";
    internal const string Assembly = "Dearbnb_Data/Managed/Gameshaft.dll";
    internal const string Sha256 = "dd383f362e7aab27921f1cdce1401fd277bb8bb3e1dd176471e0afc117e1e948";
    internal const string Money = "dearbnb_money", Budget = "dearbnb_budget", Skills = "dearbnb_skills", Rank = "dearbnb_rank";
    internal const int MoneyLimit = 10_000_000, BudgetLimit = 1_000_000, SkillLimit = 1_000;
    internal const int Lifetime = 8;

    internal static int? Validate(string action, decimal? value)
    {
        int max = action switch {
            Money => MoneyLimit, Budget => BudgetLimit, Skills => SkillLimit,
            Rank or "disable_all" => 0,
            _ => throw new ArgumentException("Unknown Dearbnb control.")
        };
        if (max == 0)
        {
            if (value.HasValue) throw new ArgumentException("This action takes no amount.");
            return null;
        }
        if (value is null || value < 1 || value > max || decimal.Truncate(value.Value) != value)
            throw new ArgumentOutOfRangeException(nameof(value), $"Enter a whole amount from 1 to {max}.");
        return (int)value;
    }
}
