import { useEffect, useRef, useState } from "react";
import { startCheckout } from "../api/billing";
import useStripeRedirect from "./useStripeRedirect";

/** Days left at which the reminder appears once: two days out, and the last day. */
const MILESTONES = [2, 1];

const storageKey = (userId: string, days: number) => `vaultbudget-trial-reminder-${userId}-${days}`;

// A convenience only: if storage is blocked the reminder may show again, which is harmless.
const wasDismissed = (key: string) => {
  try {
    return localStorage.getItem(key) === "1";
  } catch {
    return false;
  }
};

const rememberDismissed = (key: string) => {
  try {
    localStorage.setItem(key, "1");
  } catch {
    // Ignore; see above.
  }
};

/**
 * A one-off dialog near the end of the trial. Shown at most once per milestone per user on this device,
 * instead of a recurring pop-up, so it stays worth reading.
 */
const TrialReminder = ({ userId, daysRemaining }: { userId: string; daysRemaining: number }) => {
  const dialogRef = useRef<HTMLDialogElement>(null);
  const key = storageKey(userId, daysRemaining);
  const [due] = useState(() => MILESTONES.includes(daysRemaining) && !wasDismissed(key));
  const checkout = useStripeRedirect(startCheckout);

  useEffect(() => {
    if (due && dialogRef.current && !dialogRef.current.open) dialogRef.current.showModal();
  }, [due]);

  if (!due) return null;

  const lastDay = daysRemaining === 1;

  return (
    <dialog
      ref={dialogRef}
      className="trial-reminder"
      aria-labelledby="trial-reminder-title"
      onClose={() => rememberDismissed(key)}
    >
      <h2 id="trial-reminder-title" className="trial-reminder__title">
        {lastDay ? "Last day of your free trial" : "2 days left in your free trial"}
      </h2>
      <p className="trial-reminder__text">
        After that, your dashboard, transactions, charts, bills and AI tips lock until you subscribe. Everything
        you&rsquo;ve added stays safe.
      </p>
      <div className="trial-reminder__actions">
        <button
          type="button"
          className="btn btn-primary text-nav"
          onClick={() => {
            rememberDismissed(key);
            void checkout.go();
          }}
          disabled={checkout.busy}
        >
          Subscribe for $2.99/month
        </button>
        <button type="button" className="btn btn-link text-nav" onClick={() => dialogRef.current?.close()}>
          Not now
        </button>
      </div>
      {checkout.error && (
        <p className="text-danger small mt-2 mb-0" role="alert">
          {checkout.error}
        </p>
      )}
    </dialog>
  );
};

export default TrialReminder;
