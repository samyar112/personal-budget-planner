import { Link } from "react-router-dom";
import { formatMonth, type HistoryCoverage } from "../api/transactions";
import ConnectBankButton from "./ConnectBankButton";

/**
 * Asks for data in proportion to what is missing. With none, a welcome card that is the whole dashboard. With
 * fewer than three of the last six full months, a one-line notice naming the months to add. With enough,
 * nothing: Accounts is in the sidebar.
 */
const AddDataCard = ({ coverage, onLinked }: { coverage: HistoryCoverage; onLinked: () => void }) => {
  if (coverage.enough) return null;

  const months = (list: HistoryCoverage["covered"]) => list.map((month) => formatMonth(month, true)).join(", ");

  if (coverage.covered.length === 0) {
    return (
      <div className="card glass-card dashboard-card mb-4">
        <div className="card-body text-center py-5 px-3">
          <h3 className="mb-2">Add your data to get started</h3>
          <p className="text-body-secondary mx-auto mb-4" style={{ maxWidth: "36rem" }}>
            Connect a bank to bring in up to 24 months of history, or import PDF statements for a bank you cannot
            connect. Your charts, health score and AI tips appear here once there is data. Identifying details are
            stripped before any AI sees it.
          </p>
          <div className="d-flex flex-wrap justify-content-center align-items-center gap-3">
            <ConnectBankButton onLinked={onLinked} />
            <Link to="/accounts" className="btn btn-secondary text-nav">
              Import statement
            </Link>
          </div>
        </div>
      </div>
    );
  }

  return (
    <div className="alert alert-light border d-flex flex-wrap align-items-center gap-2 mb-4" role="status">
      <span>
        <strong>Insights need at least 3 of the last 6 months.</strong> You have {coverage.covered.length} (
        {months(coverage.covered)}). Add {months(coverage.missing)} for a fuller picture.
      </span>
      <Link to="/accounts" className="ms-auto text-nav">
        Add data →
      </Link>
    </div>
  );
};

export default AddDataCard;
