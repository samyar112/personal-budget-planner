import { useState } from "react";
import { Link } from "react-router-dom";
import AmbientBackground from "../components/AmbientBackground";
import { BRAND_NAME } from "../components/BrandName";
import AuthDialog from "../components/auth/AuthDialog";
import type { AuthMode } from "../components/auth/AuthCard";
import PublicFooter from "../components/landing/PublicFooter";
import PublicNav from "../components/landing/PublicNav";
import { useAuth } from "../auth/authContext";
import { PLAN_INCLUDED } from "../components/planIncluded";
import "./Landing.css";
import "./Pricing.css";

/**
 * Public pricing page. One plan: a 7-day free trial with no card, then $2.99/month (see backend Trial and
 * SubscriptionGateFilter). Every statement here must stay true to that code.
 */

const PRICE = "$2.99";
const TRIAL_DAYS = 7;

const TIMELINE = [
  { when: "Today", what: "Sign up and get everything. No card needed." },
  { when: `Day ${TRIAL_DAYS}`, what: `Subscribe for ${PRICE}/month to keep going. Your data stays safe either way.` },
];

const REASONS = [
  {
    title: "No ads, ever",
    body: "We earn from subscriptions, not from showing you credit cards, loans or sponsored offers.",
  },
  {
    title: "Your data is never for sale",
    body: "We don't sell or rent your information or share it with advertisers. Your subscription pays for the service, so your data doesn't have to.",
  },
  {
    title: "AI that never learns who you are",
    body: "Tips are built from numbers and categories only, and you see exactly what's sent before anything leaves.",
  },
  {
    title: "One simple price",
    body: "Everything is included. No tiers, no add-ons and no yearly lock-in.",
  },
];

const FAQ = [
  {
    q: "Do I need a card to start the trial?",
    a: `No. Your ${TRIAL_DAYS}-day trial starts when you sign up, with full access. You only enter card details if you decide to subscribe.`,
  },
  {
    q: `What happens after ${TRIAL_DAYS} days?`,
    a: `If you haven't subscribed, the app locks except for your Accounts page, where you can subscribe or disconnect your banks. Everything you've added is kept, so subscribing later picks up right where you left off.`,
  },
  {
    q: "How do I cancel?",
    a: "Any time, from Manage billing in the app. It opens Stripe's billing page, where you can cancel in a couple of clicks and won't be charged again.",
  },
  {
    q: "Is there a yearly plan?",
    a: "Not right now. It's monthly only, so you're never locked into a long commitment.",
  },
  {
    q: "Do you use my data to train AI?",
    a: "No. The AI only ever receives numbers and categories, like monthly averages and spending per category. Your name, email, merchants and account numbers are never sent to it.",
  },
  {
    q: `Is ${BRAND_NAME} financial advice?`,
    a: "No. Tips, scores and charts are general information based on your own transactions. For decisions about your situation, talk to a qualified professional.",
  },
];

const Pricing = () => {
  const [authOpen, setAuthOpen] = useState(false);
  const [authMode, setAuthMode] = useState<AuthMode>("signup");
  // Signed-in readers come from Settings; they subscribe there, so the trial buttons would only open sign-up.
  const { status } = useAuth().state;
  const signedIn = status === "signedIn";

  const openAuth = (mode: AuthMode) => {
    setAuthMode(mode);
    setAuthOpen(true);
  };

  return (
    <div className="landing-page">
      <AmbientBackground />
      <PublicNav onOpenAuth={openAuth} />

      <main>
        <section className="pricing-hero">
          <div className="container text-center">
            <span className="landing-eyebrow mb-2">Pricing</span>
            <h1 className="pricing-hero__title">One plan. Everything included.</h1>
            <p className="text-body-secondary pricing-hero__sub">
              Try {BRAND_NAME} free for {TRIAL_DAYS} days. No card needed to start.
            </p>
          </div>
        </section>

        <section className="container pricing-plan">
          <div className="pricing-card glass-card glass-card--strong">
            <div className="pricing-card__price">
              <span className="pricing-card__amount">{PRICE}</span>
              <span className="pricing-card__per">/ month</span>
            </div>
            <p className="pricing-card__after">after your {TRIAL_DAYS}-day free trial</p>
            {status === "loading" ? null : signedIn ? (
              <Link className="btn btn-primary text-nav w-100" to="/settings">
                Subscribe in Settings
              </Link>
            ) : (
              <button type="button" className="btn btn-primary text-nav w-100" onClick={() => openAuth("signup")}>
                Start free trial
              </button>
            )}
            <p className="pricing-card__small">No card needed · Cancel anytime</p>
            <ul className="pricing-card__list list-unstyled mb-0">
              {PLAN_INCLUDED.map((item) => (
                <li key={item}>{item}</li>
              ))}
            </ul>
          </div>

          <div className="pricing-timeline">
            <h2 className="pricing-section-title">How the trial works</h2>
            <ol className="pricing-timeline__steps list-unstyled mb-0">
              {TIMELINE.map((step) => (
                <li key={step.when}>
                  <span className="pricing-timeline__when">{step.when}</span>
                  <span className="pricing-timeline__what">{step.what}</span>
                </li>
              ))}
            </ol>
          </div>
        </section>

        <section className="container pricing-reasons">
          <h2 className="pricing-section-title text-center">Why we charge</h2>
          <div className="row g-4">
            {REASONS.map((reason) => (
              <div className="col-md-6 col-lg-3" key={reason.title}>
                <h3 className="pricing-reasons__title">{reason.title}</h3>
                <p className="pricing-reasons__body mb-0">{reason.body}</p>
              </div>
            ))}
          </div>
        </section>

        <section className="container pricing-faq" aria-labelledby="pricing-faq-title">
          <h2 id="pricing-faq-title" className="pricing-section-title text-center">
            Questions
          </h2>
          <div className="pricing-faq__list">
            {FAQ.map((item) => (
              <details key={item.q} className="pricing-faq__item">
                <summary>{item.q}</summary>
                <p>{item.a}</p>
              </details>
            ))}
          </div>
        </section>

        {(status === "signedOut" || status === "unreachable") && (
          <section className="container pricing-cta text-center">
            <h2 className="pricing-cta__title">Start your free trial</h2>
            <p className="text-body-secondary mb-4">
              {TRIAL_DAYS} days free, then {PRICE}/month. Cancel anytime.
            </p>
            <button type="button" className="btn btn-primary text-nav px-4" onClick={() => openAuth("signup")}>
              Start free trial
            </button>
          </section>
        )}
      </main>

      <PublicFooter onOpenAuth={openAuth} />

      <AuthDialog open={authOpen} mode={authMode} notice="" onClose={() => setAuthOpen(false)} />
    </div>
  );
};

export default Pricing;
