using backend.Models;

namespace backend.Services;

/// <summary>
/// Average monthly income and spending over up to <see cref="Months"/> complete months, counted from the first
/// month with data, so someone who linked a bank two months ago is averaged over two months, not six. The health
/// score and savings goals both read it from here, so their surplus cannot differ. Callers pass counted rows
/// (<see cref="TransactionCategory.CountedInSummaries"/>) from accounts included in totals.
/// </summary>
/// <param name="Rows">The rows inside the window, for figures a caller derives from the same months.</param>
public sealed record MonthlyAverages(int MonthsComplete, decimal Income, decimal Spending, IReadOnlyList<Transaction> Rows)
{
    public const int Months = 6;

    private static readonly Func<Transaction, bool> IsSpending = TransactionCategory.IsSpending.Compile();

    /// <summary>First day of the window that ends where <paramref name="today"/>'s month begins.</summary>
    public static DateOnly WindowStart(DateOnly today) => new DateOnly(today.Year, today.Month, 1).AddMonths(-Months);

    public static MonthlyAverages From(IEnumerable<Transaction> rows, DateOnly today)
    {
        var start = WindowStart(today);
        var end = new DateOnly(today.Year, today.Month, 1);
        var counted = rows.Where(row => row.Date >= start && row.Date < end).ToList();
        if (counted.Count == 0)
        {
            return new MonthlyAverages(0, 0m, 0m, counted);
        }

        var first = counted.Min(row => row.Date);
        var months = (end.Year - first.Year) * 12 + end.Month - first.Month;
        var income = counted.Where(row => !IsSpending(row)).Sum(row => row.Amount);
        var net = counted.Sum(row => row.Amount);
        return new MonthlyAverages(months, income / months, (income - net) / months, counted);
    }
}
