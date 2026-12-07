using backend.Services;

namespace backend.Tests;

/*
 * Test cases:
 * 1. Checkout offers card only, so Stripe Link never shows a Link login remembered from someone else in the browser.
 */
public sealed class CheckoutOptionsTests
{
    [Fact]
    public void Checkout_offers_card_only_so_link_is_off()
    {
        var options = StripeBillingGateway.BuildCheckoutOptions(
            new StripeOptions { PriceId = "price_test", FrontendBaseUrl = "http://localhost:5173" },
            "cus_test",
            Guid.NewGuid());

        Assert.Equal(["card"], options.AllowedPaymentMethodTypes);
    }
}
