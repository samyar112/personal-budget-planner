import { ApiError, apiFetch } from "./auth";

export type GoalStatus = "reached" | "no_history" | "no_surplus" | "overdue" | "behind" | "on_track";

/** One goal with its plan. Dates are yyyy-MM-dd; `estimatedFinish` is null without a surplus. */
export type Goal = {
  id: string;
  name: string;
  targetAmount: number;
  savedAmount: number;
  targetDate: string | null;
  progressPercent: number;
  monthlyAmount: number | null;
  estimatedFinish: string | null;
  status: GoalStatus;
};

/** `monthlySurplus` is null until there is a complete month of transactions. */
export type GoalList = { monthlySurplus: number | null; monthsAveraged: number; goals: Goal[] };

export type GoalInput = { name: string; targetAmount: number; savedAmount: number; targetDate: string | null };

function failure(response: Response, action: string): ApiError {
  return new ApiError(
    response.status === 403 ? "Verify your email to use goals." : `Could not ${action}. Try again.`,
    response.status,
  );
}

/** The server's own validation messages say which field to fix. */
async function validationFailure(response: Response): Promise<ApiError> {
  const problem = (await response.json().catch(() => null)) as { errors?: Record<string, string[]> } | null;
  const message = Object.values(problem?.errors ?? {}).flat()[0];
  return new ApiError(message ?? "Check the goal and try again.", 400);
}

export async function fetchGoals(): Promise<GoalList> {
  const response = await apiFetch("/api/goals");
  if (response.ok) {
    return (await response.json()) as GoalList;
  }

  throw failure(response, "load your goals");
}

/** Creates a goal, or replaces the one with `id`. */
export async function saveGoal(goal: GoalInput, id?: string): Promise<void> {
  const response = await apiFetch(id ? `/api/goals/${encodeURIComponent(id)}` : "/api/goals", {
    method: id ? "PUT" : "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(goal),
  });
  if (response.ok) {
    return;
  }

  throw response.status === 400 ? await validationFailure(response) : failure(response, "save the goal");
}

/** Removes a goal. Already gone counts as done. */
export async function deleteGoal(id: string): Promise<void> {
  const response = await apiFetch(`/api/goals/${encodeURIComponent(id)}`, { method: "DELETE" });
  if (response.ok || response.status === 404) {
    return;
  }

  throw failure(response, "remove the goal");
}
