namespace backend.DTOs;

/// <summary>A deletion code has been emailed. The code itself never appears here.</summary>
public sealed record DeletionCodeResponse(
    Guid ChallengeId,
    DateTime ResendAvailableAt);

/// <summary>The challenge from <c>deletion/code</c> plus the emailed 6-digit code. Never logged.</summary>
public sealed record ConfirmDeletionRequest(Guid ChallengeId, string Code);

/// <summary>Billing and banks are already disconnected; everything else is purged at <c>PurgeAt</c>.</summary>
public sealed record DeletionScheduledResponse(DateTime PurgeAt);
