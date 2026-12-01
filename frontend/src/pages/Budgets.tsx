import { useEffect, useState, type FormEvent } from "react";
import { ApiError } from "../api/auth";
import { BUDGET_CATEGORIES, deleteBudget, fetchBudgets, saveBudget, type Budget, type BudgetList } from "../api/budgets";
import { categoryLabel, formatMoney } from "../api/transactions";
import "./Budgets.css";

type State = { status: "loading" } | { status: "ready"; list: BudgetList } | { status: "error"; message: string };

function errorText(err: unknown, fallback: string): string {
  return err instanceof ApiError ? err.message : fallback;
}

function monthName(year: number, month: number): string {
  return new Date(year, month - 1, 1).toLocaleDateString("en-US", { month: "long", year: "numeric" });
}

/** "$49.75 left" or "$50.00 over", as plain text: no coloured pill. */
const Standing = ({ budget }: { budget: Budget }) =>
  budget.remaining < 0 ? (
    <strong className="budget-over">{formatMoney(-budget.remaining)} over</strong>
  ) : (
    <span>{formatMoney(budget.remaining)} left</span>
  );

const BudgetRow = ({ budget, onChanged }: { budget: Budget; onChanged: () => void }) => {
  const [editing, setEditing] = useState(false);
  const [limit, setLimit] = useState(String(budget.monthlyLimit));
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const percent = budget.monthlyLimit > 0 ? Math.round((budget.spent / budget.monthlyLimit) * 100) : 0;
  const label = categoryLabel(budget.category);

  const save = async (event: FormEvent) => {
    event.preventDefault();
    setBusy(true);
    setError(null);
    try {
      await saveBudget(budget.category, Number(limit));
      setEditing(false);
      onChanged();
    } catch (err) {
      setError(errorText(err, "Could not save the budget. Try again."));
    } finally {
      setBusy(false);
    }
  };

  const remove = async () => {
    setBusy(true);
    setError(null);
    try {
      await deleteBudget(budget.category);
      onChanged();
    } catch (err) {
      setError(errorText(err, "Could not remove the budget. Try again."));
      setBusy(false);
    }
  };

  return (
    <li className="budget-item">
      <div className="budget-item__top">
        <span className="budget-item__name">{label}</span>
        <span className="budget-item__figures">
          {formatMoney(budget.spent)} of {formatMoney(budget.monthlyLimit)} · <Standing budget={budget} />
        </span>
      </div>
      <div
        className="budget-bar"
        role="progressbar"
        aria-label={`${label}: ${percent}% of budget used`}
        aria-valuenow={percent}
        aria-valuemin={0}
        aria-valuemax={100}
      >
        <div
          className={`budget-bar__fill${budget.remaining < 0 ? " budget-bar__fill--over" : ""}`}
          style={{ width: `${Math.min(Math.max(percent, 0), 100)}%` }}
        />
      </div>

      {editing ? (
        <form className="budget-item__edit" onSubmit={save}>
          <label className="visually-hidden" htmlFor={`limit-${budget.category}`}>
            Monthly limit for {label}
          </label>
          <div className="input-group input-group-sm budget-amount">
            <span className="input-group-text">$</span>
            <input
              id={`limit-${budget.category}`}
              type="number"
              min="1"
              step="0.01"
              className="form-control"
              value={limit}
              onChange={(e) => setLimit(e.target.value)}
              disabled={busy}
              required
            />
          </div>
          <button type="submit" className="btn btn-sm btn-primary" disabled={busy}>
            Save
          </button>
          <button
            type="button"
            className="btn btn-sm btn-outline-dark"
            disabled={busy}
            onClick={() => {
              setEditing(false);
              setLimit(String(budget.monthlyLimit));
            }}
          >
            Cancel
          </button>
        </form>
      ) : (
        <div className="budget-item__actions">
          <span className="budget-item__percent">{percent}% used</span>
          <button type="button" className="btn btn-sm btn-link" disabled={busy} onClick={() => setEditing(true)}>
            Edit
          </button>
          <button type="button" className="btn btn-sm btn-link text-danger" disabled={busy} onClick={() => void remove()}>
            Remove
          </button>
        </div>
      )}
      {error && (
        <div className="small text-danger mt-1" role="alert">
          {error}
        </div>
      )}
    </li>
  );
};

const AddBudget = ({ list, onChanged }: { list: BudgetList; onChanged: () => void }) => {
  const taken = new Set(list.budgets.map((budget) => budget.category));
  const open = BUDGET_CATEGORIES.filter((code) => !taken.has(code));
  const suggestionFor = (code: string) =>
    list.suggestions.find((suggestion) => suggestion.category === code)?.averageMonthlySpend;

  const [category, setCategory] = useState("");
  const [limit, setLimit] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  if (open.length === 0) {
    return null;
  }

  const choose = (code: string) => {
    setCategory(code);
    const suggested = suggestionFor(code);
    setLimit(suggested ? String(suggested) : "");
  };

  const add = async (event: FormEvent) => {
    event.preventDefault();
    setBusy(true);
    setError(null);
    try {
      await saveBudget(category, Number(limit));
      setCategory("");
      setLimit("");
      onChanged();
    } catch (err) {
      setError(errorText(err, "Could not save the budget. Try again."));
    } finally {
      setBusy(false);
    }
  };

  const suggested = category ? suggestionFor(category) : undefined;

  return (
    <form className="budget-add" onSubmit={add}>
      <h5 className="mb-2">Add a budget</h5>
      <div className="budget-add__fields">
        <label className="visually-hidden" htmlFor="budget-category">
          Category
        </label>
        <select
          id="budget-category"
          className="form-select form-select-sm"
          value={category}
          onChange={(e) => choose(e.target.value)}
          disabled={busy}
          required
        >
          <option value="">Choose a category</option>
          {open.map((code) => (
            <option key={code} value={code}>
              {categoryLabel(code)}
            </option>
          ))}
        </select>
        <label className="visually-hidden" htmlFor="budget-limit">
          Monthly limit
        </label>
        <div className="input-group input-group-sm budget-amount">
          <span className="input-group-text">$</span>
          <input
            id="budget-limit"
            type="number"
            min="1"
            step="0.01"
            className="form-control"
            placeholder="Monthly limit"
            value={limit}
            onChange={(e) => setLimit(e.target.value)}
            disabled={busy}
            required
          />
        </div>
        <button type="submit" className="btn btn-sm btn-primary" disabled={busy || !category}>
          Add
        </button>
      </div>
      {category && (
        <p className="card-section-sub mt-2 mb-0">
          {suggested
            ? `You spent about ${formatMoney(suggested)} a month on this over the last 3 months.`
            : "No spending in this category over the last 3 months."}
        </p>
      )}
      {error && (
        <div className="small text-danger mt-1" role="alert">
          {error}
        </div>
      )}
    </form>
  );
};

/**
 * Monthly limits per category, checked against this calendar month's spending. Spent comes from the ledger on
 * every load, by the same rules as the Spending page, so the two always agree.
 */
const Budgets = () => {
  const [state, setState] = useState<State>({ status: "loading" });
  const [attempt, setAttempt] = useState(0);

  useEffect(() => {
    let cancelled = false;

    const load = async () => {
      try {
        const list = await fetchBudgets();
        if (!cancelled) setState({ status: "ready", list });
      } catch (err) {
        if (!cancelled) {
          setState({ status: "error", message: errorText(err, "Could not load your budgets. Try again.") });
        }
      }
    };

    void load();
    return () => {
      cancelled = true;
    };
  }, [attempt]);

  const reload = () => setAttempt((n) => n + 1);

  const totals =
    state.status === "ready"
      ? state.list.budgets.reduce(
          (sum, budget) => ({ spent: sum.spent + budget.spent, limit: sum.limit + budget.monthlyLimit }),
          { spent: 0, limit: 0 },
        )
      : null;
  const overCount = state.status === "ready" ? state.list.budgets.filter((budget) => budget.remaining < 0).length : 0;

  return (
    <div className="card glass-card dashboard-card">
      <div className="card-body">
        <h4 className="mb-0">Budgets</h4>
        <p className="card-section-sub mb-0">
          {state.status === "ready" ? monthName(state.list.year, state.list.month) : "This month"}
          {totals && totals.limit > 0 && (
            <>
              {" "}
              · {formatMoney(totals.spent)} of {formatMoney(totals.limit)} budgeted
              {overCount > 0 && (
                <>
                  {" "}
                  · <strong className="budget-over">{overCount} over</strong>
                </>
              )}
            </>
          )}
        </p>

        {state.status === "loading" && (
          <div className="bills-state" role="status">
            <span className="spinner-border spinner-border-sm me-2" aria-hidden="true" /> Loading…
          </div>
        )}

        {state.status === "error" && (
          <div className="bills-state" role="alert">
            {state.message}
            <button type="button" className="btn btn-sm btn-outline-dark ms-3" onClick={reload}>
              Retry
            </button>
          </div>
        )}

        {state.status === "ready" && (
          <>
            {state.list.budgets.length === 0 ? (
              <div className="bills-state">
                No budgets yet. Pick a category below; the limit starts at what you usually spend.
              </div>
            ) : (
              <ul className="budget-list">
                {state.list.budgets.map((budget) => (
                  <BudgetRow key={`${budget.category}|${budget.monthlyLimit}`} budget={budget} onChanged={reload} />
                ))}
              </ul>
            )}
            <AddBudget key={state.list.budgets.length} list={state.list} onChanged={reload} />
          </>
        )}
      </div>
    </div>
  );
};

export default Budgets;
