using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using backend.Data;
using backend.DTOs;
using backend.Extensions;
using backend.Models;
using backend.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace backend.Controllers;

/// <summary>
/// PDF statement upload, the statement view and the include switch. Uploaded rows land in the ledger as
/// <see cref="TransactionSource.PdfUpload"/> on an account with <see cref="AccountSource.Statement"/> and
/// <see cref="Account.IncludeInTotals"/> false, so they reach totals, charts, recurring detection, the health
/// score and the AI payload only once the user includes the account. The PDF is parsed in memory, never stored.
/// </summary>
[ApiController]
[Route("api/statements")]
[Authorize(Policy = AuthSecurityExtensions.VerifiedEmailPolicy)]
public sealed class StatementsController(AppDbContext db) : ControllerBase
{
    // Multipart framing on top of the file itself.
    private const long MaxRequestBytes = StatementParser.MaxBytes + 64 * 1024;

    /// <summary>
    /// Parses one statement and adds its lines to the statement account for its last four digits, creating
    /// that account on first upload. Lines already imported are skipped. 400 for anything that is not a PDF
    /// in the supported layout; nothing is written then.
    /// </summary>
    [HttpPost]
    [RequestSizeLimit(MaxRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxRequestBytes)]
    [ProducesResponseType<StatementUploadResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status413PayloadTooLarge)]
    public async Task<ActionResult<StatementUploadResponse>> Upload(IFormFile? file, CancellationToken cancellationToken)
    {
        if (CallerId() is not { } userId)
        {
            return Unauthorized();
        }

        if (file is null || file.Length == 0 || file.Length > StatementParser.MaxBytes)
        {
            ModelState.AddModelError("file", $"Choose a PDF of at most {StatementParser.MaxBytes / (1024 * 1024)} MB.");
            return ValidationProblem(ModelState);
        }

        ParsedStatement statement;
        try
        {
            await using var stream = file.OpenReadStream();
            statement = StatementParser.Parse(stream);
        }
        catch (StatementRejectedException rejected)
        {
            ModelState.AddModelError("file", rejected.Message);
            return ValidationProblem(ModelState);
        }

        var account = await db.Accounts.FirstOrDefaultAsync(
            candidate => candidate.UserId == userId
                && candidate.Source == AccountSource.Statement
                && candidate.Mask == statement.Mask,
            cancellationToken);
        if (account is null)
        {
            account = new Account
            {
                UserId = userId,
                Name = $"Statement ending {statement.Mask}",
                Mask = statement.Mask,
                Source = AccountSource.Statement,
                IncludeInTotals = false,
            };
            db.Accounts.Add(account);
        }

        var rules = await CategoryRules.LoadAsync(db, userId, cancellationToken);
        var candidates = Rows(userId, account, statement, rules);
        var externalIds = candidates.Select(row => row.ExternalId).ToList();
        var existing = await db.Transactions
            .Where(transaction => transaction.UserId == userId
                && transaction.Source == TransactionSource.PdfUpload
                && externalIds.Contains(transaction.ExternalId))
            .Select(transaction => transaction.ExternalId)
            .ToListAsync(cancellationToken);
        var fresh = candidates.Where(row => !existing.Contains(row.ExternalId)).ToList();

        db.Transactions.AddRange(fresh);
        await db.SaveChangesAsync(cancellationToken);

        return Created(
            $"/api/statements/{account.Id}",
            new StatementUploadResponse(account.Id, fresh.Count, candidates.Count - fresh.Count));
    }

    /// <summary>The caller's statement accounts, oldest first.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<StatementAccountResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<IReadOnlyList<StatementAccountResponse>>> List(CancellationToken cancellationToken)
    {
        if (CallerId() is not { } userId)
        {
            return Unauthorized();
        }

        var accounts = await StatementAccounts(userId)
            .OrderBy(account => account.CreatedAt)
            .ToListAsync(cancellationToken);
        var ids = accounts.Select(account => account.Id).ToList();
        var dates = (await db.Transactions
                .AsNoTracking()
                .Where(transaction => transaction.UserId == userId && ids.Contains(transaction.AccountId))
                .Select(transaction => new { transaction.AccountId, transaction.Date })
                .ToListAsync(cancellationToken))
            .ToLookup(row => row.AccountId, row => row.Date);
        var linkedMasks = await LinkedMasksAsync(userId, cancellationToken);

        return Ok(accounts.Select(account => AccountResponse(account, dates[account.Id].ToList(), linkedMasks)).ToList());
    }

    /// <summary>
    /// One statement account's figures and rows. Someone else's account, or one that is not a statement
    /// account, is 404, the same as one that does not exist.
    /// </summary>
    [HttpGet("{id:guid}")]
    [ProducesResponseType<StatementDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<StatementDetailResponse>> Detail(Guid id, CancellationToken cancellationToken)
    {
        if (CallerId() is not { } userId)
        {
            return Unauthorized();
        }

        var account = await StatementAccounts(userId).FirstOrDefaultAsync(candidate => candidate.Id == id, cancellationToken);
        if (account is null)
        {
            return NotFound();
        }

        var rows = await db.Transactions
            .AsNoTracking()
            .Where(transaction => transaction.UserId == userId && transaction.AccountId == id)
            .OrderByDescending(transaction => transaction.Date)
            .ThenBy(transaction => transaction.Id)
            .ToListAsync(cancellationToken);

        // Same rules as the main summary: transfers and card payments left out; income by category, or by
        // sign when there is none; expenses are income minus net.
        var counted = rows.Where(TransactionCategory.CountedInSummaries.Compile()).ToList();
        var income = counted
            .Where(row => row.Category == TransactionCategory.Income || (row.Category == null && row.Amount > 0))
            .Sum(row => row.Amount);
        var net = counted.Sum(row => row.Amount);

        return Ok(new StatementDetailResponse(
            AccountResponse(account, rows.Select(row => row.Date).ToList(), await LinkedMasksAsync(userId, cancellationToken)),
            income,
            income - net,
            net,
            rows.Select(row => new TransactionResponse(
                    row.Id, row.AccountId, row.Source.ToString(), row.Date, row.Description, row.Amount, row.Category, row.Subcategory))
                .ToList()));
    }

    /// <summary>
    /// Includes or excludes one statement account. Nothing is deleted, so switching back undoes it fully.
    /// Someone else's account, or one that is not a statement account, is 404. Including a statement whose
    /// last four digits match a linked bank account is 409: those rows are already counted through the bank.
    /// </summary>
    [HttpPatch("{id:guid}")]
    [ProducesResponseType<StatementAccountResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<StatementAccountResponse>> SetIncluded(
        Guid id, StatementInclusionRequest request, CancellationToken cancellationToken)
    {
        if (CallerId() is not { } userId)
        {
            return Unauthorized();
        }

        var account = await db.Accounts.FirstOrDefaultAsync(
            candidate => candidate.Id == id && candidate.UserId == userId && candidate.Source == AccountSource.Statement,
            cancellationToken);
        if (account is null)
        {
            return NotFound();
        }

        var linkedMasks = await LinkedMasksAsync(userId, cancellationToken);
        if (request.IncludeInInsights && account.Mask is { } mask && linkedMasks.Contains(mask))
        {
            return Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "Already counted",
                detail: $"This statement matches your linked account ending {mask}, which is already counted.");
        }

        account.IncludeInTotals = request.IncludeInInsights;
        await db.SaveChangesAsync(cancellationToken);

        var dates = await db.Transactions
            .AsNoTracking()
            .Where(transaction => transaction.UserId == userId && transaction.AccountId == id)
            .Select(transaction => transaction.Date)
            .ToListAsync(cancellationToken);
        return Ok(AccountResponse(account, dates, linkedMasks));
    }

    /// <summary>
    /// Removes a statement account and every row imported into it. Only that account goes: linked-bank rows and
    /// other statement accounts are untouched. Someone else's account, or one that is not a statement account,
    /// is 404. Uploading the same statement afterwards imports it again.
    /// </summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Remove(Guid id, CancellationToken cancellationToken)
    {
        if (CallerId() is not { } userId)
        {
            return Unauthorized();
        }

        var account = await db.Accounts.FirstOrDefaultAsync(
            candidate => candidate.Id == id && candidate.UserId == userId && candidate.Source == AccountSource.Statement,
            cancellationToken);
        if (account is null)
        {
            return NotFound();
        }

        // Transaction.Account is NoAction, so the rows go first, in the same save.
        var rows = await db.Transactions
            .Where(transaction => transaction.UserId == userId && transaction.AccountId == id)
            .ToListAsync(cancellationToken);
        db.Transactions.RemoveRange(rows);
        db.Accounts.Remove(account);
        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    private IQueryable<Account> StatementAccounts(Guid userId) =>
        db.Accounts
            .AsNoTracking()
            .Where(account => account.UserId == userId && account.Source == AccountSource.Statement);

    /// <summary>Last four digits of the caller's bank accounts that Plaid links, to spot a statement Plaid already syncs.</summary>
    private async Task<HashSet<string>> LinkedMasksAsync(Guid userId, CancellationToken cancellationToken) =>
        (await db.Accounts
            .AsNoTracking()
            .Where(account => account.UserId == userId
                && account.Source == AccountSource.Plaid
                && account.PlaidItemId != null
                && account.Mask != null)
            .Select(account => account.Mask!)
            .ToListAsync(cancellationToken))
        .ToHashSet();

    /// <summary>
    /// A statement account with its coverage: months that have rows, and the empty months between the first and
    /// last row, oldest first.
    /// </summary>
    private static StatementAccountResponse AccountResponse(Account account, IReadOnlyList<DateOnly> dates, HashSet<string> linkedMasks)
    {
        var withRows = dates.Select(date => new CalendarMonth(date.Year, date.Month)).ToHashSet();
        var missing = new List<CalendarMonth>();
        if (dates.Count > 0)
        {
            var first = dates.Min();
            var last = dates.Max();
            for (var month = new DateOnly(first.Year, first.Month, 1); month <= last; month = month.AddMonths(1))
            {
                var calendar = new CalendarMonth(month.Year, month.Month);
                if (!withRows.Contains(calendar))
                {
                    missing.Add(calendar);
                }
            }
        }

        return new StatementAccountResponse(
            account.Id,
            account.Name,
            account.Mask,
            dates.Count,
            dates.Count == 0 ? null : dates.Min(),
            dates.Count == 0 ? null : dates.Max(),
            account.IncludeInTotals,
            withRows.Count,
            missing,
            account.Mask is { } mask && linkedMasks.Contains(mask));
    }

    /// <summary>
    /// Ledger rows for a statement. The external id hashes the account's mask, the line, and how many identical
    /// lines came before it in this statement, so a re-upload matches every row again while two real
    /// same-day, same-amount purchases stay two rows.
    /// </summary>
    private static List<Transaction> Rows(
        Guid userId, Account account, ParsedStatement statement, IReadOnlyDictionary<string, string> rules)
    {
        var seen = new Dictionary<(DateOnly, string, decimal), int>();
        var rows = new List<Transaction>();
        foreach (var line in statement.Lines)
        {
            var identity = (line.Date, Text: line.FirstLine ?? line.Description, line.Amount);
            var occurrence = seen.GetValueOrDefault(identity);
            seen[identity] = occurrence + 1;

            var key = $"{statement.Mask}|{line.Date:yyyy-MM-dd}|{line.Amount:0.00}|{identity.Text}|{occurrence}";
            var categorization = CategoryRules.Apply(
                rules,
                line.Description,
                line.Amount,
                TransactionCategorizer.Categorize(null, null, null, line.Description, line.Amount));
            rows.Add(new Transaction
            {
                UserId = userId,
                Account = account,
                AccountId = account.Id,
                Source = TransactionSource.PdfUpload,
                ExternalId = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key))),
                Date = line.Date,
                Description = line.Description,
                Amount = line.Amount,
                Category = categorization.Category,
                Subcategory = categorization.Subcategory,
            });
        }

        return rows;
    }

    private Guid? CallerId()
    {
        var subject =
            User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? User.FindFirstValue(JwtRegisteredClaimNames.Sub);
        return Guid.TryParse(subject, out var userId) ? userId : null;
    }
}
