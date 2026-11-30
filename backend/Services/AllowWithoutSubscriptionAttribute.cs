namespace backend.Services;

/// <summary>
/// Exempts a controller or action from <see cref="SubscriptionGateFilter"/>. The gate is deny-by-default, so
/// this belongs only on what an expired user still needs: signing in and out, billing, and seeing or
/// disconnecting their banks. <c>PaywallTests</c> pins the exempt set.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, Inherited = true)]
public sealed class AllowWithoutSubscriptionAttribute : Attribute;
