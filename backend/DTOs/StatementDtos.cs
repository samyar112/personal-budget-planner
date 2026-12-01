namespace backend.DTOs;

/// <summary>
/// Result of one upload. <c>Skipped</c> counts lines already in the ledger from an earlier upload of the
/// same statement, so uploading twice is safe and says so.
/// </summary>
public sealed record StatementUploadResponse(Guid AccountId, int Imported, int Skipped);

/// <summary>
/// A statement account: rows from uploaded PDFs, out of every total until the user includes it. <c>Mask</c>
/// is the last four digits printed on the statement, never the full number. <c>MonthsCovered</c> counts
/// calendar months with at least one row; <c>MissingMonths</c> are the empty months between the first and
/// last row, so the page can say which statement is missing. <c>MatchesLinkedAccount</c> means a linked bank
/// account has the same last four digits, so including it would count those rows twice.
/// </summary>
public sealed record StatementAccountResponse(
    Guid Id,
    string Name,
    string? Mask,
    int TransactionCount,
    DateOnly? FirstDate,
    DateOnly? LastDate,
    bool IncludeInInsights,
    int MonthsCovered,
    IReadOnlyList<CalendarMonth> MissingMonths,
    bool MatchesLinkedAccount);

/// <summary>Turns a statement account's rows on or off in totals, charts, the health score and AI tips.</summary>
public sealed record StatementInclusionRequest(bool IncludeInInsights);

/// <summary>
/// One statement account's figures and rows, newest first. Income, expenses and net follow the same rules
/// as the main summary, computed over this account only.
/// </summary>
public sealed record StatementDetailResponse(
    StatementAccountResponse Account,
    decimal Income,
    decimal Expenses,
    decimal Net,
    IReadOnlyList<TransactionResponse> Transactions);
