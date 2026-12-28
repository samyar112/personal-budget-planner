namespace backend.DTOs;

/// <summary>Creates or replaces a goal. <c>TargetDate</c> is optional.</summary>
public sealed record SaveGoalRequest(string Name, decimal TargetAmount, decimal SavedAmount, DateOnly? TargetDate);

/// <summary>
/// One goal with its plan, worked out on every read. <c>Status</c> is one of <c>reached</c>, <c>no_history</c>
/// (no complete month of transactions), <c>no_surplus</c>, <c>overdue</c> (the target date has passed),
/// <c>behind</c> (the date needs more per month than the surplus) or <c>on_track</c>. <c>MonthlyAmount</c> is what
/// to set aside each month: enough to meet the target date when there is one, otherwise the whole surplus.
/// <c>EstimatedFinish</c> assumes the whole surplus goes to this goal and is null without a surplus.
/// </summary>
public sealed record GoalResponse(
    Guid Id,
    string Name,
    decimal TargetAmount,
    decimal SavedAmount,
    DateOnly? TargetDate,
    int ProgressPercent,
    decimal? MonthlyAmount,
    DateOnly? EstimatedFinish,
    string Status);

/// <summary>
/// The caller's goals, oldest first. <c>MonthlySurplus</c> is average income minus average spending, by the same
/// rules as the health score; null when there is no complete month yet, negative when spending is higher.
/// </summary>
public sealed record GoalListResponse(decimal? MonthlySurplus, int MonthsAveraged, IReadOnlyList<GoalResponse> Goals);
