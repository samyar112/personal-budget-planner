import { useEffect, useState, type FormEvent } from "react";
import { ApiError } from "../api/auth";
import { deleteGoal, fetchGoals, saveGoal, type Goal, type GoalList } from "../api/goals";
import { formatDate, formatMoney } from "../api/transactions";
import "./Goals.css";

type State = { status: "loading" } | { status: "ready"; list: GoalList } | { status: "error"; message: string };

function errorText(err: unknown, fallback: string): string {
  return err instanceof ApiError ? err.message : fallback;
}

/** What the plan says, as plain text: warnings are bold, never a coloured pill. */
const Plan = ({ goal }: { goal: Goal }) => {
  const finish = goal.estimatedFinish && formatDate(goal.estimatedFinish);
  const monthly = goal.monthlyAmount === null ? null : formatMoney(goal.monthlyAmount);

  switch (goal.status) {
    case "reached":
      return <strong>Goal reached.</strong>;
    case "overdue":
      return (
        <>
          <strong className="goal-warning">The target date has passed.</strong>
          {finish && ` At your current surplus you would finish around ${finish}.`}
        </>
      );
    case "behind":
      return (
        <>
          <strong className="goal-warning">
            Your surplus is not enough for this date: it needs {monthly} a month.
          </strong>
          {finish && ` At your current surplus you would finish around ${finish}.`}
        </>
      );
    case "no_history":
      return (
        <>
          {monthly && `Set aside ${monthly} a month to make your date. `}
          No finish date yet: we need one complete month of transactions to work out your surplus.
        </>
      );
    case "no_surplus":
      return (
        <>
          <strong className="goal-warning">
            You have no monthly surplus right now, so there is no finish date.
          </strong>
          {monthly && ` Making your date takes ${monthly} a month.`}
        </>
      );
    default:
      return (
        <>
          Set aside {monthly} a month
          {goal.targetDate ? " to make your date." : finish ? ` to finish around ${finish}.` : "."}
        </>
      );
  }
};

/** Add and edit share one form; `goal` is what is being edited. */
const GoalForm = ({ goal, onSaved, onCancel }: { goal?: Goal; onSaved: () => void; onCancel?: () => void }) => {
  const [name, setName] = useState(goal?.name ?? "");
  const [target, setTarget] = useState(goal ? String(goal.targetAmount) : "");
  const [saved, setSaved] = useState(goal ? String(goal.savedAmount) : "");
  const [date, setDate] = useState(goal?.targetDate ?? "");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const id = goal?.id ?? "new";

  const submit = async (event: FormEvent) => {
    event.preventDefault();
    setBusy(true);
    setError(null);
    try {
      await saveGoal(
        { name, targetAmount: Number(target), savedAmount: Number(saved), targetDate: date || null },
        goal?.id,
      );
      onSaved();
    } catch (err) {
      setError(errorText(err, "Could not save the goal. Try again."));
      setBusy(false);
    }
  };

  return (
    <form className="goal-form" onSubmit={submit}>
      <div className="goal-form__fields">
        <div className="goal-form__name">
          <label className="form-label" htmlFor={`goal-name-${id}`}>
            Goal
          </label>
          <input
            id={`goal-name-${id}`}
            className="form-control form-control-sm"
            placeholder="A car"
            maxLength={100}
            value={name}
            onChange={(e) => setName(e.target.value)}
            disabled={busy}
            required
          />
        </div>
        <div>
          <label className="form-label" htmlFor={`goal-target-${id}`}>
            Target ($)
          </label>
          <input
            id={`goal-target-${id}`}
            type="number"
            min="0.01"
            step="0.01"
            className="form-control form-control-sm"
            value={target}
            onChange={(e) => setTarget(e.target.value)}
            disabled={busy}
            required
          />
        </div>
        <div>
          <label className="form-label" htmlFor={`goal-saved-${id}`}>
            Saved so far ($)
          </label>
          <input
            id={`goal-saved-${id}`}
            type="number"
            min="0"
            step="0.01"
            className="form-control form-control-sm"
            placeholder="0"
            value={saved}
            onChange={(e) => setSaved(e.target.value)}
            disabled={busy}
          />
        </div>
        <div>
          <label className="form-label" htmlFor={`goal-date-${id}`}>
            Target date (optional)
          </label>
          <input
            id={`goal-date-${id}`}
            type="date"
            className="form-control form-control-sm"
            value={date}
            onChange={(e) => setDate(e.target.value)}
            disabled={busy}
          />
        </div>
      </div>
      <div className="goal-form__actions">
        <button type="submit" className="btn btn-sm btn-primary" disabled={busy}>
          {goal ? "Save" : "Add goal"}
        </button>
        {onCancel && (
          <button type="button" className="btn btn-sm btn-outline-dark" disabled={busy} onClick={onCancel}>
            Cancel
          </button>
        )}
      </div>
      {error && (
        <div className="small text-danger mt-1" role="alert">
          {error}
        </div>
      )}
    </form>
  );
};

const GoalRow = ({ goal, onChanged }: { goal: Goal; onChanged: () => void }) => {
  const [editing, setEditing] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const remove = async () => {
    setBusy(true);
    setError(null);
    try {
      await deleteGoal(goal.id);
      onChanged();
    } catch (err) {
      setError(errorText(err, "Could not remove the goal. Try again."));
      setBusy(false);
    }
  };

  if (editing) {
    return (
      <li className="goal-item">
        <GoalForm
          goal={goal}
          onSaved={() => {
            setEditing(false);
            onChanged();
          }}
          onCancel={() => setEditing(false)}
        />
      </li>
    );
  }

  return (
    <li className="goal-item">
      <div className="goal-item__top">
        <span className="goal-item__name">{goal.name}</span>
        <span className="goal-item__figures">
          {formatMoney(goal.savedAmount)} of {formatMoney(goal.targetAmount)}
          {goal.targetDate && ` · by ${formatDate(goal.targetDate)}`}
        </span>
      </div>
      <div
        className="goal-bar"
        role="progressbar"
        aria-label={`${goal.name}: ${goal.progressPercent}% saved`}
        aria-valuenow={goal.progressPercent}
        aria-valuemin={0}
        aria-valuemax={100}
      >
        <div className="goal-bar__fill" style={{ width: `${goal.progressPercent}%` }} />
      </div>
      <p className="goal-item__plan">
        <Plan goal={goal} />
      </p>
      <div className="goal-item__actions">
        <span className="goal-item__percent">{goal.progressPercent}% saved</span>
        <button type="button" className="btn btn-sm btn-link" disabled={busy} onClick={() => setEditing(true)}>
          Edit
        </button>
        <button type="button" className="btn btn-sm btn-link text-danger" disabled={busy} onClick={() => void remove()}>
          Remove
        </button>
      </div>
      {error && (
        <div className="small text-danger mt-1" role="alert">
          {error}
        </div>
      )}
    </li>
  );
};

/** Remounted after each add, so the fields start empty again. */
const AddGoal = ({ onChanged }: { onChanged: () => void }) => (
  <div className="goal-add">
    <h5 className="mb-2">Add a goal</h5>
    <GoalForm onSaved={onChanged} />
  </div>
);

function surplusText(list: GoalList): string {
  if (list.monthlySurplus === null) {
    return "No complete month of transactions yet";
  }

  const months = list.monthsAveraged === 1 ? "last month" : `last ${list.monthsAveraged} months`;
  return list.monthlySurplus > 0
    ? `Average monthly surplus ${formatMoney(list.monthlySurplus)} over the ${months}`
    : `No monthly surplus over the ${months}`;
}

/**
 * The user's own savings goals. The amount saved is what they enter; the monthly amount and finish date come from
 * the average monthly surplus in their ledger on every load.
 */
const Goals = () => {
  const [state, setState] = useState<State>({ status: "loading" });
  const [attempt, setAttempt] = useState(0);
  const [added, setAdded] = useState(0);

  useEffect(() => {
    let cancelled = false;

    const load = async () => {
      try {
        const list = await fetchGoals();
        if (!cancelled) setState({ status: "ready", list });
      } catch (err) {
        if (!cancelled) {
          setState({ status: "error", message: errorText(err, "Could not load your goals. Try again.") });
        }
      }
    };

    void load();
    return () => {
      cancelled = true;
    };
  }, [attempt]);

  const reload = () => setAttempt((n) => n + 1);

  return (
    <div className="card glass-card dashboard-card">
      <div className="card-body">
        <h4 className="mb-0">Goals</h4>
        <p className="card-section-sub mb-0">
          {state.status === "ready" ? surplusText(state.list) : "What you are saving for"}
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
            {state.list.goals.length === 0 ? (
              <div className="bills-state">No goals yet. Add one below to see what to set aside each month.</div>
            ) : (
              <>
                <ul className="goal-list">
                  {state.list.goals.map((goal) => (
                    <GoalRow key={goal.id} goal={goal} onChanged={reload} />
                  ))}
                </ul>
                {state.list.goals.length > 1 && (
                  <p className="card-section-sub mt-2 mb-0">
                    Each goal is worked out on its own, as if your whole surplus went to it.
                  </p>
                )}
              </>
            )}
            <AddGoal
              key={added}
              onChanged={() => {
                setAdded((n) => n + 1);
                reload();
              }}
            />
          </>
        )}
      </div>
    </div>
  );
};

export default Goals;
