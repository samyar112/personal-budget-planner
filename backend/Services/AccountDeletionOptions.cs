namespace backend.Services;

/// <summary>How long a requested deletion waits before the account is purged.</summary>
public sealed class AccountDeletionOptions
{
    public const string SectionName = "AccountDeletion";

    /// <summary>Stated in the privacy policy and the confirmation email; change all three together.</summary>
    public int GracePeriodDays { get; set; } = 30;

    public TimeSpan GracePeriod => TimeSpan.FromDays(GracePeriodDays);
}
