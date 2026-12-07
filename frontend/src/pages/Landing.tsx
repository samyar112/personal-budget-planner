import { useEffect, useState } from "react";
import { Navigate, useLocation, useNavigate } from "react-router-dom";
import { useAuth } from "../auth/authContext";
import { BRAND_NAME } from "../components/BrandName";
import AmbientBackground from "../components/AmbientBackground";
import AuthDialog from "../components/auth/AuthDialog";
import type { AuthMode } from "../components/auth/AuthCard";
import FeatureBlocks from "../components/landing/FeatureBlocks";
import HeroAnimation from "../components/landing/HeroAnimation";
import PublicFooter from "../components/landing/PublicFooter";
import PublicNav from "../components/landing/PublicNav";
import SupportSection from "../components/landing/SupportSection";
import "./Landing.css";

/**
 * Public landing page: hero, feature blocks and footer. Every Log in / Create account
 * button opens AuthDialog, which owns the auth form. A signed-in visitor is sent to /home.
 */
const Landing = () => {
  const location = useLocation();
  const routeState = location.state as { notice?: string; auth?: "login" } | null;
  /** Why the user was sent here, e.g. idle sign-out. Hidden once an error or success message shows. */
  const [notice] = useState<string>(() => routeState?.notice ?? "");

  /** Auth lives in a modal dialog so the hero animation stays on screen behind it. */
  const [authOpen, setAuthOpen] = useState(() => Boolean(routeState?.notice || routeState?.auth));
  const [authMode, setAuthMode] = useState<AuthMode>("login");

  // Route state survives a reload, so clear it once read: the idle notice belongs to the redirect that set it,
  // not to every later visit in this tab.
  const navigate = useNavigate();
  useEffect(() => {
    if (location.state) navigate(location.pathname + location.hash, { replace: true, state: null });
  }, [location.state, location.pathname, location.hash, navigate]);

  // Arriving from another page via "/#section": scroll there once the sections have rendered.
  useEffect(() => {
    if (!location.hash) return;
    document.getElementById(location.hash.slice(1))?.scrollIntoView();
  }, [location.hash]);

  /** Every Log in / Start free trial button on the page. */
  const openAuth = (mode: AuthMode) => {
    setAuthMode(mode);
    setAuthOpen(true);
  };

  // A signed-in visitor wants the app, not the marketing page. Wait for the session check so the landing page
  // does not flash first; replace keeps Back from bouncing between / and /home.
  const { status } = useAuth().state;
  if (status === "loading") {
    return (
      <div className="d-flex min-vh-100 align-items-center justify-content-center text-body-brand">
        Checking session…
      </div>
    );
  }
  if (status === "signedIn") return <Navigate to="/home" replace />;

  return (
    <div className="landing-page">
      <AmbientBackground />

      <PublicNav onOpenAuth={openAuth} />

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
                  Start free trial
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

      <PublicFooter onOpenAuth={openAuth} />
    </div>
  );
};

export default Landing;
