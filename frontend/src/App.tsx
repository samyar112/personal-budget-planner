import { Fragment, lazy, Suspense, type ReactNode } from "react";
import { BrowserRouter, Navigate, Outlet, Route, Routes } from "react-router-dom";
import { Analytics } from "@vercel/analytics/react";
import { useAuth } from "./auth/authContext";
import Landing from "./pages/Landing";
import Home from "./pages/Home";
import VerifyEmail from "./pages/VerifyEmail";
import ForgotPassword from "./pages/ForgotPassword";
import ResetPassword from "./pages/ResetPassword";
import AdminErrors from "./pages/AdminErrors";
import AdminUsers from "./pages/AdminUsers";
import Accounts from "./pages/Accounts";
import Transactions from "./pages/Transactions";
import Bills from "./pages/Bills";
import Budgets from "./pages/Budgets";
import Goals from "./pages/Goals";
import Insights from "./pages/Insights";
import Privacy from "./pages/Privacy";
import Pricing from "./pages/Pricing";
import PrivacyPolicy from "./pages/PrivacyPolicy";
import Version from "./pages/Version";
import Settings from "./pages/Settings";
import AppLayout from "./components/AppLayout";
import ErrorBoundary from "./components/ErrorBoundary";
import ScrollToTop from "./components/ScrollToTop";
import PublicShell from "./components/landing/PublicShell";
import { publicPageView } from "./components/publicPageView";

// Recharts is most of the bundle and only this page uses it, so it loads when the page is opened.
const Spending = lazy(() => import("./pages/Spending"));
// The blog pages carry the Markdown renderer and sanitiser, so they load only when opened.
const Blog = lazy(() => import("./pages/Blog"));
const BlogPost = lazy(() => import("./pages/BlogPost"));
const AdminBlog = lazy(() => import("./pages/AdminBlog"));

const pageFallback = (
  <div className="text-center py-5" role="status">
    <span className="spinner-border spinner-border-sm me-2" aria-hidden="true" /> Loading…
  </div>
);

/**
 * Allows /home only when /api/auth/me succeeds (HttpOnly cookie), as held by AuthProvider. No client-side flag can
 * grant access. With `adminOnly`, also requires the Admin role. This only decides what to show: the API enforces
 * access itself. An unreachable server is not "signed out": it gets a retry screen. Keyed on the user id, so a
 * different account signing in from another tab remounts the app instead of showing the old account's data.
 */
const RequireAuth = ({ children, adminOnly = false }: { children: ReactNode; adminOnly?: boolean }) => {
  const { state, recheck } = useAuth();

  if (state.status === "unreachable") {
    return (
      <div className="d-flex min-vh-100 align-items-center justify-content-center p-3">
        <div className="glass-panel p-4 text-center" role="alert" style={{ maxWidth: 420 }}>
          <p className="mb-3">{state.message}</p>
          <button type="button" className="btn btn-primary" onClick={() => void recheck()}>
            Try again
          </button>
        </div>
      </div>
    );
  }

  if (state.status === "loading") {
    return (
      <div className="d-flex min-vh-100 align-items-center justify-content-center text-body-brand">
        Checking session…
      </div>
    );
  }

  if (state.status === "signedOut") {
    return <Navigate to="/" replace />;
  }

  if (adminOnly && state.me.role !== "Admin") {
    return <Navigate to="/home" replace />;
  }

  return <Fragment key={state.me.id}>{children}</Fragment>;
};

/**
 * The blog is public, so this never redirects: a signed-in reader gets it inside the app sidebar, anyone else
 * the public header and footer. One URL either way, so a shared link works for both. Waits for the session
 * check so a signed-in reader doesn't see the public shell flash first.
 */
const BlogLayout = () => {
  const { state } = useAuth();

  if (state.status === "loading") return pageFallback;

  if (state.status === "signedIn") {
    return (
      <Fragment key={state.me.id}>
        <AppLayout />
      </Fragment>
    );
  }

  return (
    <PublicShell>
      <Outlet />
    </PublicShell>
  );
};

const App = () => {
  return (
    <ErrorBoundary>
      <BrowserRouter>
        <ScrollToTop />
        <Routes>
          <Route path="/" element={<Landing />} />
          {/* Every signed-in page shares the sidebar layout; RequireAuth runs once for all of them. */}
          <Route
            element={
              <RequireAuth>
                <AppLayout />
              </RequireAuth>
            }
          >
            <Route path="/home" element={<Home />} />
            <Route path="/accounts" element={<Accounts />} />
            <Route path="/transactions" element={<Transactions />} />
            {/* Statements moved into Accounts; keep old links working. */}
            <Route path="/statements" element={<Navigate to="/accounts" replace />} />
            <Route path="/bills" element={<Bills />} />
            <Route path="/budgets" element={<Budgets />} />
            <Route path="/goals" element={<Goals />} />
            <Route
              path="/spending"
              element={
                <Suspense
                  fallback={
                    <div className="text-center py-5" role="status">
                      <span className="spinner-border spinner-border-sm me-2" aria-hidden="true" /> Loading…
                    </div>
                  }
                >
                  <Spending />
                </Suspense>
              }
            />
            <Route path="/insights" element={<Insights />} />
            <Route path="/privacy" element={<Privacy />} />
            <Route path="/settings" element={<Settings />} />
            <Route
              path="/admin/users"
              element={
                <RequireAuth adminOnly>
                  <AdminUsers />
                </RequireAuth>
              }
            />
            <Route
              path="/admin/errors"
              element={
                <RequireAuth adminOnly>
                  <AdminErrors />
                </RequireAuth>
              }
            />
            <Route
              path="/admin/blog"
              element={
                <RequireAuth adminOnly>
                  <Suspense fallback={pageFallback}>
                    <AdminBlog />
                  </Suspense>
                </RequireAuth>
              }
            />
          </Route>
          <Route path="/pricing" element={<Pricing />} />
          <Route element={<BlogLayout />}>
            <Route path="/blog" element={<Suspense fallback={pageFallback}><Blog /></Suspense>} />
            <Route path="/blog/:slug" element={<Suspense fallback={pageFallback}><BlogPost /></Suspense>} />
          </Route>
          <Route path="/privacy-policy" element={<PrivacyPolicy />} />
          <Route path="/version" element={<Version />} />
          <Route path="/verify-email" element={<VerifyEmail />} />
          <Route path="/forgot-password" element={<ForgotPassword />} />
          <Route path="/reset-password" element={<ResetPassword />} />
          <Route path="*" element={<Navigate to="/" replace />} />
        </Routes>
      </BrowserRouter>
      {/* Counts visits to public pages. Production only: in dev it would load a debug script from Vercel. */}
      {import.meta.env.PROD && <Analytics beforeSend={publicPageView} />}
    </ErrorBoundary>
  );
};

export default App;
