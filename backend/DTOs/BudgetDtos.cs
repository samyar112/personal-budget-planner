namespace backend.DTOs;

/// <summary>Sets or changes a category's monthly limit. Must be above zero.</summary>
public sealed record SetBudgetRequest(decimal MonthlyLimit);

/// <summary>
/// One budget for the current calendar month. <c>Spent</c> uses the same rules as the spending-by-category
/// endpoint, so the two agree. <c>Remaining</c> goes negative when the category is over.
/// </summary>
public sealed record BudgetResponse(string Category, decimal MonthlyLimit, decimal Spent, decimal Remaining);

/// <summary>
/// A category's average monthly spending over the last three full calendar months, rounded to whole
/// dollars. Used to pre-fill a new limit. Only categories with spending appear.
/// </summary>
public sealed record BudgetSuggestionResponse(string Category, decimal AverageMonthlySpend);

/// <summary>The caller's budgets for one calendar month, largest limit first, with suggestions for new ones.</summary>
public sealed record BudgetListResponse(
    int Year,
    int Month,
    IReadOnlyList<BudgetResponse> Budgets,
    IReadOnlyList<BudgetSuggestionResponse> Suggestions);
