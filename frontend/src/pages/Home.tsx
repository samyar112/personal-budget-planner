import { lazy, Suspense, useEffect, useState } from "react";
import { ApiError } from "../api/auth";
import {
  fetchCoverage,
  fetchSummary,
  toDateString,
  type HistoryCoverage,
  type TransactionSummary,
} from "../api/transactions";
import AddDataCard from "../components/AddDataCard";
import BudgetsCard from "../components/dashboard/BudgetsCard";
import CashOnHandCard from "../components/dashboard/CashOnHandCard";
import RecentTransactionsCard from "../components/dashboard/RecentTransactionsCard";
import StatCard from "../components/dashboard/StatCard";
import TopMerchantsCard from "../components/dashboard/TopMerchantsCard";
import UpcomingBillsCard from "../components/dashboard/UpcomingBillsCard";
import HealthScoreCard from "../components/HealthScoreCard";

const MonthBarChart = lazy(() => import("../components/dashboard/MonthBarChart"));
const CategoryDonut = lazy(() => import("../components/dashboard/CategoryDonut"));

const chartFallback = (
  <div className="text-center py-5" role="status">
    <span className="spinner-border spinner-border-sm me-2" aria-hidden="true" /> Loading chart…
  </div>
);

// Rolling, so the cards are not empty on the first of the month.
const WINDOW_DAYS = 30;

type State =
  | { status: "loading" }
  | { status: "error"; message: string }
  | { status: "ready"; summary: TransactionSummary; previous: TransactionSummary; coverage: HistoryCoverage };

/** `count` calendar days ending `endDaysAgo` days before today, as an inclusive yyyy-MM-dd range. */
function daysRange(endDaysAgo: number, count: number) {
  const today = new Date();
  const day = (offset: number) => new Date(today.getFullYear(), today.getMonth(), today.getDate() - offset);
  return { from: toDateString(day(endDaysAgo + count - 1)), to: toDateString(day(endDaysAgo)) };
}

/**
 * Onboarding or analysis, never a page of zeros: with no included data the welcome card is the whole page.
 * Otherwise a bento grid: cash on hand with quick actions, the last 30 days against the 30 before, six months
 * of cash flow, the health score and the next bills; then where the money went, budgets, the newest rows and
 * top merchants. Each card is a summary that links to its full page.
 */
const Home = () => {
  const [state, setState] = useState<State>({ status: "loading" });
  const [attempt, setAttempt] = useState(0);
  const [ranges] = useState(() => ({ current: daysRange(0, WINDOW_DAYS), previous: daysRange(WINDOW_DAYS, WINDOW_DAYS) }));

  useEffect(() => {
    let cancelled = false;

    const load = async () => {
      setState({ status: "loading" });
      try {
        const [summary, previous, coverage] = await Promise.all([
          fetchSummary(ranges.current),
          fetchSummary(ranges.previous),
          fetchCoverage(),
        ]);
        if (!cancelled) setState({ status: "ready", summary, previous, coverage });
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
  }, [attempt, ranges]);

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

  const { summary, previous, coverage } = state;
  const hasData =
    coverage.covered.length > 0 || summary.income !== 0 || summary.expenses !== 0 || summary.netCashFlow !== 0;

  if (!hasData) {
    return <AddDataCard coverage={coverage} onLinked={reload} />;
  }

  return (
    <>
      <AddDataCard coverage={coverage} onLinked={reload} />

      <div className="bento-grid">
        <div className="bento-grid__cash">
          <CashOnHandCard reloadKey={attempt} />
        </div>
        <div className="bento-grid__stats">
          <StatCard kind="income" current={summary.income} previous={previous.income} days={WINDOW_DAYS} />
          <StatCard kind="expenses" current={summary.expenses} previous={previous.expenses} days={WINDOW_DAYS} />
          <StatCard kind="net" current={summary.netCashFlow} previous={previous.netCashFlow} days={WINDOW_DAYS} />
        </div>
        <div className="bento-grid__chart">
          <Suspense fallback={chartFallback}>
            <MonthBarChart reloadKey={attempt} />
          </Suspense>
        </div>
        <div className="bento-grid__health">
          <HealthScoreCard reloadKey={attempt} compact />
        </div>
        <div className="bento-grid__bills">
          <UpcomingBillsCard reloadKey={attempt} />
        </div>
        <div className="bento-grid__wide">
          <Suspense fallback={chartFallback}>
            <CategoryDonut filter={ranges.current} reloadKey={attempt} />
          </Suspense>
        </div>
        <div className="bento-grid__side">
          <BudgetsCard reloadKey={attempt} />
        </div>
        <div className="bento-grid__wide">
          <RecentTransactionsCard reloadKey={attempt} />
        </div>
        <div className="bento-grid__side">
          <TopMerchantsCard filter={ranges.current} reloadKey={attempt} />
        </div>
      </div>
    </>
  );
};

export default Home;
