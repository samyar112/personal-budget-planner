namespace backend.Models;

/// <summary>
/// Which producer created an account. Stored as a string so a reordered enum cannot corrupt data. Statement
/// accounts are found by this, not by <see cref="Account.IncludeInTotals"/>, which the user can switch.
/// </summary>
public enum AccountSource
{
    Plaid,
    Statement,
    Sample,
}
