using backend.Services;

namespace backend.Extensions;

public static class BlogExtensions
{
    /// <summary>
    /// The pipeline key is optional: empty switches draft ingest off. A short one is a misconfiguration and fails
    /// at boot, since the key is the only thing guarding the endpoint.
    /// </summary>
    public static IServiceCollection AddBlog(this IServiceCollection services, IConfiguration configuration)
    {
        services
            .AddOptions<BlogIngestOptions>()
            .Bind(configuration.GetSection(BlogIngestOptions.SectionName))
            .Validate(
                options => options.ApiKey.Length == 0 || options.ApiKey.Length >= BlogIngestOptions.MinKeyLength,
                $"BlogIngest:ApiKey must be empty or at least {BlogIngestOptions.MinKeyLength} characters.")
            .ValidateOnStart();

        return services;
    }
}
