using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using backend.Data;
using backend.DTOs;
using backend.Models;
using backend.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace backend.Tests;

/*
 * Test cases:
 * 1. Upload without a session returns 401.
 * 2. Upload by an unverified user returns 403.
 * 3. A statement in the supported layout becomes PdfUpload rows, categorised, on a statement account that
 *    is excluded from totals and carries only the last four digits.
 * 4. Uploading the same statement again adds nothing; two identical lines in one statement stay two rows.
 * 5. A later statement for the same last four digits lands on the same account.
 * 6. A file that is not a PDF returns 400 and writes nothing.
 * 7. A PDF without the supported layout returns 400 and writes nothing.
 * 8. A dated line that does not parse rejects the whole file; nothing is written.
 * 9. A file over the size cap returns 400.
 * 10. Statement rows change none of: summary, transaction list, spending categories, monthly, merchants,
 *     recurring, health score, AI payload.
 * 11. The statement list shows statement accounts only; the detail returns figures and rows.
 * 12. Another user's statement account, and a non-statement account, are 404 on the detail.
 * 13. Parser: the header repeats per page; footers and totals between rows are skipped.
 * 14. Including a statement makes its rows count in the summary and health score; excluding it undoes that.
 * 15. Re-uploading after including lands on the same account, which stays included.
 * 16. Including another user's statement account, or a non-statement account, returns 404.
 * 17. A statement whose last four digits match a linked bank account cannot be included (409).
 * 18. The list reports months covered and the months missing between the first and last row.
 * 19. Parser, U.S. Bank layout: year comes from the statement period, trailing minus is money out, sections
 *     and totals are handled, continuation lines and balance rows are not read as transactions.
 * 20. Parser, U.S. Bank layout: a period that crosses New Year gives December rows the earlier year.
 * 21. Parser, U.S. Bank layout: no period or no account number is rejected.
 * 22. Deleting a statement account removes it and its rows only; the caller's other accounts and rows stay.
 * 23. Deleting another user's statement account, or a non-statement account, returns 404 and changes nothing;
 *     without a session it returns 401.
 * 24. After a delete, uploading the same statement imports it again.
 * 25. Parser, U.S. Bank layout: a card purchase takes the merchant before "REF #" from the next line, never
 *     the reference number.
 * 26. Parser, U.S. Bank layout: nothing is appended when the next line is missing or another shape, or the
 *     row is not a card purchase.
 * 27. A category the user chose for a payee is applied to later uploads, ahead of the keyword rules.
 */
public sealed class StatementEndpointTests : IClassFixture<AuthWebApplicationFactory>
{
    private const string Password = "Password1!";

    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.UtcNow);

    private readonly AuthWebApplicationFactory _factory;

    public StatementEndpointTests(AuthWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Upload_WithoutSession_ReturnsUnauthorized()
    {
        var client = _factory.CreateClient();

        var response = await UploadAsync(client, Statement("1234", ("01/05/2026", "COFFEE SHOP", "-4.50")));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Upload_ForUnverifiedUser_ReturnsForbidden()
    {
        var (_, email) = await SeedUserAsync(verified: false);
        var client = await SignedInAsync(email);

        var response = await UploadAsync(client, Statement("1234", ("01/05/2026", "COFFEE SHOP", "-4.50")));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Upload_SupportedLayout_WritesPdfRowsOnExcludedStatementAccount()
    {
        var (userId, email) = await SeedUserAsync();
        var client = await SignedInAsync(email);

        var response = await UploadAsync(client, Statement(
            "4821",
            ("10/01/2026", "PAYROLL ACME CORP", "2,500.00"),
            ("10/03/2026", "STARBUCKS 1123", "-6.25"),
            ("10/09/2026", "SHELL OIL 5521", "-41.10")));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<StatementUploadResponse>();
        Assert.Equal(3, result!.Imported);
        Assert.Equal(0, result.Skipped);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var account = await db.Accounts.SingleAsync(candidate => candidate.UserId == userId);
        Assert.Equal(result.AccountId, account.Id);
        Assert.False(account.IncludeInTotals);
        Assert.Null(account.PlaidItemId);
        Assert.Equal("4821", account.Mask);

        var rows = await db.Transactions.Where(row => row.UserId == userId).OrderBy(row => row.Date).ToListAsync();
        Assert.All(rows, row => Assert.Equal(TransactionSource.PdfUpload, row.Source));
        Assert.All(rows, row => Assert.NotNull(row.ExternalId));
        Assert.Equal([2500m, -6.25m, -41.10m], rows.Select(row => row.Amount));
        Assert.Equal(new DateOnly(2026, 10, 3), rows[1].Date);
        Assert.Equal("STARBUCKS 1123", rows[1].Description);
        Assert.Equal(TransactionCategory.FoodAndDrink, rows[1].Category);
        Assert.Equal(TransactionCategory.Transportation, rows[2].Category);
    }

    [Fact]
    public async Task Upload_SameStatementTwice_AddsNothingAndKeepsIdenticalLines()
    {
        var (userId, email) = await SeedUserAsync();
        var client = await SignedInAsync(email);
        var pdf = Statement(
            "7001",
            ("10/03/2026", "CORNER DELI", "-8.00"),
            ("10/03/2026", "CORNER DELI", "-8.00"),
            ("10/04/2026", "BOOK STORE", "-20.00"));

        var first = await (await UploadAsync(client, pdf)).Content.ReadFromJsonAsync<StatementUploadResponse>();
        var second = await UploadAsync(client, pdf);

        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        var again = await second.Content.ReadFromJsonAsync<StatementUploadResponse>();
        Assert.Equal(3, first!.Imported);
        Assert.Equal(0, again!.Imported);
        Assert.Equal(3, again.Skipped);
        Assert.Equal(first.AccountId, again.AccountId);
        Assert.Equal(3, await CountRowsAsync(userId));
    }

    [Fact]
    public async Task Upload_AfterAnImportWithoutMerchantNames_AddsNothing()
    {
        var (userId, email) = await SeedUserAsync();
        var client = await SignedInAsync(email);
        string[] head =
        [
            "Account Number 1-234-5678-7002",
            "Oct 1, 2026 through Oct 31, 2026",
            "Date Description of Transaction Ref Number Amount",
        ];
        const string row = "Oct 3 Debit Purchase - VISA On 100226 ANYTOWN KS 1234567890 4.50-";
        // The same two purchases, first read without their merchant lines, as earlier imports were.
        await UploadAsync(client, Pdf([[.. head, row, row]]));

        var response = await UploadAsync(client, Pdf(
        [[
            .. head,
            row, "CORNER CAFE REF # 24000000000000000000001",
            row, "BOOK SHOP REF # 24000000000000000000002",
        ]]));

        var again = await response.Content.ReadFromJsonAsync<StatementUploadResponse>();
        Assert.Equal(0, again!.Imported);
        Assert.Equal(2, again.Skipped);
        Assert.Equal(2, await CountRowsAsync(userId));
    }

    [Fact]
    public async Task Upload_LaterStatementSameMask_LandsOnSameAccount()
    {
        var (userId, email) = await SeedUserAsync();
        var client = await SignedInAsync(email);

        var october = await (await UploadAsync(client, Statement("3300", ("10/03/2026", "CORNER DELI", "-8.00"))))
            .Content.ReadFromJsonAsync<StatementUploadResponse>();
        var november = await (await UploadAsync(client, Statement("3300", ("11/03/2026", "CORNER DELI", "-8.00"))))
            .Content.ReadFromJsonAsync<StatementUploadResponse>();
        var other = await (await UploadAsync(client, Statement("9900", ("11/03/2026", "CORNER DELI", "-8.00"))))
            .Content.ReadFromJsonAsync<StatementUploadResponse>();

        Assert.Equal(october!.AccountId, november!.AccountId);
        Assert.NotEqual(october.AccountId, other!.AccountId);
        Assert.Equal(3, await CountRowsAsync(userId));
    }

    [Fact]
    public async Task Upload_NotAPdf_ReturnsBadRequestAndWritesNothing()
    {
        var (userId, email) = await SeedUserAsync();
        var client = await SignedInAsync(email);

        var response = await UploadAsync(client, "Date,Description,Amount\n10/01/2026,X,-1.00"u8.ToArray());

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(0, await CountRowsAsync(userId));
        Assert.Equal(0, await CountAccountsAsync(userId));
    }

    [Fact]
    public async Task Upload_UnsupportedLayout_ReturnsBadRequestAndWritesNothing()
    {
        var (userId, email) = await SeedUserAsync();
        var client = await SignedInAsync(email);

        var response = await UploadAsync(client, Pdf([["Quarterly newsletter", "Nothing tabular here"]]));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadAsStringAsync();
        Assert.Contains("not supported", problem);
        Assert.Equal(0, await CountRowsAsync(userId));
        Assert.Equal(0, await CountAccountsAsync(userId));
    }

    [Fact]
    public async Task Upload_DatedLineThatDoesNotParse_RejectsWholeFile()
    {
        var (userId, email) = await SeedUserAsync();
        var client = await SignedInAsync(email);

        var response = await UploadAsync(client, Statement(
            "1234",
            ("10/01/2026", "GOOD LINE", "-1.00"),
            ("10/02/2026", "NO AMOUNT ON THIS LINE", "")));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(0, await CountRowsAsync(userId));
        Assert.Equal(0, await CountAccountsAsync(userId));
    }

    [Fact]
    public async Task Upload_OverSizeCap_ReturnsBadRequest()
    {
        var (userId, email) = await SeedUserAsync();
        var client = await SignedInAsync(email);
        var bytes = new byte[StatementParser.MaxBytes + 1];
        "%PDF-1.7"u8.CopyTo(bytes);

        var response = await UploadAsync(client, bytes);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(0, await CountAccountsAsync(userId));
    }

    [Fact]
    public async Task StatementRows_LeaveEveryTotalAndTheAiPayloadUnchanged()
    {
        var (userId, email) = await SeedUserAsync();
        var checking = await AddAccountAsync(userId, "Checking");
        var month = new DateOnly(Today.Year, Today.Month, 1);
        for (var back = 1; back <= 4; back++)
        {
            var date = month.AddMonths(-back);
            await AddRowAsync(userId, checking, 3000m, date.AddDays(1), TransactionCategory.Income, "PAYROLL");
            await AddRowAsync(userId, checking, -1200m, date.AddDays(2), TransactionCategory.RentAndUtilities, "RENT");
            await AddRowAsync(userId, checking, -15.49m, date.AddDays(5), TransactionCategory.Entertainment, "NETFLIX");
        }

        var client = await SignedInAsync(email);
        var from = month.AddMonths(-6).ToString("yyyy-MM-dd");
        var to = Today.ToString("yyyy-MM-dd");
        string[] endpoints =
        [
            $"/api/transactions/summary?from={from}&to={to}",
            $"/api/transactions?from={from}&to={to}",
            $"/api/transactions/spending/categories?from={from}&to={to}",
            $"/api/transactions/spending/monthly?from={from}&to={to}",
            $"/api/transactions/spending/merchants?from={from}&to={to}",
            "/api/transactions/recurring",
            "/api/transactions/health-score",
        ];
        var before = await SnapshotAsync(client, userId, endpoints);

        // Income, spending and a monthly subscription: each would move at least one figure if it leaked.
        var lines = new List<(string, string, string)>();
        for (var back = 1; back <= 4; back++)
        {
            var date = month.AddMonths(-back);
            lines.Add((date.AddDays(1).ToString("MM/dd/yyyy"), "SIDE GIG PAYROLL", "900.00"));
            lines.Add((date.AddDays(6).ToString("MM/dd/yyyy"), "WHOLE FOODS", "-250.00"));
        }

        // Monthly up to today, so recurring detection would report it as a live subscription.
        for (var back = 0; back <= 4; back++)
        {
            lines.Add((Today.AddMonths(-back).ToString("MM/dd/yyyy"), "SPOTIFY", "-11.99"));
        }

        var upload = await UploadAsync(client, Statement("5555", [.. lines]));
        Assert.Equal(HttpStatusCode.Created, upload.StatusCode);
        Assert.Equal(25, await CountRowsAsync(userId));

        var after = await SnapshotAsync(client, userId, endpoints);
        var changed = before.Keys.Where(key => before[key] != after[key]).ToList();
        Assert.True(changed.Count == 0, $"Changed after a statement upload: {string.Join(", ", changed)}");
    }

    [Fact]
    public async Task List_ShowsStatementAccountsOnly_AndDetailReturnsFiguresAndRows()
    {
        var (userId, email) = await SeedUserAsync();
        await AddAccountAsync(userId, "Checking");
        var client = await SignedInAsync(email);
        await UploadAsync(client, Statement(
            "2468",
            ("10/01/2026", "PAYROLL ACME CORP", "1,000.00"),
            ("10/02/2026", "STARBUCKS", "-5.00"),
            ("10/05/2026", "TRANSFER TO SAVINGS", "-300.00")));

        var list = await client.GetFromJsonAsync<List<StatementAccountResponse>>("/api/statements");
        var account = Assert.Single(list!);
        Assert.Equal("2468", account.Mask);
        Assert.Equal(3, account.TransactionCount);
        Assert.Equal(new DateOnly(2026, 10, 1), account.FirstDate);
        Assert.Equal(new DateOnly(2026, 10, 5), account.LastDate);

        var detail = await client.GetFromJsonAsync<StatementDetailResponse>($"/api/statements/{account.Id}");
        Assert.Equal(1000m, detail!.Income);
        Assert.Equal(5m, detail.Expenses);
        Assert.Equal(995m, detail.Net);
        Assert.Equal(3, detail.Transactions.Count);
        Assert.Equal(new DateOnly(2026, 10, 5), detail.Transactions[0].Date);
        Assert.All(detail.Transactions, row => Assert.Equal("PdfUpload", row.Source));
    }

    [Fact]
    public async Task Detail_OtherUsersOrNonStatementAccount_ReturnsNotFound()
    {
        var (_, ownerEmail) = await SeedUserAsync();
        var owner = await SignedInAsync(ownerEmail);
        var uploaded = await (await UploadAsync(owner, Statement("1357", ("10/01/2026", "STARBUCKS", "-5.00"))))
            .Content.ReadFromJsonAsync<StatementUploadResponse>();

        var (intruderId, intruderEmail) = await SeedUserAsync();
        var checking = await AddAccountAsync(intruderId, "Checking");
        var intruder = await SignedInAsync(intruderEmail);

        Assert.Equal(HttpStatusCode.NotFound, (await intruder.GetAsync($"/api/statements/{uploaded!.AccountId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await intruder.GetAsync($"/api/statements/{checking}")).StatusCode);
        Assert.Empty((await intruder.GetFromJsonAsync<List<StatementAccountResponse>>("/api/statements"))!);
    }

    [Fact]
    public void Parser_RepeatedHeaderAndFootersBetweenRows_AreHandled()
    {
        var parsed = StatementParser.ParseText(
        [
            "Sample Bank",
            "Account ending in 0042",
            "Date Description Amount",
            "10/01/2026 COFFEE -3.00",
            "Page 1 of 2",
            "Date   Description   Amount",
            "10/02/2026 RENT PAYMENT -$1,200.00",
            "Total -1,203.00",
        ]);

        Assert.Equal("0042", parsed.Mask);
        Assert.Equal(
            [new StatementLine(new DateOnly(2026, 10, 1), "COFFEE", -3m), new StatementLine(new DateOnly(2026, 10, 2), "RENT PAYMENT", -1200m)],
            parsed.Lines);
    }

    [Fact]
    public async Task Include_MakesRowsCount_AndExcludeUndoesIt()
    {
        var (userId, email) = await SeedUserAsync();
        var checking = await AddAccountAsync(userId, "Checking");
        var month = new DateOnly(Today.Year, Today.Month, 1);
        for (var back = 1; back <= 4; back++)
        {
            await AddRowAsync(userId, checking, 3000m, month.AddMonths(-back).AddDays(1), TransactionCategory.Income, "PAYROLL");
        }

        var client = await SignedInAsync(email);
        var lines = Enumerable.Range(1, 4)
            .Select(back => (month.AddMonths(-back).AddDays(6).ToString("MM/dd/yyyy"), "WHOLE FOODS", "-250.00"))
            .ToArray();
        var uploaded = await (await UploadAsync(client, Statement("6161", lines)))
            .Content.ReadFromJsonAsync<StatementUploadResponse>();
        var summaryUrl = $"/api/transactions/summary?from={month.AddMonths(-6):yyyy-MM-dd}&to={Today:yyyy-MM-dd}";
        var before = await client.GetFromJsonAsync<TransactionSummaryResponse>(summaryUrl);
        var scoreBefore = await client.GetStringAsync("/api/transactions/health-score");

        var include = await client.PatchAsJsonAsync($"/api/statements/{uploaded!.AccountId}", new StatementInclusionRequest(true));

        Assert.Equal(HttpStatusCode.OK, include.StatusCode);
        Assert.True((await include.Content.ReadFromJsonAsync<StatementAccountResponse>())!.IncludeInInsights);
        var included = await client.GetFromJsonAsync<TransactionSummaryResponse>(summaryUrl);
        Assert.Equal(before!.Expenses + 1000m, included!.Expenses);
        Assert.NotEqual(scoreBefore, await client.GetStringAsync("/api/transactions/health-score"));

        var exclude = await client.PatchAsJsonAsync($"/api/statements/{uploaded.AccountId}", new StatementInclusionRequest(false));

        Assert.Equal(HttpStatusCode.OK, exclude.StatusCode);
        var excluded = await client.GetFromJsonAsync<TransactionSummaryResponse>(summaryUrl);
        Assert.Equal(before.Expenses, excluded!.Expenses);
        Assert.Equal(scoreBefore, await client.GetStringAsync("/api/transactions/health-score"));
        Assert.Equal(8, await CountRowsAsync(userId));
    }

    [Fact]
    public async Task Upload_AfterIncluding_LandsOnSameAccountAndStaysIncluded()
    {
        var (userId, email) = await SeedUserAsync();
        var client = await SignedInAsync(email);
        var october = await (await UploadAsync(client, Statement("8080", ("10/03/2026", "CORNER DELI", "-8.00"))))
            .Content.ReadFromJsonAsync<StatementUploadResponse>();
        await client.PatchAsJsonAsync($"/api/statements/{october!.AccountId}", new StatementInclusionRequest(true));

        var november = await (await UploadAsync(client, Statement("8080", ("11/03/2026", "CORNER DELI", "-8.00"))))
            .Content.ReadFromJsonAsync<StatementUploadResponse>();

        Assert.Equal(october.AccountId, november!.AccountId);
        Assert.Equal(1, await CountAccountsAsync(userId));
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var account = await db.Accounts.SingleAsync(candidate => candidate.UserId == userId);
        Assert.True(account.IncludeInTotals);
        Assert.Equal(AccountSource.Statement, account.Source);
    }

    [Fact]
    public async Task Include_OtherUsersOrNonStatementAccount_ReturnsNotFound()
    {
        var (ownerId, ownerEmail) = await SeedUserAsync();
        var owner = await SignedInAsync(ownerEmail);
        var uploaded = await (await UploadAsync(owner, Statement("2121", ("10/01/2026", "STARBUCKS", "-5.00"))))
            .Content.ReadFromJsonAsync<StatementUploadResponse>();

        var (intruderId, intruderEmail) = await SeedUserAsync();
        var checking = await AddAccountAsync(intruderId, "Checking");
        var intruder = await SignedInAsync(intruderEmail);

        var theirs = await intruder.PatchAsJsonAsync($"/api/statements/{uploaded!.AccountId}", new StatementInclusionRequest(true));
        var notStatement = await intruder.PatchAsJsonAsync($"/api/statements/{checking}", new StatementInclusionRequest(false));

        Assert.Equal(HttpStatusCode.NotFound, theirs.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, notStatement.StatusCode);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.False((await db.Accounts.SingleAsync(account => account.UserId == ownerId)).IncludeInTotals);
        Assert.True((await db.Accounts.SingleAsync(account => account.Id == checking)).IncludeInTotals);
    }

    [Fact]
    public async Task Include_MaskMatchesLinkedBankAccount_ReturnsConflict()
    {
        var (userId, email) = await SeedUserAsync();
        await AddLinkedAccountAsync(userId, "4242");
        var client = await SignedInAsync(email);
        var uploaded = await (await UploadAsync(client, Statement("4242", ("10/01/2026", "STARBUCKS", "-5.00"))))
            .Content.ReadFromJsonAsync<StatementUploadResponse>();

        var listed = Assert.Single((await client.GetFromJsonAsync<List<StatementAccountResponse>>("/api/statements"))!);
        var include = await client.PatchAsJsonAsync($"/api/statements/{uploaded!.AccountId}", new StatementInclusionRequest(true));

        Assert.True(listed.MatchesLinkedAccount);
        Assert.Equal(HttpStatusCode.Conflict, include.StatusCode);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.False((await db.Accounts.SingleAsync(account => account.Id == uploaded.AccountId)).IncludeInTotals);
    }

    [Fact]
    public async Task List_ReportsMonthsCoveredAndMissing()
    {
        var (_, email) = await SeedUserAsync();
        var client = await SignedInAsync(email);
        await UploadAsync(client, Statement(
            "3131",
            ("07/04/2026", "CORNER DELI", "-8.00"),
            ("07/20/2026", "BOOK STORE", "-20.00"),
            ("08/02/2026", "CORNER DELI", "-8.00"),
            ("10/09/2026", "CORNER DELI", "-8.00")));

        var account = Assert.Single((await client.GetFromJsonAsync<List<StatementAccountResponse>>("/api/statements"))!);

        Assert.False(account.IncludeInInsights);
        Assert.False(account.MatchesLinkedAccount);
        Assert.Equal(3, account.MonthsCovered);
        Assert.Equal([new CalendarMonth(2026, 9)], account.MissingMonths);
    }

    private static readonly string[] UsBankText =
    [
        "U.S. Bank National Association Account Number 1-234-5678-4827",
        "Statement Period:",
        "Sep 15, 2026",
        "through",
        "Oct 14, 2026",
        "Beginning Balance on Sep 15 $ 100.00",
        "Deposits / Credits",
        "Date Description of Transaction Ref Number Amount",
        "Sep 30 Electronic Deposit From ACME PAYROLL 1234567890 $ 1,500.00",
        "REF=123456789012345A01 ACME CORP 1234567890",
        "Total Deposits / Credits $ 1,500.00",
        "Card Withdrawals",
        "Card Number: xxxx-xxxx-xxxx-9999",
        "Date Description of Transaction Ref Number Amount",
        "Oct 3 Debit Purchase - VISA On 092926 CORNER CAFE 1234567890 4.50-",
        "Oct 14 Debit Purchase - VISA On 101326 BOOK SHOP 1234567890 $ 12.00-",
        "Total Card Withdrawals $ 16.50-",
        "Balance Summary",
        "Date Ending Balance Date Ending Balance",
        "Sep 30 1,600.00 Oct 3 1,595.50",
    ];

    [Fact]
    public void Parser_UsBankLayout_ReadsRowsWithYearFromPeriodAndSignFromTrailingMinus()
    {
        var parsed = StatementParser.ParseText(UsBankText);

        Assert.Equal("4827", parsed.Mask);
        Assert.Equal(
            [
                new StatementLine(new DateOnly(2026, 9, 30), "Electronic Deposit From ACME PAYROLL", 1500m),
                new StatementLine(new DateOnly(2026, 10, 3), "Debit Purchase - VISA On 092926 CORNER CAFE", -4.5m),
                new StatementLine(new DateOnly(2026, 10, 14), "Debit Purchase - VISA On 101326 BOOK SHOP", -12m),
            ],
            parsed.Lines);
    }

    [Fact]
    public void Parser_UsBankLayout_PeriodAcrossNewYear_GivesDecemberTheEarlierYear()
    {
        var parsed = StatementParser.ParseText(
        [
            "U.S. Bank National Association Account Number 1-234-5678-4827",
            "Dec 15, 2026 through Jan 14, 2027",
            "Date Description of Transaction Ref Number Amount",
            "Dec 28 Debit Purchase - VISA On 122726 SHOP 1234567890 5.00-",
            "Jan 2 Electronic Deposit From ACME 1234567890 50.00",
        ]);

        Assert.Equal([new DateOnly(2026, 12, 28), new DateOnly(2027, 1, 2)], parsed.Lines.Select(line => line.Date));
    }

    [Fact]
    public void Parser_UsBankLayout_WithoutPeriodOrAccountNumber_IsRejected()
    {
        var noPeriod = UsBankText.Where(line => !line.Contains("through") && !line.Contains("2026")).ToList();
        var noAccount = UsBankText.Select(line => line.Replace("Account Number 1-234-5678-4827", "")).ToList();

        Assert.Throws<StatementRejectedException>(() => StatementParser.ParseText(noPeriod));
        Assert.Throws<StatementRejectedException>(() => StatementParser.ParseText(noAccount));
    }

    private static readonly string[] UsBankStart =
    [
        "U.S. Bank National Association Account Number 1-234-5678-4827",
        "Sep 15, 2026 through Oct 14, 2026",
        "Date Description of Transaction Ref Number Amount",
    ];

    [Theory]
    [InlineData("Oct 3 Debit Purchase - VISA On 100226 ANYTOWN KS 1234567890 4.50-", "MADEUP BEAN HOUSE REF # 24000000000000000000001", "MADEUP BEAN HOUSE")]
    [InlineData("Oct 3 Recurring Debit Purchase On 100226 8005550100 KS 1234567890 4.50-", "PRETEND STREAMING REF # 24000000000000000000002 7311", "PRETEND STREAMING")]
    public void Parser_UsBankLayout_CardPurchase_AppendsTheMerchantWithoutTheReference(string row, string next, string merchant)
    {
        var parsed = StatementParser.ParseText([.. UsBankStart, row, next]);

        var line = Assert.Single(parsed.Lines);
        Assert.EndsWith($" KS {merchant}", line.Description);
        Assert.DoesNotContain("REF", line.Description);
        Assert.DoesNotContain("2400000000", line.Description);
        Assert.DoesNotContain("7311", line.Description);
    }

    [Theory]
    [InlineData("Oct 3 Debit Purchase - VISA On 100226 ANYTOWN KS 1234567890 4.50-", "Card Number: xxxx-xxxx-xxxx-9999")]
    [InlineData("Oct 3 Debit Purchase - VISA On 100226 ANYTOWN KS 1234567890 4.50-", "REF # 24000000000000000000003")]
    [InlineData("Oct 3 Debit Purchase - VISA On 100226 ANYTOWN KS 1234567890 4.50-", null)]
    [InlineData("Oct 3 Electronic Withdrawal To EXAMPLE CO 1234567890 4.50-", "EXAMPLE CO REF # 24000000000000000000004")]
    [InlineData("Oct 3 Zelle Instant PMT To PAT EXAMPLE 1234567890 4.50-", "On 100226 PMT ID=ABC123")]
    public void Parser_UsBankLayout_OtherContinuationLines_AreNotAppended(string row, string? next)
    {
        var parsed = StatementParser.ParseText(next is null ? [.. UsBankStart, row] : [.. UsBankStart, row, next]);

        var expected = row["Oct 3 ".Length..row.IndexOf(" 1234567890", StringComparison.Ordinal)];
        Assert.Equal(expected, Assert.Single(parsed.Lines).Description);
    }

    [Fact]
    public async Task Delete_RemovesTheStatementAccountAndItsRowsOnly()
    {
        var (userId, email) = await SeedUserAsync();
        var client = await SignedInAsync(email);
        var uploaded = (await (await UploadAsync(client, Statement("1234", ("10/01/2026", "STARBUCKS", "-5.00"), ("10/02/2026", "RENT", "-9.00"))))
            .Content.ReadFromJsonAsync<StatementUploadResponse>())!;
        var other = (await (await UploadAsync(client, Statement("5678", ("10/01/2026", "DELI", "-7.00"))))
            .Content.ReadFromJsonAsync<StatementUploadResponse>())!;
        var checking = await AddAccountAsync(userId, "Checking");
        await AddRowAsync(userId, checking, -3m, Today, "Food", "Plaid row");

        var response = await client.DeleteAsync($"/api/statements/{uploaded.AccountId}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.False(await db.Accounts.AnyAsync(account => account.Id == uploaded.AccountId));
        Assert.False(await db.Transactions.AnyAsync(row => row.AccountId == uploaded.AccountId));
        Assert.Equal(2, await db.Transactions.CountAsync(row => row.UserId == userId));
        Assert.True(await db.Accounts.AnyAsync(account => account.Id == other.AccountId));
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/statements/{uploaded.AccountId}")).StatusCode);
    }

    [Fact]
    public async Task Delete_OtherUsersOrNonStatementAccountOrNoSession_ChangesNothing()
    {
        var (_, ownerEmail) = await SeedUserAsync();
        var owner = await SignedInAsync(ownerEmail);
        var uploaded = (await (await UploadAsync(owner, Statement("1357", ("10/01/2026", "STARBUCKS", "-5.00"))))
            .Content.ReadFromJsonAsync<StatementUploadResponse>())!;

        var (intruderId, intruderEmail) = await SeedUserAsync();
        var checking = await AddAccountAsync(intruderId, "Checking");
        var intruder = await SignedInAsync(intruderEmail);

        Assert.Equal(HttpStatusCode.NotFound, (await intruder.DeleteAsync($"/api/statements/{uploaded.AccountId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await intruder.DeleteAsync($"/api/statements/{checking}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _factory.CreateClient().DeleteAsync($"/api/statements/{uploaded.AccountId}")).StatusCode);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.True(await db.Accounts.AnyAsync(account => account.Id == uploaded.AccountId));
        Assert.True(await db.Accounts.AnyAsync(account => account.Id == checking));
        Assert.Equal(1, await db.Transactions.CountAsync(row => row.AccountId == uploaded.AccountId));
    }

    [Fact]
    public async Task Delete_ThenUploadingTheSameStatement_ImportsItAgain()
    {
        var (userId, email) = await SeedUserAsync();
        var client = await SignedInAsync(email);
        var pdf = Statement("2468", ("10/01/2026", "STARBUCKS", "-5.00"));
        var first = (await (await UploadAsync(client, pdf)).Content.ReadFromJsonAsync<StatementUploadResponse>())!;

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/statements/{first.AccountId}")).StatusCode);
        var again = (await (await UploadAsync(client, pdf)).Content.ReadFromJsonAsync<StatementUploadResponse>())!;

        Assert.Equal(1, again.Imported);
        Assert.Equal(1, await CountRowsAsync(userId));
    }

    private async Task<Dictionary<string, string>> SnapshotAsync(HttpClient client, Guid userId, string[] endpoints)
    {
        var snapshot = new Dictionary<string, string>();
        foreach (var endpoint in endpoints)
        {
            var response = await client.GetAsync(endpoint);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            snapshot[endpoint] = await response.Content.ReadAsStringAsync();
        }

        using var scope = _factory.Services.CreateScope();
        var builder = scope.ServiceProvider.GetRequiredService<AiPayloadBuilder>();
        var payload = await builder.BuildAsync(userId, Today, CancellationToken.None);
        snapshot["ai-payload"] = JsonSerializer.Serialize(payload.Payload);
        return snapshot;
    }

    [Fact]
    public async Task Upload_AfterUserChoice_UsesItAheadOfKeywords()
    {
        var (userId, email) = await SeedUserAsync();
        var client = await SignedInAsync(email);
        await UploadAsync(client, Statement("3311", ("10/03/2026", "STARBUCKS 1123", "-6.25")));
        Guid first;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            first = (await db.Transactions.SingleAsync(row => row.UserId == userId)).Id;
        }

        var chosen = await client.PutAsJsonAsync(
            $"/api/transactions/{first}/category", new { category = TransactionCategory.Entertainment, applyToSimilar = false });
        await UploadAsync(client, Statement("3311", ("11/03/2026", "STARBUCKS 2210", "-7.00")));

        Assert.Equal(HttpStatusCode.OK, chosen.StatusCode);
        using var check = _factory.Services.CreateScope();
        var rows = await check.ServiceProvider.GetRequiredService<AppDbContext>().Transactions
            .Where(row => row.UserId == userId).ToListAsync();
        Assert.Equal(2, rows.Count);
        Assert.All(rows, row => Assert.Equal(TransactionCategory.Entertainment, row.Category));
    }

    /// <summary>A statement in the supported layout, columns at fixed x positions like a real table.</summary>
    private static byte[] Statement(string mask, params (string Date, string Description, string Amount)[] lines)
    {
        var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        var page = builder.AddPage(PageSize.Letter);
        var y = 740d;
        void Write(double x, string text)
        {
            if (text.Length > 0)
            {
                page.AddText(text, 10, new PdfPoint(x, y), font);
            }
        }

        Write(50, "Sample Bank Statement");
        y -= 16;
        Write(50, $"Account ending in {mask}");
        y -= 24;
        Write(50, "Date");
        Write(130, "Description");
        Write(450, "Amount");
        foreach (var (date, description, amount) in lines)
        {
            y -= 14;
            Write(50, date);
            Write(130, description);
            Write(450, amount);
        }

        return builder.Build();
    }

    /// <summary>A PDF with the given lines of text on each page.</summary>
    private static byte[] Pdf(string[][] pages)
    {
        var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        foreach (var lines in pages)
        {
            var page = builder.AddPage(PageSize.Letter);
            var y = 740d;
            foreach (var line in lines)
            {
                page.AddText(line, 10, new PdfPoint(50, y), font);
                y -= 14;
            }
        }

        return builder.Build();
    }

    private static Task<HttpResponseMessage> UploadAsync(HttpClient client, byte[] bytes)
    {
        var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        content.Add(file, "file", "statement.pdf");
        return client.PostAsync("/api/statements", content);
    }

    private async Task<int> CountRowsAsync(Guid userId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Transactions.CountAsync(row => row.UserId == userId);
    }

    private async Task<int> CountAccountsAsync(Guid userId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Accounts.CountAsync(account => account.UserId == userId);
    }

    private async Task<(Guid Id, string Email)> SeedUserAsync(bool verified = true)
    {
        var email = $"user.{Guid.NewGuid():N}@example.com";
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>();
        var user = new User { Email = email, Name = "Test User", EmailVerifiedAt = verified ? DateTime.UtcNow : null };
        user.PasswordHash = hasher.HashPassword(user, Password);
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return (user.Id, email);
    }

    private async Task<Guid> AddAccountAsync(Guid userId, string name)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var account = new Account { UserId = userId, Name = name, Type = "depository", Subtype = "checking", CurrentBalance = 5000m };
        db.Accounts.Add(account);
        await db.SaveChangesAsync();
        return account.Id;
    }

    /// <summary>A bank account Plaid produced, with the given last four digits.</summary>
    private async Task AddLinkedAccountAsync(Guid userId, string mask)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var item = new PlaidItem { UserId = userId, ItemId = $"item-{Guid.NewGuid():N}", EncryptedAccessToken = "unused" };
        db.PlaidItems.Add(item);
        db.Accounts.Add(new Account
        {
            UserId = userId,
            Name = "Linked Checking",
            PlaidItemId = item.Id,
            PlaidAccountId = $"acct-{Guid.NewGuid():N}",
            Mask = mask,
            Source = AccountSource.Plaid,
        });
        await db.SaveChangesAsync();
    }

    private async Task AddRowAsync(Guid userId, Guid accountId, decimal amount, DateOnly date, string category, string description)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Transactions.Add(new Transaction
        {
            UserId = userId,
            AccountId = accountId,
            Source = TransactionSource.Seed,
            Description = description,
            Amount = amount,
            Date = date,
            Category = category,
        });
        await db.SaveChangesAsync();
    }

    /// <summary>Password login, plus the emailed code when the account is verified.</summary>
    private async Task<HttpClient> SignedInAsync(string email)
    {
        var client = _factory.CreateClient();
        var login = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, Password));
        if (login.StatusCode == HttpStatusCode.Accepted)
        {
            var challenge = await login.Content.ReadFromJsonAsync<LoginChallengeResponse>();
            var code = CapturingEmailSender.CodeFrom(_factory.Emails.LastTo(email));
            login = await client.PostAsJsonAsync(
                "/api/auth/login/verify-code", new VerifyLoginCodeRequest(challenge!.ChallengeId, code));
        }

        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        return client;
    }
}
