import { toDateString } from "./transactions";

export type Period = "thisMonth" | "lastMonth" | "last3Months" | "thisYear";

export const PERIODS: { value: Period; label: string }[] = [
  { value: "thisMonth", label: "This month" },
  { value: "lastMonth", label: "Last month" },
  { value: "last3Months", label: "Last 3 months" },
  { value: "thisYear", label: "This year" },
];

/** Calendar ranges in local time, so "this month" starts on the 1st where the user is. */
export function periodRange(period: Period, today: Date): { from: string; to: string } {
  const year = today.getFullYear();
  const month = today.getMonth();
  switch (period) {
    case "thisMonth":
      return { from: toDateString(new Date(year, month, 1)), to: toDateString(today) };
    case "lastMonth":
      return { from: toDateString(new Date(year, month - 1, 1)), to: toDateString(new Date(year, month, 0)) };
    case "last3Months":
      return { from: toDateString(new Date(year, month - 2, 1)), to: toDateString(today) };
    case "thisYear":
      return { from: toDateString(new Date(year, 0, 1)), to: toDateString(today) };
  }
}
