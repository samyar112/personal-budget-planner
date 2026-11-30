import { useState } from "react";
import { formatPurgeDate, restoreAccount } from "../api/account";
import { ApiError } from "../api/auth";

/**
 * All a user awaiting deletion can reach: the API refuses everything else (403). Restoring brings back the
 * account and its remaining data, not the banks or the subscription, which were disconnected for good.
 */
const RestoreAccount = ({ purgeAt, onRestored }: { purgeAt: string; onRestored: () => void }) => {
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");

  const restore = async () => {
    setBusy(true);
    setError("");
    try {
      await restoreAccount();
      onRestored();
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "Could not restore your account. Try again.");
      setBusy(false);
    }
  };

  return (
    <section className="card glass-card dashboard-card" aria-labelledby="restore-heading">
      <div className="card-body">
        <h4 id="restore-heading" className="mb-1">
          Your account is scheduled for deletion
        </h4>
        <p className="card-section-sub mb-3">
          It will be permanently deleted on <strong className="text-body">{formatPurgeDate(purgeAt)}</strong>.
        </p>
        <p className="small text-body-secondary mb-3">
          Restoring keeps your account and remaining data. Your banks were disconnected and your subscription was
          cancelled, so you will need to reconnect your banks, and subscribe again if your free trial has ended.
        </p>
        <button type="button" className="btn btn-primary text-nav" onClick={() => void restore()} disabled={busy}>
          {busy && <span className="spinner-border spinner-border-sm me-2" aria-hidden="true" />}
          Restore my account
        </button>
        {error && (
          <p className="text-danger small mt-2 mb-0" role="alert">
            {error}
          </p>
        )}
      </div>
    </section>
  );
};

export default RestoreAccount;
