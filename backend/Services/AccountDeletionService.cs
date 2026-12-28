using backend.Data;
using backend.Models;
using backend.Services.Email;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Stripe;

namespace backend.Services;

public enum AccountDeletionStatus
{
    Scheduled,
    NotFound,
    Refused,
    StripeFailed,
    PlaidFailed,
}

/// <summary><see cref="PurgeAt"/> is set only when the deletion was scheduled.</summary>
public sealed record AccountDeletionResult(AccountDeletionStatus Status, DateTime? PurgeAt = null);

/// <summary>
/// Self-service deletion in two stages. On request every outside service is disconnected at once: the Stripe
/// customer is deleted (cancelling any subscription) and each bank is removed at Plaid. Only when both succeed is
/// the account marked and every session ended; a failure leaves it unmarked so the user can retry, and steps
/// already done stay done. After the grace period <see cref="PurgeDueAsync"/> deletes the account and its rows.
/// </summary>
public sealed class AccountDeletionService(
    AppDbContext db,
    IBillingGateway billing,
    PlaidUnlinkService plaidUnlink,
    IEmailSender emailSender,
    IOptions<AccountDeletionOptions> options,
    ILogger<AccountDeletionService> logger)
{
    private const int MaxConflictRetries = 3;

    public async Task<AccountDeletionResult> RequestAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await db.Users.FirstOrDefaultAsync(candidate => candidate.Id == userId, cancellationToken);
        if (user is null)
        {
            return new AccountDeletionResult(AccountDeletionStatus.NotFound);
        }

        // Deleting the last admin would lock everyone out of the admin pages.
        if (user.Role == UserRole.Admin)
        {
            return new AccountDeletionResult(AccountDeletionStatus.Refused);
        }

        var now = DateTime.UtcNow;

        if (user.StripeCustomerId is { } customerId)
        {
            try
            {
                await billing.DeleteCustomerAsync(customerId, cancellationToken);
            }
            catch (StripeException ex)
            {
                logger.LogWarning("Stripe customer delete failed for user {UserId}: {Reason}", userId, ex.Message);
                return new AccountDeletionResult(AccountDeletionStatus.StripeFailed);
            }

            // Saved at once, so a retry after a Plaid failure does not ask Stripe again. The deletion webhook that
            // follows matches no user and is acknowledged.
            user.StripeCustomerId = null;
            user.SubscriptionStatus = "canceled";
            user.SubscriptionUpdatedAt = now;
            await db.SaveChangesAsync(cancellationToken);
        }

        var itemIds = await db.PlaidItems
            .Where(item => item.UserId == userId)
            .Select(item => item.Id)
            .ToListAsync(cancellationToken);
        foreach (var itemId in itemIds)
        {
            if (await plaidUnlink.UnlinkAsync(userId, itemId, cancellationToken) == PlaidUnlinkStatus.PlaidFailed)
            {
                return new AccountDeletionResult(AccountDeletionStatus.PlaidFailed);
            }
        }

        await MarkAsync(userId, now, cancellationToken);

        var purgeAt = now + options.Value.GracePeriod;
        try
        {
            await emailSender.SendAsync(EmailTemplates.DeletionScheduled(user.Email, purgeAt), cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // The deletion stands; the date is also shown on the restore screen at the next sign-in.
            logger.LogError(exception, "Deletion confirmation email failed for user {UserId}.", userId);
        }

        return new AccountDeletionResult(AccountDeletionStatus.Scheduled, purgeAt);
    }

    /// <summary>Marks the account and ends every session in one save, retrying if a session rotates meanwhile.</summary>
    private async Task MarkAsync(Guid userId, DateTime now, CancellationToken cancellationToken)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                var user = await db.Users.SingleAsync(candidate => candidate.Id == userId, cancellationToken);
                user.DeletionRequestedAt = now;
                await RefreshTokenService.EndAllSessionsAsync(db, userId, now, cancellationToken);
                await db.SaveChangesAsync(cancellationToken);
                return;
            }
            catch (DbUpdateConcurrencyException) when (attempt < MaxConflictRetries - 1)
            {
                db.ChangeTracker.Clear();
            }
        }
    }

    /// <summary>Cancels a pending deletion. Banks and billing were disconnected for good and are not restored.</summary>
    public async Task RestoreAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await db.Users.FirstOrDefaultAsync(candidate => candidate.Id == userId, cancellationToken);
        if (user?.DeletionRequestedAt is null)
        {
            return;
        }

        user.DeletionRequestedAt = null;
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Deletes every account whose grace period has ended, one at a time, so one failure cannot block the rest;
    /// a failed account is retried on the next run. Returns how many were purged.
    /// </summary>
    public async Task<int> PurgeDueAsync(DateTime now, CancellationToken cancellationToken)
    {
        var cutoff = now - options.Value.GracePeriod;
        var dueIds = await db.Users
            .Where(user => user.DeletionRequestedAt != null && user.DeletionRequestedAt <= cutoff)
            .Select(user => user.Id)
            .ToListAsync(cancellationToken);

        var purged = 0;
        foreach (var userId in dueIds)
        {
            try
            {
                if (await PurgeAsync(userId, cancellationToken))
                {
                    purged++;
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogError(exception, "Purging account {UserId} failed; it will be retried.", userId);
            }
            finally
            {
                db.ChangeTracker.Clear();
            }
        }

        return purged;
    }

    /// <summary>
    /// Removes the user and every row they own in one save. Each table is removed explicitly rather than left to
    /// the database cascades, so the purge is the same on every provider and nothing depends on a cascade path.
    /// </summary>
    private async Task<bool> PurgeAsync(Guid userId, CancellationToken cancellationToken)
    {
        // Banks were removed at request time and linking is blocked while pending. Should one remain anyway,
        // revoke it at Plaid first rather than delete our only copy of a live token.
        var itemIds = await db.PlaidItems.Where(item => item.UserId == userId).Select(item => item.Id)
            .ToListAsync(cancellationToken);
        foreach (var itemId in itemIds)
        {
            if (await plaidUnlink.UnlinkAsync(userId, itemId, cancellationToken) == PlaidUnlinkStatus.PlaidFailed)
            {
                return false;
            }
        }

        var user = await db.Users.SingleAsync(candidate => candidate.Id == userId, cancellationToken);

        db.Transactions.RemoveRange(await db.Transactions.Where(row => row.UserId == userId).ToListAsync(cancellationToken));
        db.Accounts.RemoveRange(await db.Accounts.Where(row => row.UserId == userId).ToListAsync(cancellationToken));
        db.AiRecommendations.RemoveRange(
            await db.AiRecommendations.Where(row => row.UserId == userId).ToListAsync(cancellationToken));
        db.CategoryBudgets.RemoveRange(
            await db.CategoryBudgets.Where(row => row.UserId == userId).ToListAsync(cancellationToken));
        db.CategoryRules.RemoveRange(
            await db.CategoryRules.Where(row => row.UserId == userId).ToListAsync(cancellationToken));
        db.SavingsGoals.RemoveRange(
            await db.SavingsGoals.Where(row => row.UserId == userId).ToListAsync(cancellationToken));
        db.RefreshTokens.RemoveRange(await db.RefreshTokens.Where(row => row.UserId == userId).ToListAsync(cancellationToken));
        db.UserSessions.RemoveRange(await db.UserSessions.Where(row => row.UserId == userId).ToListAsync(cancellationToken));
        db.LoginChallenges.RemoveRange(
            await db.LoginChallenges.Where(row => row.UserId == userId).ToListAsync(cancellationToken));
        db.EmailVerificationTokens.RemoveRange(
            await db.EmailVerificationTokens.Where(row => row.UserId == userId).ToListAsync(cancellationToken));
        db.PasswordResetTokens.RemoveRange(
            await db.PasswordResetTokens.Where(row => row.UserId == userId).ToListAsync(cancellationToken));

        // The admin's action stays on record; who it was done to does not.
        foreach (var entry in await db.AdminAuditEntries.Where(row => row.TargetUserId == userId).ToListAsync(cancellationToken))
        {
            entry.TargetUserId = null;
        }

        // Error log rows are kept for diagnosis but no longer point at a person.
        foreach (var entry in await db.ErrorLogEntries.Where(row => row.UserId == userId).ToListAsync(cancellationToken))
        {
            entry.UserId = null;
        }

        db.Users.Remove(user);
        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Purged account {UserId}.", userId);
        return true;
    }
}
