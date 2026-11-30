/**
 * Sample figures for the landing page previews. Shared by the hero animation and the
 * feature blocks so every number on the page tells the same story. Not real data.
 */

export type SampleRow = { merchant: string; account: string; category: string; amount: string };

export const SAMPLE_ROWS: SampleRow[] = [
  { merchant: "Green Market", account: "Checking", category: "Groceries", amount: "−$64.20" },
  { merchant: "Blue Fork Bistro", account: "Credit card", category: "Dining", amount: "−$48.20" },
  { merchant: "City Power & Light", account: "Checking", category: "Bills", amount: "−$92.00" },
  { merchant: "Metro Transit", account: "Credit card", category: "Transport", amount: "−$24.50" },
];

export type SampleBar = { label: string; value: string; share: number; highlight?: boolean };

export const SAMPLE_BARS: SampleBar[] = [
  { label: "Groceries", value: "$412", share: 0.82 },
  { label: "Dining", value: "$310", share: 0.62, highlight: true },
  { label: "Bills", value: "$236", share: 0.47 },
  { label: "Transport", value: "$148", share: 0.3 },
];

/** Six months of income vs spending, as shares of the tallest bar. */
export const SAMPLE_CASH_FLOW = [
  { month: "Jun", income: 0.9, spending: 0.78 },
  { month: "Jul", income: 0.9, spending: 0.84 },
  { month: "Aug", income: 0.94, spending: 0.8 },
  { month: "Sep", income: 0.9, spending: 0.72 },
  { month: "Oct", income: 1, spending: 0.76 },
  { month: "Nov", income: 0.9, spending: 0.68 },
];

export const SAMPLE_BILLS = [
  { name: "City Power & Light", cadence: "Monthly", next: "Dec 12", amount: "$92.00" },
  { name: "StreamBox", cadence: "Monthly", next: "Dec 3", amount: "$15.99" },
  { name: "Cloud storage", cadence: "Yearly", next: "Mar 8", amount: "$99.00" },
];

export const SAMPLE_BILLS_MONTHLY = "$116";

export const SAMPLE_SCORE = 74;
export const SAMPLE_BAND = "Coping";

/** The score's four groups, two indicators each. Shares are 0–1. */
export const SAMPLE_PILLARS = [
  { label: "Spend", share: 0.86 },
  { label: "Save", share: 0.62 },
  { label: "Borrow", share: 0.9 },
  { label: "Plan", share: 0.58 },
];

export const SAMPLE_TIP = "Dining averages $310 a month. A $250 cap frees $60 for savings.";
