import { Bar, BarChart, CartesianGrid, Cell, Legend, ResponsiveContainer, Tooltip, XAxis, YAxis } from "recharts";
import { fetchMonthlyCashFlow, formatMoney, toDateString } from "../../api/transactions";
import ChartCard from "../charts/ChartCard";
import { cssVar, formatCompact, useChartData } from "../charts/chartSupport";

const MONTHS = ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"];
const FADED = 0.35;

/**
 * Income and expenses for the last six calendar months, the current one at full strength and the rest faded,
 * so the month in progress stands out. Its own chart rather than a restyled MonthlyTrendChart, which Spending
 * shares. Loaded lazily so recharts stays out of the main bundle.
 */
export default function MonthBarChart({ reloadKey }: { reloadKey: number }) {
  const today = new Date();
  const filter = {
    from: toDateString(new Date(today.getFullYear(), today.getMonth() - 5, 1)),
    to: toDateString(today),
  };
  const [state, retry] = useChartData(`${reloadKey}|${filter.from}|${filter.to}`, () => fetchMonthlyCashFlow(filter));
  const income = cssVar("--accent", "#1e6043");
  const expenses = cssVar("--primary", "#e67e22");

  return (
    <ChartCard
      title="Monthly cash flow"
      subtitle="Last 6 months · this month highlighted"
      state={state}
      retry={retry}
      isEmpty={(months) => months.every((month) => month.income === 0 && month.expenses === 0)}
      emptyText="No activity in these months."
    >
      {(months) => {
        const rows = months.map((month) => ({
          ...month,
          label: MONTHS[month.month - 1],
          current: month.year === today.getFullYear() && month.month === today.getMonth() + 1,
        }));
        return (
          <ResponsiveContainer width="100%" height={260}>
            <BarChart data={rows} margin={{ left: 8, right: 16 }} barGap={4}>
              <CartesianGrid vertical={false} strokeOpacity={0.3} />
              <XAxis dataKey="label" />
              <YAxis tickFormatter={formatCompact} width={64} />
              <Tooltip formatter={(value) => formatMoney(Number(value))} />
              <Legend />
              <Bar dataKey="income" name="Income" fill={income} radius={[6, 6, 0, 0]}>
                {rows.map((row) => (
                  <Cell key={row.label} fillOpacity={row.current ? 1 : FADED} />
                ))}
              </Bar>
              <Bar dataKey="expenses" name="Expenses" fill={expenses} radius={[6, 6, 0, 0]}>
                {rows.map((row) => (
                  <Cell key={row.label} fillOpacity={row.current ? 1 : FADED} />
                ))}
              </Bar>
            </BarChart>
          </ResponsiveContainer>
        );
      }}
    </ChartCard>
  );
}
