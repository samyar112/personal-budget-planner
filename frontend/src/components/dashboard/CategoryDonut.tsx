import { useNavigate } from "react-router-dom";
import { Cell, Pie, PieChart, ResponsiveContainer, Tooltip } from "recharts";
import { categoryLabel, fetchSpendingByCategory, formatMoney, type SpendingFilter } from "../../api/transactions";
import ChartCard from "../charts/ChartCard";
import { cssVar, useChartData } from "../charts/chartSupport";

const SLICES = 5;

type Slice = { key: string; label: string; amount: number; share: number };

/**
 * Where the 30 days' spending went: the five largest categories and the rest as "Everything else", with a
 * legend that carries the amounts so the donut never has to be read alone. A summary only; clicking opens
 * Spending, where the full chart and its filters live. Loaded lazily so recharts stays out of the main bundle.
 */
export default function CategoryDonut({ filter, reloadKey }: { filter: SpendingFilter; reloadKey: number }) {
  const navigate = useNavigate();
  const [state, retry] = useChartData(`${reloadKey}|${JSON.stringify(filter)}`, () => fetchSpendingByCategory(filter));
  const colors = [
    cssVar("--primary", "#e67e22"),
    cssVar("--accent", "#1e6043"),
    cssVar("--foreground", "#1c2833"),
    "#f0b27a",
    "#7fb79a",
    "#aab7c4",
  ];

  return (
    <ChartCard
      title="Spending by category"
      subtitle={state.status === "ready" ? `Last 30 days · ${formatMoney(state.data.total)}` : "Last 30 days"}
      state={state}
      retry={retry}
      isEmpty={(data) => !data.categories.some((category) => category.amount > 0)}
      emptyText="No spending in the last 30 days."
    >
      {(data) => {
        // Refunds can net a category to zero or below; those are not drawn but still count in the total.
        const positive = data.categories.filter((category) => category.amount > 0);
        const drawn = positive.reduce((sum, category) => sum + category.amount, 0);
        const slices: Slice[] = positive.slice(0, SLICES).map((category) => ({
          key: category.category,
          label: categoryLabel(category.category),
          amount: category.amount,
          share: category.amount / drawn,
        }));
        const rest = positive.slice(SLICES).reduce((sum, category) => sum + category.amount, 0);
        if (rest > 0) slices.push({ key: "rest", label: "Everything else", amount: rest, share: rest / drawn });

        return (
          <div className="bento-donut">
            <div className="bento-donut__chart">
              <ResponsiveContainer width="100%" height={220}>
                <PieChart>
                  <Pie
                    data={slices}
                    dataKey="amount"
                    nameKey="label"
                    innerRadius="58%"
                    outerRadius="90%"
                    paddingAngle={2}
                    cursor="pointer"
                    onClick={() => navigate("/spending")}
                  >
                    {slices.map((slice, index) => (
                      <Cell key={slice.key} fill={colors[index % colors.length]} />
                    ))}
                  </Pie>
                  <Tooltip formatter={(value) => formatMoney(Number(value))} />
                </PieChart>
              </ResponsiveContainer>
            </div>
            <ul className="bento-donut__legend">
              {slices.map((slice, index) => (
                <li key={slice.key}>
                  <span className="bento-donut__swatch" style={{ background: colors[index % colors.length] }} />
                  <span className="bento-donut__label">{slice.label}</span>
                  <span className="bento-donut__share">{Math.round(slice.share * 100)}%</span>
                  <span className="bento-donut__amount">{formatMoney(slice.amount)}</span>
                </li>
              ))}
            </ul>
          </div>
        );
      }}
    </ChartCard>
  );
}
