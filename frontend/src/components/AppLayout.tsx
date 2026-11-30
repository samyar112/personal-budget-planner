import { useCallback, useEffect, useState } from "react";
import { Link, Navigate, NavLink, Outlet, useLocation, useNavigate } from "react-router-dom";
import { ApiError, fetchCurrentUser, logoutUser, resendVerification } from "../api/auth";
import { startCheckout } from "../api/billing";
import AmbientBackground from "./AmbientBackground";
import BrandLogo from "./BrandLogo";
import BrandName, { clearAuthSession } from "./BrandName";
import NavIcon, { type NavIconName } from "./NavIcon";
import RestoreAccount from "./RestoreAccount";
import useStripeRedirect from "./useStripeRedirect";
import TrialReminder from "./TrialReminder";
import useIdleSignOut from "./useIdleSignOut";
import "../pages/Home.css";
import "./AppLayout.css";

type NavItem = { to: string; label: string; icon: NavIconName };
type NavGroup = { title: string; items: NavItem[]; adminOnly?: boolean };

const NAV_GROUPS: NavGroup[] = [
  {
    title: "Overview",
    items: [
      { to: "/home", label: "Dashboard", icon: "dashboard" },
      { to: "/accounts", label: "Accounts", icon: "accounts" },
      { to: "/transactions", label: "Transactions", icon: "transactions" },
      { to: "/statements", label: "Statements", icon: "statements" },
    ],
  },
  { title: "Planning", items: [{ to: "/bills", label: "Bills", icon: "bills" }] },
  {
    title: "Insights",
    items: [
      { to: "/spending", label: "Spending", icon: "spending" },
      { to: "/insights", label: "Insights", icon: "insights" },
      { to: "/privacy", label: "Privacy", icon: "privacy" },
    ],
  },
  { title: "Admin", adminOnly: true, items: [{ to: "/admin/users", label: "Users", icon: "users" }] },
];

/** Where an expired trial is sent: subscribe, see and disconnect banks. */
const UNLOCKED_PATH = "/accounts";

/** Pinned above Log out rather than in a group. Never locked, so billing stays reachable after the trial. */
const SETTINGS_ITEM: NavItem = { to: "/settings", label: "Settings", icon: "settings" };

/** Pages an expired trial can still open. */
const UNLOCKED_PATHS = new Set([UNLOCKED_PATH, SETTINGS_ITEM.to]);

/** Passed to pages through the Outlet. */
export type AppAccess = { locked: boolean; refreshAccess: () => void };

const COLLAPSED_KEY = "vaultbudget-sidebar-collapsed";

// A UI preference only; storage can be blocked (private mode), so failures fall back to expanded.
const readCollapsed = () => {
  try {
    return localStorage.getItem(COLLAPSED_KEY) === "true";
  } catch {
    return false;
  }
};

/**
 * Shell for every signed-in page: the sidebar (an icon rail when collapsed on desktop, a drawer on
 * phones), a top bar with the page title, and the verify-email banner. Pages render in the Outlet.
 */
const AppLayout = () => {
  const navigate = useNavigate();
  const { pathname } = useLocation();
  const [collapsed, setCollapsed] = useState(readCollapsed);
  const [drawerOpen, setDrawerOpen] = useState(false);
  const [isAdmin, setIsAdmin] = useState(false);
  const [unverifiedEmail, setUnverifiedEmail] = useState<string | null>(null);
  const [resendStatus, setResendStatus] = useState("");
  const [trialDaysRemaining, setTrialDaysRemaining] = useState<number | null>(null);
  const [userId, setUserId] = useState("");
  /** ISO purge time while a deletion is pending. The API then answers only /me and restore, so pages are not shown. */
  const [deletionScheduledFor, setDeletionScheduledFor] = useState<string | null>(null);
  /**
   * Whether the trial has ended without a subscription. The API enforces this (402); the layout mirrors it so
   * pages don't load just to fail. Unknown until /me answers, so pages wait rather than flash errors.
   */
  const [access, setAccess] = useState<"loading" | "open" | "locked">("loading");
  const checkout = useStripeRedirect(startCheckout);

  useIdleSignOut();

  const refreshAccess = useCallback(() => {
    fetchCurrentUser()
      .then((me) => {
        setUserId(me.id);
        setDeletionScheduledFor(me.deletionScheduledFor);
        setIsAdmin(me.role === "Admin");
        setUnverifiedEmail(me.emailVerified ? null : me.email);
        setTrialDaysRemaining(me.subscribed ? null : me.trialDaysRemaining);
        // Admins have no trial (null days), so they are never locked.
        setAccess(!me.subscribed && me.trialDaysRemaining === 0 ? "locked" : "open");
      })
      .catch(() => {
        setUnverifiedEmail(null);
        // The server still enforces the paywall; don't trap the user behind a failed /me.
        setAccess("open");
      });
  }, []);

  useEffect(() => {
    refreshAccess();
  }, [refreshAccess]);

  const locked = access === "locked";

  useEffect(() => {
    if (!drawerOpen) return;
    const onKey = (event: KeyboardEvent) => {
      if (event.key === "Escape") setDrawerOpen(false);
    };
    window.addEventListener("keydown", onKey);
    return () => window.removeEventListener("keydown", onKey);
  }, [drawerOpen]);

  const toggleCollapsed = () => {
    setCollapsed((current) => {
      try {
        localStorage.setItem(COLLAPSED_KEY, String(!current));
      } catch {
        // Preference just won't persist.
      }
      return !current;
    });
  };

  const handleResend = async () => {
    if (!unverifiedEmail) return;
    setResendStatus("");
    try {
      await resendVerification(unverifiedEmail);
      setResendStatus("Verification email sent. Check your inbox.");
    } catch (err) {
      setResendStatus(err instanceof ApiError ? err.message : "Could not send the email. Try again.");
    }
  };

  const handleLogout = async () => {
    try {
      await logoutUser();
    } catch {
      // Still clear client state if the network call fails.
    }
    clearAuthSession();
    navigate("/");
  };

  const groups = NAV_GROUPS.filter((group) => !group.adminOnly || isAdmin);
  const pageTitle =
    [...NAV_GROUPS.flatMap((group) => group.items), SETTINGS_ITEM].find((item) => pathname.startsWith(item.to))
      ?.label ?? "";

  return (
    <div className={`app-shell ${collapsed ? "app-shell--collapsed" : ""}`}>
      <AmbientBackground />

      <aside
        id="app-sidebar"
        className={`app-sidebar glass-panel ${drawerOpen ? "app-sidebar--open" : ""}`}
        aria-label="Main navigation"
      >
        <div className="app-sidebar__header">
          <Link to="/home" className="app-sidebar__brand" onClick={() => setDrawerOpen(false)}>
            {collapsed ? <BrandLogo size="sm" /> : <BrandName logoSize="sm" tagline />}
          </Link>
          <button
            type="button"
            className="app-sidebar__icon-btn d-none d-lg-inline-flex"
            onClick={toggleCollapsed}
            aria-label={collapsed ? "Expand sidebar" : "Collapse sidebar"}
            aria-expanded={!collapsed}
            title={collapsed ? "Expand sidebar" : "Collapse sidebar"}
          >
            <NavIcon name="collapse" />
          </button>
          <button
            type="button"
            className="app-sidebar__icon-btn d-lg-none"
            onClick={() => setDrawerOpen(false)}
            aria-label="Close menu"
          >
            <NavIcon name="close" />
          </button>
        </div>

        <nav className="app-sidebar__nav">
          {groups.map((group) => (
            <div className="app-sidebar__group" key={group.title}>
              <div className="app-sidebar__group-title">{group.title}</div>
              <ul className="list-unstyled mb-0">
                {group.items.map((item) => {
                  const itemLocked = locked && !UNLOCKED_PATHS.has(item.to);
                  return (
                    <li key={item.to}>
                      {/* Locked tabs stay visible, so people can see what subscribing unlocks; they lead to Accounts. */}
                      <NavLink
                        to={itemLocked ? UNLOCKED_PATH : item.to}
                        className={({ isActive }) =>
                          `app-sidebar__link ${isActive && !itemLocked ? "active" : ""} ${itemLocked ? "is-locked" : ""}`
                        }
                        onClick={() => setDrawerOpen(false)}
                        title={itemLocked ? `${item.label} (subscribe to unlock)` : collapsed ? item.label : undefined}
                        aria-label={itemLocked ? `${item.label}, locked until you subscribe` : undefined}
                      >
                        <NavIcon name={item.icon} />
                        <span className="app-sidebar__label">{item.label}</span>
                        {itemLocked && (
                          <span className="app-sidebar__lock" aria-hidden="true">
                            🔒
                          </span>
                        )}
                      </NavLink>
                    </li>
                  );
                })}
              </ul>
            </div>
          ))}
        </nav>

        <div className="app-sidebar__footer">
          <NavLink
            to={SETTINGS_ITEM.to}
            className={({ isActive }) => `app-sidebar__link ${isActive ? "active" : ""}`}
            onClick={() => setDrawerOpen(false)}
            title={collapsed ? SETTINGS_ITEM.label : undefined}
          >
            <NavIcon name={SETTINGS_ITEM.icon} />
            <span className="app-sidebar__label">{SETTINGS_ITEM.label}</span>
          </NavLink>
          <button
            type="button"
            className="app-sidebar__link w-100"
            onClick={handleLogout}
            title={collapsed ? "Log out" : undefined}
          >
            <NavIcon name="logout" />
            <span className="app-sidebar__label">Log out</span>
          </button>
        </div>
      </aside>

      {drawerOpen && <div className="app-sidebar-backdrop d-lg-none" onClick={() => setDrawerOpen(false)} />}

      <div className="app-main">
        <header className="app-topbar">
          <button
            type="button"
            className="app-sidebar__icon-btn d-lg-none"
            onClick={() => setDrawerOpen(true)}
            aria-label="Open menu"
            aria-controls="app-sidebar"
            aria-expanded={drawerOpen}
          >
            <NavIcon name="menu" />
          </button>
          <h1 className="app-topbar__title">{pageTitle}</h1>
        </header>

        <main className="app-content">
          {!deletionScheduledFor && unverifiedEmail && (
            <div className="alert alert-warning d-flex flex-wrap align-items-center gap-2" role="status">
              <span>
                Verify <strong>{unverifiedEmail}</strong> to unlock your finances. Check your inbox for the link.
              </span>
              <button type="button" className="btn btn-sm btn-outline-dark ms-auto" onClick={handleResend}>
                Resend email
              </button>
              {resendStatus && <span className="w-100 small">{resendStatus}</span>}
            </div>
          )}

          {/* Once locked, the Accounts page explains it; no banner on top of that. */}
          {!deletionScheduledFor && trialDaysRemaining !== null && trialDaysRemaining > 0 && (
            <div className="alert alert-info d-flex flex-wrap align-items-center gap-2" role="status">
              <span>
                {trialDaysRemaining} {trialDaysRemaining === 1 ? "day" : "days"} left in your free trial.{" "}
                <Link to="/pricing" className="alert-link fw-normal">
                  See what&rsquo;s included
                </Link>
              </span>
              <button
                type="button"
                className="btn btn-sm btn-outline-dark ms-auto"
                onClick={() => void checkout.go()}
                disabled={checkout.busy}
              >
                Subscribe for $2.99/month
              </button>
              {checkout.error && (
                <span className="w-100 small text-danger" role="alert">
                  {checkout.error}
                </span>
              )}
            </div>
          )}

          {!deletionScheduledFor && userId && trialDaysRemaining !== null && trialDaysRemaining > 0 && (
            <TrialReminder userId={userId} daysRemaining={trialDaysRemaining} />
          )}

          {access === "loading" ? null : deletionScheduledFor ? (
            <RestoreAccount purgeAt={deletionScheduledFor} onRestored={refreshAccess} />
          ) : locked && !UNLOCKED_PATHS.has(pathname) ? (
            <Navigate to={UNLOCKED_PATH} replace />
          ) : (
            <Outlet context={{ locked, refreshAccess } satisfies AppAccess} />
          )}
        </main>
      </div>
    </div>
  );
};

export default AppLayout;
