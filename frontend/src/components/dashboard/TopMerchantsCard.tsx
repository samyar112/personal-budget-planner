import { Link } from "react-router-dom";
import { fetchTopMerchants, formatMoney, type SpendingFilter } from "../../api/transactions";
import { useChartData } from "../charts/chartSupport";

const SHOWN = 5;

/**
 * The five places that took the most in the last 30 days, net of refunds, as plain bars scaled to the
 * largest. Plain HTML rather than recharts: five rows need no axis. The full chart is on Spending.
 */
const TopMerchantsCard = ({ filter, reloadKey }: { filter: SpendingFilter; reloadKey: number }) => {
  const query = { ...filter, limit: SHOWN };
  const [state, retry] = useChartData(`${reloadKey}|${JSON.stringify(query)}`, () => fetchTopMerchants(query));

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
  } else {
    const merchants = state.data.filter((merchant) => merchant.amount > 0);
    const largest = merchants[0]?.amount ?? 0;
    body =
      merchants.length === 0 ? (
        <p className="bento-note mt-3">No spending in the last 30 days.</p>
      ) : (
        <ul className="bento-budgets">
          {merchants.map((merchant) => (
            <li key={merchant.merchant}>
              <div className="bento-budgets__head">
                <span className="bento-recent__name">{merchant.merchant}</span>
                <span>{formatMoney(merchant.amount)}</span>
              </div>
              <div className="health-bar" aria-hidden="true">
                <span className="health-bar__fill bento-bar--merchant" style={{ width: `${(merchant.amount / largest) * 100}%` }} />
              </div>
            </li>
          ))}
        </ul>
      );
  }

  return (
    <section className="bento-card" aria-label="Top merchants">
      <div className="bento-head">
        <h6 className="bento-label">Top merchants</h6>
        <Link to="/spending" className="bento-link">
          Spending →
        </Link>
      </div>
      <p className="bento-note">Last 30 days</p>
      {body}
    </section>
  );
};

export default TopMerchantsCard;
