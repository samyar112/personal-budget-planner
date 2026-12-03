import { formatMoney } from "../../api/transactions";

type Kind = "income" | "expenses" | "net";

const MAX_PERCENT = 999;

const LABELS: Record<Kind, string> = { income: "Income", expenses: "Expenses", net: "Net cash flow" };

/**
 * One 30-day figure and how it moved against the 30 days before. Whether a rise is good depends on the
 * figure: more income is good, more spending is not. Net cash flow can change sign, so its change is shown
 * in dollars rather than as a percentage of a number that may be zero or negative.
 */
const StatCard = ({ kind, current, previous, days }: { kind: Kind; current: number; previous: number; days: number }) => {
  const change = current - previous;
  const better = kind === "expenses" ? change < 0 : change > 0;
  const arrow = change > 0 ? "▲" : "▼";

  let delta: string;
  if (change === 0) {
    delta = "No change";
  } else if (kind === "net") {
    delta = `${arrow} ${formatMoney(Math.abs(change))}`;
  } else if (previous === 0) {
    delta = "New this period";
  } else {
    // A tiny previous period makes the percentage meaningless ("2859%"), so past 10x it says so plainly.
    const percent = Math.round((Math.abs(change) / Math.abs(previous)) * 100);
    delta = percent > MAX_PERCENT ? `${arrow} over 10×` : `${arrow} ${percent}%`;
  }

  return (
    <section className={`bento-card bento-stat bento-stat--${kind}`} aria-label={LABELS[kind]}>
      <h6 className="bento-label">
        {LABELS[kind]} <span className="summary-card__window">· last {days} days</span>
      </h6>
      <h3 className="bento-figure">{formatMoney(current)}</h3>
      <p className="bento-note">
        <strong className={change === 0 ? undefined : better ? "bento-delta--good" : "bento-delta--bad"}>{delta}</strong>{" "}
        vs previous {days} days
      </p>
    </section>
  );
};

export default StatCard;
