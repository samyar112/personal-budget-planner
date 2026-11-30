namespace backend.Models;

public class User
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string Email { get; set; }
    public required string Name { get; set; }
    public string? PasswordHash { get; set; }
    public string? GoogleSubject { get; set; }
    public DateTime DateEntered { get; set; } = DateTime.UtcNow;

    /// <summary>Set once the user proves they own <see cref="Email"/>. Null means unverified.</summary>
    public DateTime? EmailVerifiedAt { get; set; }

    /// <summary>Consecutive failed password attempts since the last successful login.</summary>
    public int FailedLoginAttempts { get; set; }

    /// <summary>When set and in the future, login is rejected until this UTC time.</summary>
    public DateTime? LockoutEnd { get; set; }

    public UserRole Role { get; set; } = UserRole.User;

    /// <summary>False blocks login and refresh. Set by an admin; never deletes data.</summary>
    public bool IsActive { get; set; } = true;

    /// <summary>Stripe customer, created at first checkout so later webhooks can be matched to this user.</summary>
    public string? StripeCustomerId { get; set; }

    /// <summary>Stripe's own subscription status (<c>active</c>, <c>canceled</c>, ...). Written only by the webhook.</summary>
    public string? SubscriptionStatus { get; set; }

    /// <summary>Creation time of the Stripe event that last set the status. Older events arriving late are ignored.</summary>
    public DateTime? SubscriptionUpdatedAt { get; set; }

    /// <summary>
    /// When the user asked to delete their account. Stripe and Plaid are already disconnected by then; the account
    /// is locked to a restore screen and purged once the grace period in <c>AccountDeletion</c> has passed.
    /// </summary>
    public DateTime? DeletionRequestedAt { get; set; }
}
