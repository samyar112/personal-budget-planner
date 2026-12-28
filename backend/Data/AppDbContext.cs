using backend.Services;
using backend.Models;
using Microsoft.EntityFrameworkCore;

namespace backend.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<User> Users => Set<User>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<EmailVerificationToken> EmailVerificationTokens => Set<EmailVerificationToken>();
    public DbSet<PasswordResetToken> PasswordResetTokens => Set<PasswordResetToken>();
    public DbSet<LoginChallenge> LoginChallenges => Set<LoginChallenge>();
    public DbSet<AdminAuditEntry> AdminAuditEntries => Set<AdminAuditEntry>();
    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<PlaidItem> PlaidItems => Set<PlaidItem>();
    public DbSet<Transaction> Transactions => Set<Transaction>();
    public DbSet<AiRecommendation> AiRecommendations => Set<AiRecommendation>();
    public DbSet<ErrorLogEntry> ErrorLogEntries => Set<ErrorLogEntry>();
    public DbSet<UserSession> UserSessions => Set<UserSession>();
    public DbSet<CategoryBudget> CategoryBudgets => Set<CategoryBudget>();
    public DbSet<BlogPost> BlogPosts => Set<BlogPost>();
    public DbSet<CategoryRule> CategoryRules => Set<CategoryRule>();
    public DbSet<SavingsGoal> SavingsGoals => Set<SavingsGoal>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<User>()
            .HasIndex(user => user.Email)
            .IsUnique();

        // Webhooks find the user by customer id.
        modelBuilder.Entity<User>()
            .HasIndex(user => user.StripeCustomerId)
            .IsUnique();

        modelBuilder.Entity<User>()
            .Property(user => user.StripeCustomerId)
            .HasMaxLength(255);

        modelBuilder.Entity<User>()
            .Property(user => user.SubscriptionStatus)
            .HasMaxLength(32);

        // The purge job looks for accounts whose grace period has ended.
        modelBuilder.Entity<User>()
            .HasIndex(user => user.DeletionRequestedAt);

        modelBuilder.Entity<User>()
            .Property(user => user.Role)
            .HasConversion<string>()
            .HasMaxLength(20);

        modelBuilder.Entity<RefreshToken>(entity =>
        {
            entity.HasIndex(token => token.TokenHash).IsUnique();
            entity.HasIndex(token => token.UserId);
            entity.HasIndex(token => token.FamilyId);
            // Of two parallel rotations or revocations only one may save.
            entity.Property(token => token.RevokedAt).IsConcurrencyToken();
            entity.HasOne(token => token.User)
                .WithMany()
                .HasForeignKey(token => token.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<EmailVerificationToken>(entity =>
        {
            entity.HasIndex(token => token.TokenHash).IsUnique();
            entity.HasIndex(token => token.UserId);
            entity.HasOne(token => token.User)
                .WithMany()
                .HasForeignKey(token => token.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PasswordResetToken>(entity =>
        {
            entity.HasIndex(token => token.TokenHash).IsUnique();
            entity.HasIndex(token => token.UserId);
            entity.HasOne(token => token.User)
                .WithMany()
                .HasForeignKey(token => token.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<LoginChallenge>(entity =>
        {
            entity.HasIndex(challenge => challenge.UserId);
            entity.Property(challenge => challenge.Purpose).HasConversion<string>().HasMaxLength(20);
            // Two requests must not both spend the same attempt or the same code.
            entity.Property(challenge => challenge.Attempts).IsConcurrencyToken();
            entity.Property(challenge => challenge.UsedAt).IsConcurrencyToken();
            entity.HasOne(challenge => challenge.User)
                .WithMany()
                .HasForeignKey(challenge => challenge.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // The audit trail must outlive the accounts it describes. Admins cannot be deleted, so the admin side
        // restricts; a purged target is cleared rather than deleting the record of what was done.
        modelBuilder.Entity<AdminAuditEntry>(entity =>
        {
            entity.Property(entry => entry.Action).HasConversion<string>().HasMaxLength(20);
            entity.HasIndex(entry => entry.AdminId);
            entity.HasIndex(entry => entry.TargetUserId);
            entity.HasOne<User>()
                .WithMany()
                .HasForeignKey(entry => entry.AdminId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<User>()
                .WithMany()
                .HasForeignKey(entry => entry.TargetUserId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<Account>(entity =>
        {
            entity.Property(account => account.Name).HasMaxLength(200);
            entity.Property(account => account.Institution).HasMaxLength(200);
            entity.Property(account => account.PlaidAccountId).HasMaxLength(200);
            entity.Property(account => account.Mask).HasMaxLength(10);
            entity.Property(account => account.Type).HasMaxLength(20);
            entity.Property(account => account.Subtype).HasMaxLength(50);
            // Stored as a string, like Transaction.Source, so a reordered enum cannot corrupt data.
            entity.Property(account => account.Source).HasConversion<string>().HasMaxLength(20);
            entity.Property(account => account.CurrentBalance).HasPrecision(18, 2);
            entity.Property(account => account.CreditLimit).HasPrecision(18, 2);
            entity.HasIndex(account => account.UserId);
            // An exchange matches existing rows on (user, Plaid account id); null ids never collide.
            entity.HasIndex(account => new { account.UserId, account.PlaidAccountId }).IsUnique();
            entity.HasIndex(account => account.PlaidItemId);
            entity.HasOne(account => account.User)
                .WithMany()
                .HasForeignKey(account => account.UserId)
                .OnDelete(DeleteBehavior.Cascade);
            // PlaidItem and Account both cascade from User; NoAction avoids a second cascade path,
            // as on Transaction.Account.
            entity.HasOne(account => account.PlaidItem)
                .WithMany()
                .HasForeignKey(account => account.PlaidItemId)
                .OnDelete(DeleteBehavior.NoAction);
        });

        modelBuilder.Entity<PlaidItem>(entity =>
        {
            entity.Property(item => item.ItemId).HasMaxLength(200);
            entity.Property(item => item.EncryptedAccessToken).HasMaxLength(1000);
            entity.Property(item => item.InstitutionId).HasMaxLength(100);
            entity.Property(item => item.InstitutionName).HasMaxLength(200);
            entity.Property(item => item.InstitutionLogo).HasMaxLength(PlaidItem.MaxLogoLength);
            entity.Property(item => item.InstitutionColor).HasMaxLength(7);
            entity.Property(item => item.SyncCursor).HasMaxLength(1000);
            // Of two syncs racing on one item only the first may save; the loser's cursor is discarded.
            entity.Property(item => item.LastSyncedAt).IsConcurrencyToken();
            entity.HasIndex(item => item.ItemId).IsUnique();
            entity.HasIndex(item => item.UserId);
            entity.HasOne(item => item.User)
                .WithMany()
                .HasForeignKey(item => item.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<AiRecommendation>(entity =>
        {
            entity.Property(row => row.PayloadSha256).HasMaxLength(64);
            entity.Property(row => row.PromptVersion).HasMaxLength(20);
            entity.Property(row => row.Source).HasConversion<string>().HasMaxLength(10);
            entity.Property(row => row.Model).HasMaxLength(200);
            // The daily limit counts a user's rows since midnight UTC.
            entity.HasIndex(row => new { row.UserId, row.CreatedAt });
            entity.HasOne<User>()
                .WithMany()
                .HasForeignKey(row => row.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Transaction>(entity =>
        {
            entity.Property(transaction => transaction.Source).HasConversion<string>().HasMaxLength(20);
            entity.Property(transaction => transaction.Description).HasMaxLength(500);
            entity.Property(transaction => transaction.Category).HasMaxLength(100);
            entity.Property(transaction => transaction.Subcategory).HasMaxLength(100);
            entity.Property(transaction => transaction.ExternalId).HasMaxLength(200);
            entity.Property(transaction => transaction.Amount).HasPrecision(18, 2);
            // The list query is always "this user, newest first", optionally within a date range.
            entity.HasIndex(transaction => new { transaction.UserId, transaction.Date });
            entity.HasIndex(transaction => transaction.AccountId);
            // Lets P4/P6 skip a row they have already written. Null ids (seed rows) never collide.
            entity.HasIndex(transaction => new { transaction.UserId, transaction.Source, transaction.ExternalId })
                .IsUnique();
            entity.HasOne(transaction => transaction.User)
                .WithMany()
                .HasForeignKey(transaction => transaction.UserId)
                .OnDelete(DeleteBehavior.Cascade);
            // Account and Transaction both cascade from User; NoAction avoids a second cascade path
            // and is checked at statement end, so deleting a user still removes both.
            entity.HasOne(transaction => transaction.Account)
                .WithMany()
                .HasForeignKey(transaction => transaction.AccountId)
                .OnDelete(DeleteBehavior.NoAction);
        });

        modelBuilder.Entity<ErrorLogEntry>(entity =>
        {
            entity.Property(entry => entry.TraceId).HasMaxLength(100);
            entity.Property(entry => entry.Method).HasMaxLength(10);
            entity.Property(entry => entry.Path).HasMaxLength(500);
            entity.Property(entry => entry.ExceptionType).HasMaxLength(300);
            entity.Property(entry => entry.Message).HasMaxLength(2000);
            entity.Property(entry => entry.StackTrace).HasMaxLength(8000);
            // The admin list is newest first, and the purge deletes by age.
            entity.HasIndex(entry => entry.OccurredAt);
        });

        modelBuilder.Entity<UserSession>(entity =>
        {
            entity.Property(session => session.LoginMethod).HasConversion<string>().HasMaxLength(20);
            entity.HasIndex(session => session.UserId);
            // The admin list is most recently seen first, and "active" filters on it.
            entity.HasIndex(session => session.LastSeenAt);
            entity.HasOne(session => session.User)
                .WithMany()
                .HasForeignKey(session => session.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<CategoryBudget>(entity =>
        {
            entity.Property(budget => budget.Category).HasMaxLength(100);
            entity.Property(budget => budget.MonthlyLimit).HasPrecision(18, 2);
            // One limit per category; PUT upserts on this pair.
            entity.HasIndex(budget => new { budget.UserId, budget.Category }).IsUnique();
            entity.HasOne(budget => budget.User)
                .WithMany()
                .HasForeignKey(budget => budget.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<CategoryRule>(entity =>
        {
            entity.Property(rule => rule.MatchKey).HasMaxLength(Services.CategoryRules.MaxKeyLength);
            entity.Property(rule => rule.Category).HasMaxLength(100);
            // One choice per payee; a later choice replaces it.
            entity.HasIndex(rule => new { rule.UserId, rule.MatchKey }).IsUnique();
            entity.HasOne(rule => rule.User)
                .WithMany()
                .HasForeignKey(rule => rule.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<SavingsGoal>(entity =>
        {
            entity.Property(goal => goal.Name).HasMaxLength(SavingsGoal.MaxNameLength);
            entity.Property(goal => goal.TargetAmount).HasPrecision(18, 2);
            entity.Property(goal => goal.SavedAmount).HasPrecision(18, 2);
            entity.HasIndex(goal => goal.UserId);
            entity.HasOne(goal => goal.User)
                .WithMany()
                .HasForeignKey(goal => goal.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<BlogPost>(entity =>
        {
            entity.Property(post => post.Slug).HasMaxLength(BlogValidation.MaxSlugLength);
            entity.Property(post => post.Title).HasMaxLength(BlogValidation.MaxTitleLength);
            entity.Property(post => post.Summary).HasMaxLength(BlogValidation.MaxSummaryLength);
            entity.Property(post => post.ReviewNotes).HasMaxLength(BlogValidation.MaxReviewNotesLength);
            entity.Property(post => post.Status).HasConversion<string>().HasMaxLength(20);
            entity.HasIndex(post => post.Slug).IsUnique();
            // Public list: published, newest first. Admin list: drafts. Publish: the rest of a batch.
            entity.HasIndex(post => new { post.Status, post.PublishedAt });
            entity.HasIndex(post => post.BatchId);
            // A post's sources are read and written only with the post, so they live in one jsonb column.
            entity.OwnsMany(post => post.Sources, sources =>
            {
                sources.ToJson();
                sources.Property(source => source.Title).HasMaxLength(BlogValidation.MaxSourceTitleLength);
                sources.Property(source => source.Url).HasMaxLength(BlogValidation.MaxSourceUrlLength);
            });
        });
    }
}
