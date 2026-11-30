import { useEffect, useState } from "react";
import { Link } from "react-router-dom";
import { ApiError, fetchCurrentUser, type MeResult } from "../api/auth";
import { openBillingPortal, startCheckout } from "../api/billing";
import DeleteAccount from "../components/DeleteAccount";
import { PLAN_INCLUDED } from "../components/planIncluded";
import useStripeRedirect from "../components/useStripeRedirect";

type State = { status: "loading" } | { status: "error"; message: string } | { status: "ready"; me: MeResult };

/** What the Subscription card says, from /me. The webhook alone decides `subscribed`. */
const plan = (me: MeResult): { status: string; detail: string } | null => {
  if (me.subscribed) return { status: "Active", detail: "$2.99/month" };
  if (me.trialDaysRemaining === null) return null;
  if (me.trialDaysRemaining === 0) return { status: "Trial ended", detail: "Subscribe to unlock the app again." };
  return {
    status: "Free trial",
    detail: `${me.trialDaysRemaining} ${me.trialDaysRemaining === 1 ? "day" : "days"} left`,
  };
};

/**
 * Who you are and your plan, and the one home for Manage billing. Reachable after the trial ends: /me and the
 * billing calls are exempt from the paywall. Name and email are read-only here; editing needs re-authentication.
 * Admins get no Delete account card: the API refuses it, so the last admin cannot lock everyone out.
 */
const Settings = () => {
  const [state, setState] = useState<State>({ status: "loading" });
  const checkout = useStripeRedirect(startCheckout);
  const portal = useStripeRedirect(openBillingPortal);

  useEffect(() => {
    fetchCurrentUser()
      .then((me) => setState({ status: "ready", me }))
      .catch((err) =>
        setState({
          status: "error",
          message: err instanceof ApiError ? err.message : "Could not load your account. Try again.",
        }),
      );
  }, []);

  if (state.status === "loading") {
    return (
      <div className="text-center py-5" role="status">
        <span className="spinner-border spinner-border-sm me-2" aria-hidden="true" /> Loading…
      </div>
    );
  }

  if (state.status === "error") {
    return (
      <div className="alert alert-danger" role="alert">
        {state.message}
      </div>
    );
  }

  const { me } = state;
  const current = plan(me);
  const action = me.subscribed ? portal : checkout;

  return (
    <>
      <section className="card glass-card dashboard-card mb-4" aria-labelledby="settings-profile">
        <div className="card-body">
          <h4 id="settings-profile" className="mb-3">
            Profile
          </h4>
          <dl className="row mb-0">
            <dt className="col-sm-3 text-body-secondary fw-normal">Name</dt>
            <dd className="col-sm-9 text-break">{me.name}</dd>
            <dt className="col-sm-3 text-body-secondary fw-normal">Email</dt>
            <dd className="col-sm-9 mb-0 text-break">{me.email}</dd>
          </dl>
        </div>
      </section>

      <section className="card glass-card dashboard-card" aria-labelledby="settings-subscription">
        <div className="card-body">
          <h4 id="settings-subscription" className="mb-1">
            Subscription
          </h4>
          {current ? (
            <p className="card-section-sub mb-3">
              <strong className="text-body">{current.status}</strong> · {current.detail}
            </p>
          ) : (
            <p className="card-section-sub mb-0">Admin account · no subscription needed</p>
          )}
          {current && (
            <>
              <button
                type="button"
                className="btn btn-primary text-nav"
                onClick={() => void action.go()}
                disabled={action.busy}
              >
                {action.busy && <span className="spinner-border spinner-border-sm me-2" aria-hidden="true" />}
                {me.subscribed ? "Manage billing" : "Subscribe for $2.99/month"}
              </button>
              <p className="small text-body-secondary mt-2 mb-0">
                {me.subscribed
                  ? "Cancel, change your card or see invoices on Stripe. Cancelling keeps access until the period ends."
                  : "Billed monthly through Stripe. Cancel any time. Test mode: no real card is charged."}
              </p>
              <h5 className="h6 mt-4 mb-2">What&rsquo;s included</h5>
              <ul className="list-unstyled row row-cols-1 row-cols-md-2 g-2 small mb-2">
                {PLAN_INCLUDED.map((item) => (
                  <li key={item} className="col d-flex gap-2">
                    <span aria-hidden="true" className="fw-bold" style={{ color: "var(--accent)" }}>
                      ✓
                    </span>
                    {item}
                  </li>
                ))}
              </ul>
              <Link to="/pricing" state={{ from: "/settings" }} className="small">
                Pricing details and questions
              </Link>
              {action.error && (
                <p className="text-danger small mt-2 mb-0" role="alert">
                  {action.error}
                </p>
              )}
            </>
          )}
        </div>
      </section>

      {me.role !== "Admin" && <DeleteAccount email={me.email} />}
    </>
  );
};

export default Settings;
