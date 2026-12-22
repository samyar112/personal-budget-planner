using backend.DTOs;
using backend.Models;

namespace backend.Services;

/// <summary>
/// The plan for one goal from the average monthly surplus: no database and no clock. Each goal is worked out on
/// its own, as if the whole surplus went to it.
/// </summary>
public static class GoalPlan
{
    public const string Reached = "reached";
    public const string NoHistory = "no_history";
    public const string NoSurplus = "no_surplus";
    public const string Overdue = "overdue";
    public const string Behind = "behind";
    public const string OnTrack = "on_track";

    // A finish date further out than this says nothing useful, and a tiny surplus could overflow DateOnly.
    private const int MaxMonths = 1200;

    public static GoalResponse For(SavingsGoal goal, decimal? surplus, DateOnly today)
    {
        var remaining = Math.Max(goal.TargetAmount - goal.SavedAmount, 0m);
        var progress = remaining == 0m ? 100 : (int)Math.Floor(goal.SavedAmount / goal.TargetAmount * 100m);

        DateOnly? finish = null;
        if (remaining > 0m && surplus is > 0m)
        {
            var months = Math.Ceiling(remaining / surplus.Value);
            if (months <= MaxMonths)
            {
                finish = today.AddMonths((int)months);
            }
        }

        decimal? monthly = null;
        if (remaining > 0m)
        {
            if (goal.TargetDate is not { } date)
            {
                monthly = surplus is > 0m ? Math.Min(surplus.Value, remaining) : null;
            }
            else if (date >= today)
            {
                // Rounded up to the cent, so paying it every month does not fall short.
                monthly = Math.Ceiling(remaining / Math.Max(MonthsUntil(today, date), 1) * 100m) / 100m;
            }
        }

        var status = remaining == 0m ? Reached
            : goal.TargetDate < today ? Overdue
            : surplus is null ? NoHistory
            : surplus <= 0m ? NoSurplus
            : goal.TargetDate is { } due && (finish is null || finish > due) ? Behind
            : OnTrack;

        return new GoalResponse(
            goal.Id, goal.Name, goal.TargetAmount, goal.SavedAmount, goal.TargetDate,
            progress, monthly, finish, status);
    }

    /// <summary>Whole months, so whole monthly payments, between the two dates.</summary>
    private static int MonthsUntil(DateOnly from, DateOnly to)
    {
        var months = (to.Year - from.Year) * 12 + to.Month - from.Month;
        return from.AddMonths(months) > to ? months - 1 : months;
    }
}
