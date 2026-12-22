using System.Text.RegularExpressions;
using backend.Models;

namespace backend.Services;

public sealed record Categorization(string Category, string? Subcategory);

/// <summary>
/// Assigns every ledger row a category. Order: Plaid's own category, then keyword rules, then
/// <see cref="TransactionCategory.Other"/>. Never returns null.
/// </summary>
public static class TransactionCategorizer
{
    private enum Direction { Any, In, Out }

    private sealed record Rule(Regex Pattern, string Category, string? Subcategory, Direction Direction);

    // Card issuers. Only trusted next to payment wording: "DISCOVER" alone can be a shop.
    private const string CardIssuers = "CAPITAL ONE|DISCOVER|AMEX|AMERICAN EXPRESS|CHASE CREDIT|CITI ?CARD|SYNCHRONY|BARCLAYCARD|APPLECARD";

    // Ordered: the first match wins, so put specific words before general ones. Whole words only,
    // so "RENT" does not match "CURRENT". Payroll comes before transfer, so "ACH TRANSFER PAYROLL" is income.
    // Money sent to people and cash taken out get the subcategories summaries count as spending.
    // Bills match money out only, so a deposit from an insurer or a university is not guessed at.
    // A card paid from checking is deliberately not the credit-card-payment subcategory: the card's purchases
    // are not in the ledger, so the payment has to count as spending.
    private static readonly Rule[] Rules =
    [
        Keyword("PAYROLL|DIRECT DEP|SALARY", TransactionCategory.Income, "INCOME_WAGES", Direction.In),
        Keyword("ATM WITHDRAWAL|ATM W/D|CASH WITHDRAWAL", TransactionCategory.TransferOut, TransactionCategory.CashWithdrawal, Direction.Out),
        Keyword("ZELLE|VENMO|CASH APP", TransactionCategory.TransferOut, TransactionCategory.OtherTransferOut, Direction.Out),
        Keyword("TRANSFER|ZELLE|VENMO|CASH APP|PAYMENT THANK YOU", TransactionCategory.TransferIn, "TRANSFER_IN_ACCOUNT_TRANSFER", Direction.In),
        Keyword("TRANSFER|PAYMENT THANK YOU", TransactionCategory.TransferOut, "TRANSFER_OUT_ACCOUNT_TRANSFER", Direction.Out),
        Keyword(@"SHELL|CHEVRON|EXXON|BP OIL|BP PRODUCTS|BP#?\d+|FUEL|GAS STATION", TransactionCategory.Transportation, "TRANSPORTATION_GAS"),
        Bill("STUDENT LOAN|NELNET|MOHELA|AIDVANTAGE", TransactionCategory.LoanPayments, "LOAN_PAYMENTS_STUDENT_LOAN_PAYMENT"),
        Bill("MORTGAGE", TransactionCategory.LoanPayments, "LOAN_PAYMENTS_MORTGAGE_PAYMENT"),
        Bill("AUTO LOAN|CAR LOAN|CAR PAYMENT|TOYOTA FINANCIAL|HONDA FINANCE|FORD CREDIT", TransactionCategory.LoanPayments, "LOAN_PAYMENTS_CAR_PAYMENT"),
        Bill($"(?:WITHDRAWAL TO|PAYMENT TO|PMT TO|AUTHORIZED PMT) (?:{CardIssuers})|(?:{CardIssuers}) (?:MOBILE PMT|E-PAYMENT|CRCARDPMT|EPAY|AUTOPAY|PAYMENT|PYMT|PMT)|CREDIT (?:CARD|CRD) (?:PAYMENT|PYMT|PMT)|LOAN (?:PAYMENT|PYMT|PMT)", TransactionCategory.LoanPayments, "LOAN_PAYMENTS_OTHER_PAYMENT"),
        // Statement names are cut off, e.g. "GAS SERVI". The fuel rule above keeps branded and "gas station" rows.
        Bill(@"GAS SERV(?:I|IC|ICE)?(?! STATION)|NATURAL GAS|ATMOS|EVERGY|XCEL ENERGY|DUKE ENERGY|POWER (?:AND|&) LIGHT", TransactionCategory.RentAndUtilities, "RENT_AND_UTILITIES_GAS_AND_ELECTRICITY"),
        Bill("WASTE MANAGEMENT|WASTE CONNECTIONS|SANITATION|SEWER", TransactionCategory.RentAndUtilities, "RENT_AND_UTILITIES_SEWAGE_AND_WASTE_MANAGEMENT"),
        Bill(@"COMCAST|XFINITY|SPECTRUM|COX COMM\w*", TransactionCategory.RentAndUtilities, "RENT_AND_UTILITIES_INTERNET_AND_CABLE"),
        Bill("VERIZON|T-MOBILE|TMOBILE|AT&T", TransactionCategory.RentAndUtilities, "RENT_AND_UTILITIES_TELEPHONE"),
        Bill(@"PROPERTY (?:MAN\w*|MGMT|MGT)|APARTMENTS", TransactionCategory.RentAndUtilities, "RENT_AND_UTILITIES_RENT"),
        Keyword(@"SAM'?S ?CLUB|BJ'?S WHOLESALE|COSTCO", TransactionCategory.GeneralMerchandise, "GENERAL_MERCHANDISE_SUPERSTORES"),
        Keyword("UBER|LYFT|PARKING|TRANSIT", TransactionCategory.Transportation, null),
        Keyword("NETFLIX|NFLX|SPOTIFY|HULU|DISNEY|CINEMA|THEATER", TransactionCategory.Entertainment, null),
        Keyword("STARBUCKS|COFFEE|CAFE", TransactionCategory.FoodAndDrink, "FOOD_AND_DRINK_COFFEE"),
        Keyword("GROCERY|KROGER|SAFEWAY|ALDI|WHOLE FOODS|DILLONS", TransactionCategory.FoodAndDrink, "FOOD_AND_DRINK_GROCERIES"),
        Keyword("RESTAURANT|PIZZA|BURGER|MCDONALD|TACO|DINER", TransactionCategory.FoodAndDrink, "FOOD_AND_DRINK_RESTAURANT"),
        Keyword("WAL-MART|WALMART|TARGET|AMAZON|AMZN", TransactionCategory.GeneralMerchandise, null),
        Keyword("RENT|ELECTRIC|WATER|INTERNET|UTILITY|UTILITIES", TransactionCategory.RentAndUtilities, null),
        // "DENTAL INSURANCE" is insurance, so this comes before the medical rule.
        Bill(@"INSURANCE|INSUR|INS PREM\w*|GEICO|STATE FARM|ALLSTATE|LIBERTY MUTUAL|BLUE CROSS|BCBS|AETNA|CIGNA|HUMANA", TransactionCategory.GeneralServices, "GENERAL_SERVICES_INSURANCE"),
        Keyword("PHARMACY|CVS|WALGREENS|CLINIC|DENTAL|HOSPITAL", TransactionCategory.Medical, null),
        // Health insurers are often cut off ("HEALTHCAR"). After medical, so a healthcare clinic stays medical.
        Bill(@"HEALTHCAR\w*", TransactionCategory.GeneralServices, "GENERAL_SERVICES_INSURANCE"),
        // Card rows carry the city, so towns named after a school are excluded.
        Bill("TUITION|UNIVERSITY(?! PARK| PL| CITY)|UNIV OF|COLLEGE(?! STATION| PARK)", TransactionCategory.GeneralServices, "GENERAL_SERVICES_EDUCATION"),
        Keyword("AIRLINES|HOTEL|AIRBNB", TransactionCategory.Travel, null),
        Keyword("OVERDRAFT|ATM FEE|SERVICE FEE|MONTHLY FEE", TransactionCategory.BankFees, null),
    ];

    private static readonly HashSet<string> PlaidPrimaries = TransactionCategory.All
        .Where(category => category != TransactionCategory.Other)
        .ToHashSet();

    /// <param name="amount">Ledger sign: positive is money in. Keyword rules for transfers and pay depend on it.</param>
    public static Categorization Categorize(string? plaidPrimary, string? plaidDetailed, string? merchant, string description, decimal amount)
    {
        (plaidPrimary, plaidDetailed) = TransactionCategory.FromPlaid(plaidPrimary, plaidDetailed);
        if (plaidPrimary is not null && PlaidPrimaries.Contains(plaidPrimary))
        {
            // A detailed code from a different primary is not trusted.
            var subcategory = plaidDetailed is not null && plaidDetailed.StartsWith(plaidPrimary + "_", StringComparison.Ordinal)
                ? plaidDetailed
                : null;
            return new Categorization(plaidPrimary, subcategory);
        }

        var text = $"{merchant} {description}";
        foreach (var rule in Rules)
        {
            if (Applies(rule.Direction, amount) && rule.Pattern.IsMatch(text))
            {
                return new Categorization(rule.Category, rule.Subcategory);
            }
        }

        return new Categorization(TransactionCategory.Other, null);
    }

    private static bool Applies(Direction direction, decimal amount) => direction switch
    {
        Direction.In => amount > 0,
        Direction.Out => amount < 0,
        _ => true,
    };

    private static Rule Bill(string alternatives, string category, string subcategory) =>
        Keyword(alternatives, category, subcategory, Direction.Out);

    private static Rule Keyword(string alternatives, string category, string? subcategory, Direction direction = Direction.Any) =>
        new(new Regex($@"\b(?:{alternatives})\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled), category, subcategory, direction);
}
