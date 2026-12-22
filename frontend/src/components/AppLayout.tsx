import { useCallback, useEffect, useState } from "react";
import { Link, Navigate, NavLink, Outlet, useLocation, useNavigate } from "react-router-dom";
import { ApiError, logoutUser, resendVerification } from "../api/auth";
import { useAuth, useCurrentUser } from "../auth/authContext";
import { startCheckout } from "../api/billing";
import AmbientBackground from "./AmbientBackground";
import BrandLogo from "./BrandLogo";
import BrandName, { USER_GUIDE_URL } from "./BrandName";
import NavIcon, { type NavIconName } from "./NavIcon";
import RestoreAccount from "./RestoreAccount";
import useStripeRedirect from "./useStripeRedirect";
import TrialReminder from "./TrialReminder";
import useIdleSignOut from "./useIdleSignOut";
import { scrollToTop } from "./scrollTop";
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
    ],
  },
  {
    title: "Planning",
    items: [
      { to: "/budgets", label: "Budgets", icon: "budgets" },
      { to: "/goals", label: "Goals", icon: "goals" },
      { to: "/bills", label: "Bills", icon: "bills" },
    ],
  },
  {
    title: "Insights",
    items: [
      { to: "/spending", label: "Spending", icon: "spending" },
      { to: "/insights", label: "Insights", icon: "insights" },
      { to: "/privacy", label: "Privacy", icon: "privacy" },
      { to: "/blog", label: "Blog", icon: "blog" },
    ],
  },
  {
    title: "Admin",
    adminOnly: true,
    items: [
      { to: "/admin/users", label: "Users", icon: "users" },
      { to: "/admin/blog", label: "Blog drafts", icon: "review" },
      { to: "/admin/errors", label: "Errors", icon: "errors" },
    ],
  },
];

/** Where an expired trial is sent: subscribe, see and disconnect banks. */
const UNLOCKED_PATH = "/accounts";

/** Pinned above Log out rather than in a group. Never locked, so billing stays reachable after the trial. */
const SETTINGS_ITEM: NavItem = { to: "/settings", label: "Settings", icon: "settings" };

/** Pages an expired trial can still open. The blog is public anyway, posts included. */
const UNLOCKED_PATHS = new Set([UNLOCKED_PATH, SETTINGS_ITEM.to, "/blog"]);
const isUnlockedPath = (path: string) => UNLOCKED_PATHS.has(path) || path.startsWith("/blog/");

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
  const { pathname, search } = useLocation();
  const [collapsed, setCollapsed] = useState(readCollapsed);
  const [drawerOpen, setDrawerOpen] = useState(false);
  const [resendStatus, setResendStatus] = useState("");
  const me = useCurrentUser();
  const { recheck, signedOut } = useAuth();
  const isAdmin = me.role === "Admin";
  const unverifiedEmail = me.emailVerified ? null : me.email;
  const trialDaysRemaining = me.subscribed ? null : me.trialDaysRemaining;
  const userId = me.id;
  /** ISO purge time while a deletion is pending. The API then answers only /me and restore, so pages are not shown. */
  const deletionScheduledFor = me.deletionScheduledFor;
  /**
   * Whether the trial has ended without a subscription. The API enforces this (402); the layout mirrors it so
   * pages don't load just to fail. Admins have no trial (null days), so they are never locked.
   */
  const locked = !me.subscribed && me.trialDaysRemaining === 0;
  const checkout = useStripeRedirect(startCheckout);

  useIdleSignOut();

  /** Asks the server again, e.g. after subscribing or restoring; every field above follows from the answer. */
  const refreshAccess = useCallback(() => {
    void recheck();
  }, [recheck]);

  useEffect(() => {
    if (!drawerOpen) return;
    const onKey = (event: KeyboardEvent) => {
      if (event.key === "Escape") setDrawerOpen(false);
    };
    window.addEventListener("keydown", onKey);
    return () => window.removeEventListener("keydown", onKey);
  }, [drawerOpen]);

  /** Nav clicks: close the phone drawer, and start at the top even when the page is already open. */
  const closeDrawerAndScroll = () => {
    setDrawerOpen(false);
    scrollToTop();
  };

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
    navigate("/");
    signedOut();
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
          <Link to="/home" className="app-sidebar__brand" onClick={closeDrawerAndScroll}>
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
                        onClick={closeDrawerAndScroll}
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
          {/* A static PDF, not a route: never locked, so help stays reachable after the trial ends. */}
          <a
            href={USER_GUIDE_URL}
            target="_blank"
            rel="noopener noreferrer"
            className="app-sidebar__link"
            onClick={() => setDrawerOpen(false)}
            title={collapsed ? "User guide (opens in a new tab)" : "Opens in a new tab"}
          >
            <NavIcon name="guide" />
            <span className="app-sidebar__label">User guide</span>
          </a>
          <NavLink
            to={SETTINGS_ITEM.to}
            className={({ isActive }) => `app-sidebar__link ${isActive ? "active" : ""}`}
            onClick={closeDrawerAndScroll}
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
          <Link to={SETTINGS_ITEM.to} className="app-topbar__user" onClick={scrollToTop} title={`${me.name} (account settings)`}>
            {me.name}
          </Link>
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
                <Link to="/pricing" state={{ from: pathname + search }} className="alert-link fw-normal">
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

          {deletionScheduledFor ? (
            <RestoreAccount purgeAt={deletionScheduledFor} onRestored={refreshAccess} />
          ) : locked && !isUnlockedPath(pathname) ? (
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
