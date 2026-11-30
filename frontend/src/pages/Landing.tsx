import { useState } from "react";
import { Link, useLocation } from "react-router-dom";
import BrandName, { BRAND_NAME } from "../components/BrandName";
import AmbientBackground from "../components/AmbientBackground";
import AuthDialog from "../components/auth/AuthDialog";
import type { AuthMode } from "../components/auth/AuthCard";
import FeatureBlocks from "../components/landing/FeatureBlocks";
import HeroAnimation from "../components/landing/HeroAnimation";
import SupportSection from "../components/landing/SupportSection";
import "./Landing.css";

/**
 * Public landing page: hero, feature blocks and footer. Every Log in / Create account
 * button opens AuthDialog, which owns the auth form.
 */
const Landing = () => {
  const location = useLocation();
  const routeState = location.state as { notice?: string; auth?: "login" } | null;
  /** Why the user was sent here, e.g. idle sign-out. Hidden once an error or success message shows. */
  const [notice] = useState<string>(() => routeState?.notice ?? "");

  /** Auth lives in a modal dialog so the hero animation stays on screen behind it. */
  const [authOpen, setAuthOpen] = useState(() => Boolean(routeState?.notice || routeState?.auth));
  const [authMode, setAuthMode] = useState<AuthMode>("login");

  /** Every Log in / Create account button on the page. */
  const openAuth = (mode: AuthMode) => {
    setAuthMode(mode);
    setAuthOpen(true);
  };

  return (
    <div className="landing-page">
      <AmbientBackground />

      <nav className="navbar navbar-expand-lg glass-panel landing-nav">
        <div className="container-fluid px-4 px-lg-5">
          <Link className="navbar-brand text-nav" to="/">
            <BrandName logoSize="sm" tagline />
          </Link>

          <button
            className="navbar-toggler"
            type="button"
            data-bs-toggle="collapse"
            data-bs-target="#landingNav"
            aria-controls="landingNav"
            aria-expanded="false"
            aria-label="Toggle navigation"
          >
            <span className="navbar-toggler-icon" />
          </button>

          <div className="collapse navbar-collapse" id="landingNav">
            {/* Only links a signed-out visitor can reach. In-app routes bounce them back to "/". */}
            <ul className="navbar-nav ms-auto align-items-lg-center gap-2 gap-lg-3">
              <li className="nav-item">
                <a className="nav-link text-nav" href="#features">
                  Features
                </a>
              </li>
              <li className="nav-item">
                <a className="nav-link text-nav" href="#support">
                  Support
                </a>
              </li>
              <li className="nav-item">
                <button
                  type="button"
                  className="nav-link text-nav btn btn-link"
                  onClick={() => openAuth("login")}
                >
                  Log in
                </button>
              </li>
              <li className="nav-item">
                <button
                  type="button"
                  className="btn btn-primary btn-sm text-nav px-3"
                  onClick={() => openAuth("signup")}
                >
                  Create free account
                </button>
              </li>
            </ul>
          </div>
        </div>
      </nav>

      <section className="landing-hero">
        <div className="container">
          <div className="row align-items-start g-5 py-5 py-lg-0">
            <div className="col-lg-6 landing-hero__copy">
              <span className="landing-eyebrow mb-3">Private AI budgeting</span>

              <h1 className="text-headline mb-3">
                Your money, <br />
                <span className="text-primary">finally clear.</span>
              </h1>

              <p className="text-body-brand text-body-secondary mb-4 landing-subhead">
                Connect your bank or upload a PDF statement. {BRAND_NAME} sorts every
                transaction into one ledger, then turns it into charts, a health score and
                plain-language advice. Your name, merchants and account numbers never reach
                the AI.
              </p>

              <div className="d-flex flex-wrap gap-2 mb-4">
                <button
                  type="button"
                  className="btn btn-primary text-nav px-4"
                  onClick={() => openAuth("signup")}
                >
                  Create free account
                </button>
                <button
                  type="button"
                  className="btn btn-outline-secondary landing-hero__secondary text-nav px-4"
                  onClick={() => openAuth("login")}
                >
                  Log in
                </button>
              </div>

              <ul className="landing-facts list-unstyled mb-0">
                <li>Bank sync through Plaid</li>
                <li>PDF statement upload</li>
                <li>Only numbers and categories go to the AI</li>
              </ul>
            </div>

            <div className="col-lg-6">
              <HeroAnimation />

              <AuthDialog
                open={authOpen}
                mode={authMode}
                notice={notice}
                onClose={() => setAuthOpen(false)}
              />
            </div>
          </div>
        </div>
      </section>

      <FeatureBlocks />

      <SupportSection />

      <footer className="landing-footer glass-panel glass-panel--footer">
        <div className="container py-5">
          <div className="row g-4 mb-4">
            <div className="col-md-4">
              <BrandName logoSize="md" tagline />
            </div>

            <div className="col-6 col-md-4">
              <h6 className="text-label landing-footer__heading mb-3">Product</h6>
              <ul className="list-unstyled landing-footer__links mb-0">
                <li><a href="#spending">Spending</a></li>
                <li><a href="#bills">Bills</a></li>
                <li><a href="#health-score">Health score</a></li>
                <li><a href="#ai-tips">AI tips</a></li>
              </ul>
            </div>

            <div className="col-6 col-md-4">
              <h6 className="text-label landing-footer__heading mb-3">Account</h6>
              <ul className="list-unstyled landing-footer__links mb-0">
                <li>
                  <button type="button" onClick={() => openAuth("signup")}>
                    Create free account
                  </button>
                </li>
                <li>
                  <button type="button" onClick={() => openAuth("login")}>
                    Log in
                  </button>
                </li>
                <li><Link to="/forgot-password">Forgot password</Link></li>
                <li><a href="#support">Contact support</a></li>
                <li><Link to="/privacy-policy">Privacy policy</Link></li>
              </ul>
            </div>
          </div>

          <hr className="landing-footer__hr" />

          <p className="landing-footer__disclaimer small">
            {BRAND_NAME} is a personal finance app, not a financial advisor, broker or bank. Tips, scores
            and charts are general information based on your own transactions, not financial,
            investment, tax or legal advice. For decisions about your situation, talk to a qualified
            professional. Bank connections are provided by Plaid; {BRAND_NAME} never holds or moves
            your money.
          </p>

          <p className="text-center landing-footer__copy small mb-0">
            © {new Date().getFullYear()} {BRAND_NAME}. All rights reserved.
          </p>
        </div>
      </footer>
    </div>
  );
};

export default Landing;
