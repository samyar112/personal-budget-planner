import { useNavigate } from "react-router-dom";
import { toDateString, type SpendingFilter } from "../api/transactions";
import CategoryChart from "./charts/CategoryChart";
import MonthlyTrendChart from "./charts/MonthlyTrendChart";

/**
 * The dashboard's two charts, reused from Spending: the six-month cash-flow trend and spending by category for
 * the summary cards' window. Loaded lazily so recharts stays out of the main bundle. Clicking a category opens
 * Spending, where the full filters live.
 */
const DashboardCharts = ({ range }: { range: SpendingFilter }) => {
  const navigate = useNavigate();
  const today = new Date();
  const trend: SpendingFilter = {
    from: toDateString(new Date(today.getFullYear(), today.getMonth() - 5, 1)),
    to: range.to,
  };

  return (
    <div className="row g-4 mb-4">
      <div className="col-lg-7">
        <MonthlyTrendChart filter={trend} />
      </div>
      <div className="col-lg-5">
        <CategoryChart filter={range} selected={null} onSelect={() => navigate("/spending")} />
      </div>
    </div>
  );
};

export default DashboardCharts;
