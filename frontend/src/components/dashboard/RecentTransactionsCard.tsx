import { Link } from "react-router-dom";
import { accountLabel, categoryLabel, fetchTransactions, formatMoney } from "../../api/transactions";
import { useChartData } from "../charts/chartSupport";

const SHOWN = 6;

function formatDay(date: string): string {
  const [year, month, day] = date.split("-").map(Number);
  return new Date(year, month - 1, day).toLocaleDateString("en-US", { month: "short", day: "numeric" });
}

/**
 * The newest rows in the ledger, each with the account it came from, money in shown in green. The full,
 * filterable list is on Transactions.
 */
const RecentTransactionsCard = ({ reloadKey }: { reloadKey: number }) => {
  const [state, retry] = useChartData(String(reloadKey), () => fetchTransactions({ pageSize: SHOWN }));

  return (
    <section className="bento-card" aria-label="Recent transactions">
      <div className="bento-head">
        <h6 className="bento-label">Recent transactions</h6>
        <Link to="/transactions" className="bento-link">
          All transactions →
        </Link>
      </div>
      {state.status === "loading" && <p className="bento-note mt-3">Loading…</p>}
      {state.status === "error" && (
        <p className="bento-note mt-3" role="alert">
          {state.message}{" "}
          <button type="button" className="btn btn-link btn-sm p-0 text-nav" onClick={retry}>
            Retry
          </button>
        </p>
      )}
      {state.status === "ready" &&
        (state.data.items.length === 0 ? (
          <p className="bento-note mt-3">No transactions yet.</p>
        ) : (
          <ul className="bento-rows bento-recent">
            {state.data.items.map((row) => (
              <li key={row.id}>
                <span className="bento-note">{formatDay(row.date)}</span>
                <span className="bento-recent__name">
                  {row.description}
                  <span className="bento-note d-block">
                    {categoryLabel(row.category)} · {accountLabel(row)}
                  </span>
                </span>
                <span className={`bento-recent__amount ${row.amount > 0 ? "bento-delta--good" : ""}`}>
                  {row.amount > 0 ? "+" : ""}
                  {formatMoney(row.amount)}
                </span>
              </li>
            ))}
          </ul>
        ))}
    </section>
  );
};

export default RecentTransactionsCard;
