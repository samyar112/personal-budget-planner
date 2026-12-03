import { Link } from "react-router-dom";
import { fetchPlaidItems } from "../../api/plaid";
import { formatMoney } from "../../api/transactions";
import { ago } from "../accountDisplay";
import { useChartData } from "../charts/chartSupport";

/**
 * Checking and savings balances added up, as of the oldest of their syncs, so the time shown never
 * flatters the figure. Accounts that report no balance are counted out and named, not shown as $0.
 * Statement accounts have no balance and are not in this list.
 */
const CashOnHandCard = ({ reloadKey }: { reloadKey: number }) => {
  const [state, retry] = useChartData(String(reloadKey), fetchPlaidItems);

  let body;
  if (state.status === "loading") {
    body = (
      <h3 aria-busy="true" className="bento-figure">
        —
      </h3>
    );
  } else if (state.status === "error") {
    body = (
      <p className="bento-note" role="alert">
        {state.message}{" "}
        <button type="button" className="btn btn-link btn-sm p-0 text-nav" onClick={retry}>
          Retry
        </button>
      </p>
    );
  } else {
    const cash = state.data.flatMap((item) => item.accounts).filter((account) => account.type === "depository");
    const reported = cash.filter((account) => account.currentBalance !== null && account.balanceAsOf !== null);
    const missing = cash.length - reported.length;
    const oldest = reported.map((account) => account.balanceAsOf!).sort()[0];

    body =
      reported.length === 0 ? (
        <p className="bento-note">
          {cash.length === 0
            ? "Connect a checking or savings account to see your cash."
            : "Your bank has not reported a balance yet."}
        </p>
      ) : (
        <>
          <h3 className="bento-figure">
            {formatMoney(reported.reduce((sum, account) => sum + account.currentBalance!, 0))}
          </h3>
          <p className="bento-note">
            {reported.length} checking and savings {reported.length === 1 ? "account" : "accounts"} · as of{" "}
            {ago(oldest)}
            {missing > 0 && ` · ${missing} without a balance not counted`}
          </p>
        </>
      );
  }

  return (
    <section className="bento-card bento-cash" aria-label="Cash on hand">
      <h6 className="bento-label">Cash on hand</h6>
      {body}
      <div className="bento-actions">
        <Link to="/accounts" className="btn btn-primary btn-sm">
          Add data
        </Link>
        <Link to="/transactions" className="btn btn-secondary btn-sm text-nav">
          Transactions
        </Link>
        <Link to="/insights" className="btn btn-secondary btn-sm text-nav">
          AI tips
        </Link>
      </div>
    </section>
  );
};

export default CashOnHandCard;
