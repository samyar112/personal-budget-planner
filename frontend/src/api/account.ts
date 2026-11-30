import { ApiError, apiFetch } from "./auth";

export type DeletionChallenge = {
  challengeId: string;
  /** ISO time after which another code may be requested. */
  resendAvailableAt: string;
};

/** The API's own message from a problem response, when it sent one. */
async function problemDetail(response: Response): Promise<string | null> {
  try {
    const body = (await response.json()) as { detail?: unknown };
    return typeof body.detail === "string" ? body.detail : null;
  } catch {
    return null;
  }
}

/** Emails a 6-digit code to confirm deleting the account, once `email` matches the account's. Works for password and Google users alike. */
export async function requestDeletionCode(email: string): Promise<DeletionChallenge> {
  const response = await apiFetch("/api/account/deletion/code", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ email }),
  });
  if (response.ok) {
    return (await response.json()) as DeletionChallenge;
  }

  throw new ApiError(
    response.status === 429
      ? "Too many requests. Wait a minute and try again."
      : ((await problemDetail(response)) ?? "Could not send the code. Try again."),
    response.status,
  );
}

/**
 * Confirms the deletion. On success Stripe and Plaid are already disconnected, every session has ended and the
 * cookies are cleared; returns the ISO time the account will be purged.
 */
export async function confirmDeletion(challengeId: string, code: string): Promise<string> {
  const response = await apiFetch("/api/account/deletion", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ challengeId, code }),
  });
  if (response.ok) {
    return ((await response.json()) as { purgeAt: string }).purgeAt;
  }

  throw new ApiError(
    response.status === 429
      ? "Too many attempts. Wait a minute and try again."
      : ((await problemDetail(response)) ?? "Could not delete your account. Try again."),
    response.status,
  );
}

/** Cancels a pending deletion. Banks must be reconnected afterwards; billing is not restored. */
export async function restoreAccount(): Promise<void> {
  const response = await apiFetch("/api/account/restore", { method: "POST" });
  if (!response.ok) {
    throw new ApiError("Could not restore your account. Try again.", response.status);
  }
}

/** "December 30, 2026" for an ISO time. */
export const formatPurgeDate = (iso: string) =>
  new Date(iso).toLocaleDateString(undefined, { year: "numeric", month: "long", day: "numeric" });
