using backend.Services;

namespace backend.Extensions;

public static class AccountDeletionExtensions
{
    public static IServiceCollection AddAccountDeletion(this IServiceCollection services, IConfiguration configuration)
    {
        services
            .AddOptions<AccountDeletionOptions>()
            .Bind(configuration.GetSection(AccountDeletionOptions.SectionName))
            .Validate(
                options => options.GracePeriodDays is >= 1 and <= 365,
                "AccountDeletion:GracePeriodDays must be between 1 and 365.")
            .ValidateOnStart();

        services.AddScoped<AccountDeletionService>();
        services.AddHostedService<AccountPurgeWorker>();
        return services;
    }
}
