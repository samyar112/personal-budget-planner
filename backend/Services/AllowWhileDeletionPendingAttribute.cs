namespace backend.Services;

/// <summary>
/// Exempts a controller or action from <see cref="DeletionPendingGateFilter"/>. While a deletion is pending the
/// user may only sign in and out, see /me and restore; billing and banks are deliberately not on that list.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, Inherited = true)]
public sealed class AllowWhileDeletionPendingAttribute : Attribute;
