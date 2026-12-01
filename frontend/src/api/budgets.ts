import { ApiError, apiFetch } from "./auth";

/** One category's budget for the current month. `remaining` is negative when the category is over. */
export type Budget = { category: string; monthlyLimit: number; spent: number; remaining: number };

/** Average monthly spend over the last three full months, whole dollars, to pre-fill a new limit. */
export type BudgetSuggestion = { category: string; averageMonthlySpend: number };

export type BudgetList = { year: number; month: number; budgets: Budget[]; suggestions: BudgetSuggestion[] };

/** Spending categories a budget can be set on. The server checks the same list; income cannot be over budget. */
export const BUDGET_CATEGORIES = [
  "FOOD_AND_DRINK",
  "GENERAL_MERCHANDISE",
  "RENT_AND_UTILITIES",
  "TRANSPORTATION",
  "ENTERTAINMENT",
  "TRAVEL",
  "MEDICAL",
  "PERSONAL_CARE",
  "GENERAL_SERVICES",
  "HOME_IMPROVEMENT",
  "LOAN_PAYMENTS",
  "BANK_FEES",
  "GOVERNMENT_AND_NON_PROFIT",
  "TRANSFER_OUT",
  "OTHER",
] as const;

function failure(response: Response, action: string): ApiError {
  return new ApiError(
    response.status === 403 ? "Verify your email to use budgets." : `Could not ${action}. Try again.`,
    response.status,
  );
}

/** The caller's budgets for this calendar month, with spent read live from the ledger. */
export async function fetchBudgets(): Promise<BudgetList> {
  const response = await apiFetch("/api/budgets");
  if (response.ok) {
    return (await response.json()) as BudgetList;
  }

  throw failure(response, "load your budgets");
}

/** Creates or changes the monthly limit for a category. */
export async function saveBudget(category: string, monthlyLimit: number): Promise<Budget> {
  const response = await apiFetch(`/api/budgets/${encodeURIComponent(category)}`, {
    method: "PUT",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ monthlyLimit }),
  });
  if (response.ok) {
    return (await response.json()) as Budget;
  }

  if (response.status === 400) {
    throw new ApiError("Enter a limit above $0.", 400);
  }

  throw failure(response, "save the budget");
}

/** Removes a category's budget. Already gone counts as done. */
export async function deleteBudget(category: string): Promise<void> {
  const response = await apiFetch(`/api/budgets/${encodeURIComponent(category)}`, { method: "DELETE" });
  if (response.ok || response.status === 404) {
    return;
  }

  throw failure(response, "remove the budget");
}
