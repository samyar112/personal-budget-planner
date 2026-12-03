import { Link } from "react-router-dom";
import { fetchRecurring, formatMoney } from "../../api/transactions";
import { useChartData } from "../charts/chartSupport";

const SHOWN = 5;

function formatDay(date: string): string {
  const [year, month, day] = date.split("-").map(Number);
  return new Date(year, month - 1, day).toLocaleDateString("en-US", { month: "short", day: "numeric" });
}

/**
 * The next few recurring charges, soonest first, as the server orders them. Holds the dark card until goals
 * exist. The full list, with cadence and changes in amount, stays on Bills.
 */
const UpcomingBillsCard = ({ reloadKey }: { reloadKey: number }) => {
  const [state, retry] = useChartData(String(reloadKey), fetchRecurring);

  return (
    <section className="bento-card bento-bills" aria-label="Upcoming bills">
      <div className="bento-head">
        <h6 className="bento-label">Upcoming bills</h6>
        <Link to="/bills" className="bento-link">
          All bills →
        </Link>
      </div>
      {state.status === "loading" && <p className="bento-note">Loading…</p>}
      {state.status === "error" && (
        <p className="bento-note" role="alert">
          {state.message}{" "}
          <button type="button" className="btn btn-link btn-sm p-0 bento-link" onClick={retry}>
            Retry
          </button>
        </p>
      )}
      {state.status === "ready" &&
        (state.data.streams.length === 0 ? (
          <p className="bento-note">No recurring charges found yet. They appear after a few months of history.</p>
        ) : (
          <>
            <ul className="bento-bills__list">
              {state.data.streams.slice(0, SHOWN).map((stream) => (
                <li key={`${stream.merchant}|${stream.nextDate}`}>
                  <span className="bento-bills__date">{formatDay(stream.nextDate)}</span>
                  <span className="bento-bills__name">{stream.merchant}</span>
                  <span className="bento-bills__amount">{formatMoney(stream.typicalAmount)}</span>
                </li>
              ))}
            </ul>
            <p className="bento-note mb-0">About {formatMoney(state.data.monthlyTotal)} a month in recurring charges</p>
          </>
        ))}
    </section>
  );
};

export default UpcomingBillsCard;
