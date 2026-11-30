using System.Net;

namespace backend.Services.Email;

public static class EmailTemplates
{
    private const string Brand = "VaultBudget AI";

    public static EmailMessage Verification(string to, string link, TimeSpan validFor) =>
        Build(
            to,
            subject: $"Verify your {Brand} email",
            intro: $"Welcome to {Brand}. Confirm your email address to finish setting up your account.",
            action: "Verify email",
            link,
            validFor,
            ignoreNote: "If you did not create this account, you can ignore this email.");

    public static EmailMessage PasswordReset(string to, string link, TimeSpan validFor) =>
        Build(
            to,
            subject: $"Reset your {Brand} password",
            intro: $"We received a request to reset your {Brand} password.",
            action: "Reset password",
            link,
            validFor,
            ignoreNote: "If you did not ask for this, you can ignore this email. Your password has not changed.");

    public static EmailMessage LoginCode(string to, string code, TimeSpan validFor)
    {
        const string intro = $"Use this code to finish logging in to {Brand}.";
        const string ignoreNote =
            "If this was not you, someone knows your password. Reset it and do not share this code.";
        var expiry = $"This code expires in {Describe(validFor)}.";

        var text = $"{intro}\n\nCode: {code}\n\n{expiry}\n{ignoreNote}\n";
        var html = $"""
            <p>{WebUtility.HtmlEncode(intro)}</p>
            <p style="font-size:24px;letter-spacing:4px"><strong>{WebUtility.HtmlEncode(code)}</strong></p>
            <p>{WebUtility.HtmlEncode(expiry)}<br>{WebUtility.HtmlEncode(ignoreNote)}</p>
            """;

        return new EmailMessage(to, $"Your {Brand} login code", text, html);
    }

    /// <summary>
    /// Sent when someone registers with an address that already has an account. A Google-only
    /// account has no password to reset, so it is pointed at Continue with Google instead.
    /// </summary>
    public static EmailMessage AccountExists(string to, string loginUrl, bool hasPassword)
    {
        const string tried =
            $"Someone tried to create a {Brand} account with this email address, but you already have one. ";
        var body = hasPassword
            ? tried + "If that was you, log in instead, or reset your password if you have forgotten it."
            : tried + "It signs in with Google. If that was you, use \"Continue with Google\" on the log in page.";
        const string ignoreNote = "If it was not you, you can ignore this email. Your account has not changed.";

        var text = $"{body}\n\nLog in: {loginUrl}\n\n{ignoreNote}\n";
        var html = $"""
            <p>{WebUtility.HtmlEncode(body)}</p>
            <p><a href="{WebUtility.HtmlEncode(loginUrl)}">Log in</a></p>
            <p>{WebUtility.HtmlEncode(ignoreNote)}</p>
            """;

        return new EmailMessage(to, $"You already have a {Brand} account", text, html);
    }

    public static EmailMessage GoogleAccountNotice(string to)
    {
        const string body =
            $"Someone asked to reset the password for this {Brand} account, but it signs in with "
            + "Google and has no password. Use \"Continue with Google\" on the log in page instead.";
        const string ignoreNote = "If you did not ask for this, you can ignore this email.";

        var text = $"{body}\n\n{ignoreNote}\n";
        var html = $"""
            <p>{WebUtility.HtmlEncode(body)}</p>
            <p>{WebUtility.HtmlEncode(ignoreNote)}</p>
            """;

        return new EmailMessage(to, $"Signing in to {Brand}", text, html);
    }

    public static EmailMessage DeletionCode(string to, string code, TimeSpan validFor)
    {
        const string intro = $"Use this code to confirm deleting your {Brand} account.";
        const string ignoreNote =
            "If you did not ask for this, someone is signed in to your account. Do not share this code, "
            + "and change your password or sign out of Google on devices you do not recognise.";
        var expiry = $"This code expires in {Describe(validFor)}.";

        var text = $"{intro}\n\nCode: {code}\n\n{expiry}\n{ignoreNote}\n";
        var html = $"""
            <p>{WebUtility.HtmlEncode(intro)}</p>
            <p style="font-size:24px;letter-spacing:4px"><strong>{WebUtility.HtmlEncode(code)}</strong></p>
            <p>{WebUtility.HtmlEncode(expiry)}<br>{WebUtility.HtmlEncode(ignoreNote)}</p>
            """;

        return new EmailMessage(to, $"Confirm deleting your {Brand} account", text, html);
    }

    public static EmailMessage DeletionScheduled(string to, DateTime purgeAt)
    {
        var date = purgeAt.ToString("MMMM d, yyyy", System.Globalization.CultureInfo.InvariantCulture);
        const string done =
            $"Your {Brand} subscription has been cancelled and your banks have been disconnected, along with their transactions.";
        var when = $"The rest of your account and data will be permanently deleted on {date} (UTC).";
        const string restore =
            "Changed your mind? Sign in before then to restore your account. You will need to reconnect your banks, "
            + "and subscribe again if your free trial has ended.";

        var text = $"{done}\n\n{when}\n\n{restore}\n";
        var html = $"""
            <p>{WebUtility.HtmlEncode(done)}</p>
            <p>{WebUtility.HtmlEncode(when)}</p>
            <p>{WebUtility.HtmlEncode(restore)}</p>
            """;

        return new EmailMessage(to, $"Your {Brand} account is scheduled for deletion", text, html);
    }

    private static EmailMessage Build(
        string to, string subject, string intro, string action, string link, TimeSpan validFor, string ignoreNote)
    {
        var expiry = $"This link expires in {Describe(validFor)}.";

        var text = $"{intro}\n\n{action}: {link}\n\n{expiry}\n{ignoreNote}\n";

        var html = $"""
            <p>{WebUtility.HtmlEncode(intro)}</p>
            <p><a href="{WebUtility.HtmlEncode(link)}">{WebUtility.HtmlEncode(action)}</a></p>
            <p>{WebUtility.HtmlEncode(expiry)}<br>{WebUtility.HtmlEncode(ignoreNote)}</p>
            """;

        return new EmailMessage(to, subject, text, html);
    }

    private static string Describe(TimeSpan span) =>
        span.TotalHours >= 1
            ? $"{(int)span.TotalHours} hour(s)"
            : $"{(int)span.TotalMinutes} minute(s)";
}
