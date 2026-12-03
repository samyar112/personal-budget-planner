import { Link } from "react-router-dom";
import { fetchBudgets } from "../../api/budgets";
import { categoryLabel, formatMoney } from "../../api/transactions";
import { useChartData } from "../charts/chartSupport";

const SHOWN = 4;

/**
 * This month's budgets, the ones closest to their limit first. With none set, it shows what the server
 * suggests from past spending so the empty card still says something useful. Editing stays on Budgets.
 */
const BudgetsCard = ({ reloadKey }: { reloadKey: number }) => {
  const [state, retry] = useChartData(String(reloadKey), fetchBudgets);

  let body;
  if (state.status === "loading") {
    body = <p className="bento-note mt-3">Loading…</p>;
  } else if (state.status === "error") {
    body = (
      <p className="bento-note mt-3" role="alert">
        {state.message}{" "}
        <button type="button" className="btn btn-link btn-sm p-0 text-nav" onClick={retry}>
          Retry
        </button>
      </p>
    );
  } else if (state.data.budgets.length === 0) {
    const suggestions = state.data.suggestions.slice(0, 3);
    body = (
      <>
        <p className="bento-note mt-3">No budgets set for this month.</p>
        {suggestions.length > 0 && (
          <ul className="bento-rows">
            {suggestions.map((suggestion) => (
              <li key={suggestion.category}>
                <span>{categoryLabel(suggestion.category)}</span>
                <span className="bento-note">about {formatMoney(suggestion.averageMonthlySpend)} a month</span>
              </li>
            ))}
          </ul>
        )}
        <Link to="/budgets" className="btn btn-primary btn-sm mt-2">
          Set budgets
        </Link>
      </>
    );
  } else {
    const ranked = [...state.data.budgets]
      .sort((a, b) => b.spent / b.monthlyLimit - a.spent / a.monthlyLimit)
      .slice(0, SHOWN);
    body = (
      <ul className="bento-budgets">
        {ranked.map((budget) => {
          const used = budget.monthlyLimit > 0 ? budget.spent / budget.monthlyLimit : 0;
          return (
            <li key={budget.category}>
              <div className="bento-budgets__head">
                <span>{categoryLabel(budget.category)}</span>
                <span className={used > 1 ? "bento-delta--bad" : undefined}>
                  {formatMoney(budget.spent)} <span className="bento-note">of {formatMoney(budget.monthlyLimit)}</span>
                </span>
              </div>
              <div
                className="health-bar"
                role="meter"
                aria-label={`${categoryLabel(budget.category)} budget used`}
                aria-valuemin={0}
                aria-valuemax={100}
                aria-valuenow={Math.round(Math.min(used, 1) * 100)}
              >
                <span
                  className={`health-bar__fill ${used > 1 ? "is-poor" : used > 0.8 ? "is-fair" : "is-good"}`}
                  style={{ width: `${Math.min(used, 1) * 100}%` }}
                />
              </div>
            </li>
          );
        })}
      </ul>
    );
  }

  return (
    <section className="bento-card" aria-label="Budgets this month">
      <div className="bento-head">
        <h6 className="bento-label">Budgets this month</h6>
        <Link to="/budgets" className="bento-link">
          All budgets →
        </Link>
      </div>
      {body}
    </section>
  );
};

export default BudgetsCard;
