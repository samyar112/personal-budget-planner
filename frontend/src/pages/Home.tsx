import { lazy, Suspense, useEffect, useState } from "react";
import { Link } from "react-router-dom";
import { ApiError } from "../api/auth";
import {
  fetchCoverage,
  fetchSummary,
  formatMoney,
  toDateString,
  type HistoryCoverage,
  type TransactionSummary,
} from "../api/transactions";
import AccountSummaryCards from "../components/AccountSummaryCards";
import AddDataCard from "../components/AddDataCard";
import HealthScoreCard from "../components/HealthScoreCard";

const DashboardCharts = lazy(() => import("../components/DashboardCharts"));

// Rolling, so the cards are not empty on the first of the month.
const WINDOW_DAYS = 30;

type State =
  | { status: "loading" }
  | { status: "error"; message: string }
  | { status: "ready"; summary: TransactionSummary; coverage: HistoryCoverage };

/**
 * Onboarding or analysis, never a page of zeros: with no included data the welcome card is the whole page;
 * otherwise the last 30 days, the trend and category charts, a compact health score and each account.
 */
const Home = () => {
  const [state, setState] = useState<State>({ status: "loading" });
  const [attempt, setAttempt] = useState(0);
  const [range] = useState(() => {
    const today = new Date();
    const from = new Date(today.getFullYear(), today.getMonth(), today.getDate() - (WINDOW_DAYS - 1));
    return { from: toDateString(from), to: toDateString(today) };
  });

  useEffect(() => {
    let cancelled = false;

    const load = async () => {
      setState({ status: "loading" });
      try {
        const [summary, coverage] = await Promise.all([fetchSummary(range), fetchCoverage()]);
        if (!cancelled) setState({ status: "ready", summary, coverage });
      } catch (err) {
        if (!cancelled) {
          setState({
            status: "error",
            message: err instanceof ApiError ? err.message : "Could not load your dashboard. Try again.",
          });
        }
      }
    };

    void load();
    return () => {
      cancelled = true;
    };
  }, [attempt, range]);

  const reload = () => setAttempt((current) => current + 1);

  if (state.status === "loading") {
    return (
      <div className="text-center py-5" role="status">
        <span className="spinner-border spinner-border-sm me-2" aria-hidden="true" /> Loading…
      </div>
    );
  }

  if (state.status === "error") {
    return (
      <div className="alert alert-warning d-flex align-items-center gap-2" role="alert">
        <span>{state.message}</span>
        <button type="button" className="btn btn-sm btn-outline-dark ms-auto" onClick={reload}>
          Try again
        </button>
      </div>
    );
  }

  const { summary, coverage } = state;
  const hasData =
    coverage.covered.length > 0 || summary.income !== 0 || summary.expenses !== 0 || summary.netCashFlow !== 0;

  if (!hasData) {
    return <AddDataCard coverage={coverage} onLinked={reload} />;
  }

  return (
    <>
      <AddDataCard coverage={coverage} onLinked={reload} />

      <div className="row g-4 mb-4">
        {(
          [
            ["income", "Income", summary.income],
            ["expense", "Expenses", summary.expenses],
            ["savings", "Net cash flow", summary.netCashFlow],
          ] as const
        ).map(([className, label, value]) => (
          <div className="col-md-4" key={className}>
            <div className={`summary-card ${className}`}>
              <h6>
                {label} <span className="summary-card__window">· last {WINDOW_DAYS} days</span>
              </h6>
              <h3>{formatMoney(value)}</h3>
            </div>
          </div>
        ))}
      </div>

      <Suspense
        fallback={
          <div className="text-center py-5" role="status">
            <span className="spinner-border spinner-border-sm me-2" aria-hidden="true" /> Loading charts…
          </div>
        }
      >
        <DashboardCharts range={range} />
      </Suspense>

      <HealthScoreCard reloadKey={attempt} compact />

      <AccountSummaryCards accounts={summary.accounts} reloadKey={attempt} />

      <Link className="btn btn-secondary btn-sm text-nav" to="/transactions">
        View transactions →
      </Link>
    </>
  );
};

export default Home;
