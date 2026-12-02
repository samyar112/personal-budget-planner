import { Link } from "react-router-dom";
import BrandName, { BRAND_NAME } from "../BrandName";
import type { AuthMode } from "../auth/AuthCard";
import SectionLink from "./SectionLink";
import { useAuth } from "../../auth/authContext";

/**
 * Footer for every public marketing page: links, the not-financial-advice disclaimer and copyright. The trial and
 * Log in links show only once the server says this browser is signed out.
 */
const PublicFooter = ({ onOpenAuth }: { onOpenAuth: (mode: AuthMode) => void }) => {
  const { status } = useAuth().state;
  const showSignIn = status === "signedOut" || status === "unreachable";

  return (
    <footer className="landing-footer glass-panel glass-panel--footer">
      <div className="container py-5">
        <div className="row g-4 mb-4">
          <div className="col-md-4">
            <BrandName logoSize="md" tagline />
          </div>

          <div className="col-6 col-md-4">
            <h6 className="text-label landing-footer__heading mb-3">Product</h6>
            <ul className="list-unstyled landing-footer__links mb-0">
              <li><Link to="/pricing">Pricing</Link></li>
              <li><Link to="/blog">Blog</Link></li>
              <li><SectionLink id="spending">Spending</SectionLink></li>
              <li><SectionLink id="bills">Bills</SectionLink></li>
              <li><SectionLink id="health-score">Health score</SectionLink></li>
              <li><SectionLink id="ai-tips">AI tips</SectionLink></li>
            </ul>
          </div>

          <div className="col-6 col-md-4">
            <h6 className="text-label landing-footer__heading mb-3">Account</h6>
            <ul className="list-unstyled landing-footer__links mb-0">
              {showSignIn && (
                <>
                  <li>
                    <button type="button" onClick={() => onOpenAuth("signup")}>
                      Start free trial
                    </button>
                  </li>
                  <li>
                    <button type="button" onClick={() => onOpenAuth("login")}>
                      Log in
                    </button>
                  </li>
                </>
              )}
              <li><Link to="/forgot-password">Forgot password</Link></li>
              <li><SectionLink id="support">Contact support</SectionLink></li>
              <li><Link to="/privacy-policy">Privacy policy</Link></li>
            </ul>
          </div>
        </div>

        <hr className="landing-footer__hr" />

        <p className="landing-footer__disclaimer small">
          {BRAND_NAME} is a personal finance app, not a financial advisor, broker or bank. Tips, scores and charts are
          general information based on your own transactions, not financial, investment, tax or legal advice. For
          decisions about your situation, talk to a qualified professional. Bank connections are provided by Plaid;{" "}
          {BRAND_NAME} never holds or moves your money.
        </p>

        <p className="text-center landing-footer__copy small mb-0">
          © {new Date().getFullYear()} {BRAND_NAME}. All rights reserved.
        </p>
      </div>
    </footer>
  );
};

export default PublicFooter;
