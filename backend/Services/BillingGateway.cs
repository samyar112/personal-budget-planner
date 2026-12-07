using Microsoft.Extensions.Options;
using Stripe;

namespace backend.Services;

/// <summary>The outbound Stripe calls. Faked in tests so no test reaches Stripe.</summary>
public interface IBillingGateway
{
    /// <summary>Creates a customer tagged with our user id only; Checkout collects the email itself.</summary>
    Task<string> CreateCustomerAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>A hosted Checkout page for the subscription price. Card details never reach this API.</summary>
    Task<string> CreateCheckoutUrlAsync(string customerId, Guid userId, CancellationToken cancellationToken);

    /// <summary>Stripe's hosted portal, where the user cancels or changes their card.</summary>
    Task<string> CreatePortalUrlAsync(string customerId, CancellationToken cancellationToken);

    /// <summary>
    /// Deletes the customer, which cancels any subscription at once and drops the email and card Checkout stored.
    /// A customer Stripe no longer has counts as deleted.
    /// </summary>
    Task DeleteCustomerAsync(string customerId, CancellationToken cancellationToken);
}

public sealed class StripeBillingGateway(IOptions<StripeOptions> options) : IBillingGateway
{
    private readonly StripeOptions _options = options.Value;
    private readonly StripeClient _client = new(options.Value.SecretKey);

    public async Task<string> CreateCustomerAsync(Guid userId, CancellationToken cancellationToken)
    {
        var customer = await new CustomerService(_client).CreateAsync(
            new CustomerCreateOptions { Metadata = new Dictionary<string, string> { ["user_id"] = userId.ToString() } },
            cancellationToken: cancellationToken);
        return customer.Id;
    }

    public async Task<string> CreateCheckoutUrlAsync(string customerId, Guid userId, CancellationToken cancellationToken)
    {
        var session = await new Stripe.Checkout.SessionService(_client).CreateAsync(
            BuildCheckoutOptions(_options, customerId, userId),
            cancellationToken: cancellationToken);
        return session.Url;
    }

    /// <summary>The Checkout session request, kept separate so tests can check it without calling Stripe.</summary>
    public static Stripe.Checkout.SessionCreateOptions BuildCheckoutOptions(
        StripeOptions options, string customerId, Guid userId) => new()
    {
        Mode = "subscription",
        Customer = customerId,
        ClientReferenceId = userId.ToString(),
        // Card only, which turns Stripe Link off: Link remembers whoever last used it in this browser and would show
        // that person's email and saved card to the next user of a shared computer.
        AllowedPaymentMethodTypes = ["card"],
        LineItems = [new Stripe.Checkout.SessionLineItemOptions { Price = options.PriceId, Quantity = 1 }],
        SuccessUrl = $"{options.FrontendBaseUrl.TrimEnd('/')}/accounts?checkout=success",
        CancelUrl = $"{options.FrontendBaseUrl.TrimEnd('/')}/accounts?checkout=cancelled",
    };

    public async Task<string> CreatePortalUrlAsync(string customerId, CancellationToken cancellationToken)
    {
        var session = await new Stripe.BillingPortal.SessionService(_client).CreateAsync(
            new Stripe.BillingPortal.SessionCreateOptions
            {
                Customer = customerId,
                ReturnUrl = $"{_options.FrontendBaseUrl.TrimEnd('/')}/accounts",
            },
            cancellationToken: cancellationToken);
        return session.Url;
    }

    public async Task DeleteCustomerAsync(string customerId, CancellationToken cancellationToken)
    {
        try
        {
            await new CustomerService(_client).DeleteAsync(customerId, cancellationToken: cancellationToken);
        }
        catch (StripeException ex) when (ex.StripeError?.Code == "resource_missing")
        {
            // Already gone at Stripe, e.g. a retry after a later step failed.
        }
    }
}
