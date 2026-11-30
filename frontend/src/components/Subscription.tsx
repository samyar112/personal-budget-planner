import { useEffect } from "react";
import { useSearchParams } from "react-router-dom";
import { openBillingPortal, startCheckout } from "../api/billing";
import useStripeRedirect from "./useStripeRedirect";

/** How often, and for how long, to re-check access after Stripe sends the user back. */
const RECHECK_EVERY_MS = 2000;
const RECHECK_TIMES = 10;

/**
 * Shown on Accounts once the trial has ended without a subscription. The API enforces the gate (402); this card
 * only explains it and opens Stripe. After a successful checkout the webhook can land a few seconds after the
 * redirect, so it re-asks the API until access opens.
 */
export const SubscribeCard = ({ onRecheck }: { onRecheck: () => void }) => {
  const checkout = useStripeRedirect(startCheckout);
  const portal = useStripeRedirect(openBillingPortal);
  const [searchParams] = useSearchParams();
  const result = searchParams.get("checkout");

  useEffect(() => {
    if (result !== "success") return;
    let count = 0;
    const timerId = window.setInterval(() => {
      count += 1;
      onRecheck();
      if (count >= RECHECK_TIMES) window.clearInterval(timerId);
    }, RECHECK_EVERY_MS);
    return () => window.clearInterval(timerId);
  }, [result, onRecheck]);

  return (
    <div className="card glass-card dashboard-card mb-4" role="region" aria-label="Subscribe">
      <div className="card-body">
        {result === "success" ? (
          <div className="alert alert-success mb-3" role="status">
            Payment received. Unlocking your account as soon as Stripe confirms it…
          </div>
        ) : result === "cancelled" ? (
          <div className="alert alert-secondary mb-3" role="status">
            Checkout cancelled. You have not been charged.
          </div>
        ) : null}

        <h4 className="mb-1">Your free trial has ended</h4>
        <p className="card-section-sub mb-3">
          Subscribe for <strong>$2.99/month</strong> to unlock your dashboard, transactions, charts, bills, health
          score and AI tips again. Everything you&rsquo;ve added is kept safe while you decide. Cancel any time.
        </p>
        <div className="d-flex flex-wrap align-items-center gap-3">
          <button
            type="button"
            className="btn btn-primary text-nav"
            onClick={() => void checkout.go()}
            disabled={checkout.busy}
          >
            {checkout.busy && <span className="spinner-border spinner-border-sm me-2" aria-hidden="true" />}
            Subscribe for $2.99/month
          </button>
          <button
            type="button"
            className="btn btn-link btn-sm p-0"
            onClick={() => void portal.go()}
            disabled={portal.busy}
          >
            Manage billing
          </button>
        </div>
        <p className="small text-body-secondary mt-2 mb-0">
          You can still see and disconnect your banks below. Test mode: no real card is charged.
        </p>
        {(checkout.error || portal.error) && (
          <p className="text-danger small mt-2 mb-0" role="alert">
            {checkout.error || portal.error}
          </p>
        )}
      </div>
    </div>
  );
};
