import { useState, type FormEvent } from "react";
import { useNavigate } from "react-router-dom";
import { confirmDeletion, formatPurgeDate, requestDeletionCode } from "../api/account";
import { ApiError } from "../api/auth";
import { clearAuthSession } from "./BrandName";

type Step = { kind: "idle" } | { kind: "code"; challengeId: string };

/**
 * The Delete account card on Settings. Three deliberate steps: retyping the account email, an emailed code (Google users have no password to
 * re-enter) and an explicit checkbox. On success the API has already signed the user out everywhere.
 */
const DeleteAccount = ({ email }: { email: string }) => {
  const navigate = useNavigate();
  const [step, setStep] = useState<Step>({ kind: "idle" });
  const [typedEmail, setTypedEmail] = useState("");
  const [emailTouched, setEmailTouched] = useState(false);
  const [code, setCode] = useState("");
  const [confirmed, setConfirmed] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");

  // The API checks this too; here it only keeps the button disabled until the email is typed out.
  const emailMatches = typedEmail.trim().toLowerCase() === email.toLowerCase();
  // Shown only after the field loses focus, so a half-typed address is not flagged from the first letter.
  const showEmailMismatch = emailTouched && typedEmail.trim() !== "" && !emailMatches;

  const sendCode = async () => {
    setBusy(true);
    setError("");
    try {
      const challenge = await requestDeletionCode(typedEmail.trim());
      setStep({ kind: "code", challengeId: challenge.challengeId });
      setCode("");
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "Could not send the code. Try again.");
    } finally {
      setBusy(false);
    }
  };

  const submit = async (event: FormEvent) => {
    event.preventDefault();
    if (step.kind !== "code") return;
    setBusy(true);
    setError("");
    try {
      const purgeAt = await confirmDeletion(step.challengeId, code.trim());
      clearAuthSession();
      navigate("/", {
        replace: true,
        state: {
          notice: `Your account will be deleted on ${formatPurgeDate(purgeAt)}. Sign in before then to restore it.`,
        },
      });
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "Could not delete your account. Try again.");
      setBusy(false);
    }
  };

  return (
    <section className="card glass-card dashboard-card mt-4" aria-labelledby="settings-delete">
      <div className="card-body">
        <h4 id="settings-delete" className="mb-1">
          Delete account
        </h4>
        <p className="card-section-sub mb-2">Permanently delete your account and your data.</p>
        <ul className="small text-body-secondary ps-3 mb-3">
          <li>Right away: your subscription is cancelled and your banks are disconnected, along with their transactions.</li>
          <li>You are signed out on every device.</li>
          <li>After 30 days, everything else is deleted for good: statements, history and your profile.</li>
          <li>Changed your mind? Sign in within 30 days to restore the account.</li>
        </ul>

        {step.kind === "idle" ? (
          <form
            onSubmit={(event) => {
              event.preventDefault();
              if (emailMatches) void sendCode();
            }}
            noValidate
          >
            <label htmlFor="delete-email" className="form-label small">
              Type your email address to continue
            </label>
            <div className="mb-3">
              <input
                id="delete-email"
                type="email"
                className={`form-control${showEmailMismatch ? " is-invalid" : ""}`}
                style={{ maxWidth: 360 }}
                autoComplete="off"
                spellCheck={false}
                value={typedEmail}
                onChange={(event) => setTypedEmail(event.target.value)}
                onBlur={() => setEmailTouched(true)}
                aria-invalid={showEmailMismatch}
                aria-describedby={showEmailMismatch ? "delete-email-error" : undefined}
              />
              {showEmailMismatch && (
                <div id="delete-email-error" className="invalid-feedback d-block">
                  That doesn't match the email on this account.
                </div>
              )}
            </div>
            <button type="submit" className="btn btn-outline-danger" disabled={busy || !emailMatches}>
              {busy && <span className="spinner-border spinner-border-sm me-2" aria-hidden="true" />}
              Email me a code
            </button>
          </form>
        ) : (
          <form onSubmit={(event) => void submit(event)} noValidate>
            <label htmlFor="delete-code" className="form-label small">
              Enter the 6-digit code we sent to <strong className="text-break">{email}</strong>
            </label>
            <input
              id="delete-code"
              className="form-control mb-3"
              style={{ maxWidth: 200 }}
              inputMode="numeric"
              autoComplete="one-time-code"
              maxLength={6}
              value={code}
              onChange={(event) => setCode(event.target.value.replace(/\D/g, ""))}
            />
            <div className="form-check mb-3">
              <input
                id="delete-confirm"
                className="form-check-input"
                type="checkbox"
                checked={confirmed}
                onChange={(event) => setConfirmed(event.target.checked)}
              />
              <label htmlFor="delete-confirm" className="form-check-label small">
                I understand my subscription and banks are disconnected now, and my account is deleted after 30 days.
              </label>
            </div>
            <div className="d-flex flex-wrap gap-2">
              <button
                type="submit"
                className="btn btn-danger"
                disabled={busy || !confirmed || code.length !== 6}
              >
                {busy && <span className="spinner-border spinner-border-sm me-2" aria-hidden="true" />}
                Delete my account
              </button>
              <button type="button" className="btn btn-link" onClick={() => void sendCode()} disabled={busy}>
                Send a new code
              </button>
            </div>
          </form>
        )}

        {error && (
          <p className="text-danger small mt-2 mb-0" role="alert">
            {error}
          </p>
        )}
      </div>
    </section>
  );
};

export default DeleteAccount;
