import { Link, useLocation } from "react-router-dom";
import BrandName, { USER_GUIDE_URL } from "../BrandName";
import type { AuthMode } from "../auth/AuthCard";
import { useAuth } from "../../auth/authContext";
import SectionLink from "./SectionLink";
import { scrollToTop } from "../scrollTop";

/**
 * Top bar for every public marketing page. A signed-in visitor gets Back to app instead of Log in and the trial.
 * Neither shows until the server has answered, so the buttons don't flicker.
 */
const PublicNav = ({ onOpenAuth }: { onOpenAuth: (mode: AuthMode) => void }) => {
  const { pathname, state } = useLocation();
  const { status } = useAuth().state;
  // Links from inside the app pass the page they came from. Only an in-app path is accepted; a reload or any
  // other entry falls back to the dashboard.
  const from = (state as { from?: unknown } | null)?.from;
  const backTo = typeof from === "string" && from.startsWith("/") && !from.startsWith("//") ? from : "/home";

  return (
    <nav className="navbar navbar-expand-lg glass-panel landing-nav">
      <div className="container-fluid px-4 px-lg-5">
        {/* On the landing page itself the link goes nowhere, so the logo scrolls back to the top instead. */}
        <Link
          className="navbar-brand text-nav"
          to="/"
          onClick={() => window.scrollTo({ top: 0, behavior: pathname === "/" ? "smooth" : "auto" })}
        >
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
          <ul className="navbar-nav ms-auto align-items-lg-center gap-2 gap-lg-3">
            <li className="nav-item">
              <SectionLink id="features" className="nav-link text-nav">
                Features
              </SectionLink>
            </li>
            <li className="nav-item">
              <Link className="nav-link text-nav" to="/pricing" onClick={scrollToTop}>
                Pricing
              </Link>
            </li>
            <li className="nav-item">
              {/* Passes the route state on, so a signed-in reader keeps Back to app pointing where they came from. */}
              <Link className="nav-link text-nav" to="/blog" state={state} onClick={scrollToTop}>
                Blog
              </Link>
            </li>
            <li className="nav-item">
              <a className="nav-link text-nav" href={USER_GUIDE_URL} target="_blank" rel="noopener noreferrer">
                Guide
              </a>
            </li>
            <li className="nav-item">
              <SectionLink id="support" className="nav-link text-nav">
                Support
              </SectionLink>
            </li>
            {status === "loading" ? null : status === "signedIn" ? (
              <li className="nav-item">
                <Link className="btn btn-primary btn-sm text-nav px-3" to={backTo}>
                  Back to app
                </Link>
              </li>
            ) : (
              <>
                <li className="nav-item">
                  <button type="button" className="nav-link text-nav btn btn-link" onClick={() => onOpenAuth("login")}>
                    Log in
                  </button>
                </li>
                <li className="nav-item">
                  <button
                    type="button"
                    className="btn btn-primary btn-sm text-nav px-3"
                    onClick={() => onOpenAuth("signup")}
                  >
                    Start free trial
                  </button>
                </li>
              </>
            )}
          </ul>
        </div>
      </div>
    </nav>
  );
};

export default PublicNav;
