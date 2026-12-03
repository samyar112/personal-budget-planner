import { useEffect, useMemo, useState } from "react";
import { PERIODS, periodRange, type Period } from "../api/periods";
import { fetchPlaidItems } from "../api/plaid";
import { fetchStatementAccounts } from "../api/statements";
import {
  accountLabel,
  categoryLabel,
  categoryOptions,
  fetchTransactions,
  formatDate,
  formatMoney,
} from "../api/transactions";
import { useChartData } from "../components/charts/chartSupport";
import "./Transactions.css";

const PAGE_SIZE = 50;
const CATEGORIES = categoryOptions();

type DateChoice = "all" | Period | "custom";

type AccountOption = { id: string; label: string };

/**
 * The ledger, newest first, filtered on the server by date, account and category and read a page at a time,
 * so a filter searches every row rather than only the page in hand. Any filter change goes back to page 1.
 * The account list covers linked banks and merged statements, the only rows this list shows.
 */
const Transactions = () => {
  const [dates, setDates] = useState<DateChoice>("all");
  const [custom, setCustom] = useState({ from: "", to: "" });
  const [accountId, setAccountId] = useState("");
  const [category, setCategory] = useState("");
  const [page, setPage] = useState(1);
  const [accounts, setAccounts] = useState<AccountOption[]>([]);

  useEffect(() => {
    let cancelled = false;
    // The list only feeds the filter; if either source fails, "All accounts" still works.
    Promise.all([fetchPlaidItems().catch(() => []), fetchStatementAccounts().catch(() => [])]).then(([items, statements]) => {
      if (cancelled) return;
      setAccounts([
        ...items.flatMap((item) =>
          item.accounts.map((account) => ({
            id: account.id,
            label: accountLabel({ accountName: account.name, institution: item.institution, accountMask: account.mask }),
          })),
        ),
        ...statements
          .filter((statement) => statement.includeInInsights)
          .map((statement) => ({
            id: statement.id,
            label: accountLabel({ accountName: statement.name, institution: null, accountMask: statement.mask }),
          })),
      ]);
    });
    return () => {
      cancelled = true;
    };
  }, []);

  const query = useMemo(() => {
    const range =
      dates === "all"
        ? {}
        : dates === "custom"
          ? { from: custom.from || undefined, to: custom.to || undefined }
          : periodRange(dates, new Date());
    return {
      ...range,
      accountId: accountId || undefined,
      category: category || undefined,
      page,
      pageSize: PAGE_SIZE,
    };
  }, [dates, custom, accountId, category, page]);

  const [ledger, retry] = useChartData(JSON.stringify(query), () => fetchTransactions(query));

  // Every filter change starts again at page 1.
  const filtered = <T,>(set: (value: T) => void) => (value: T) => {
    set(value);
    setPage(1);
  };
  const isFiltered = dates !== "all" || accountId !== "" || category !== "";
  const clear = () => {
    setDates("all");
    setCustom({ from: "", to: "" });
    setAccountId("");
    setCategory("");
    setPage(1);
  };

  return (
    <div className="card glass-card dashboard-card">
      <div className="card-body">
        <h4 className="mb-3">Transactions</h4>

        <div className="transactions-filters mb-3">
          <div className="btn-group flex-wrap" role="group" aria-label="Dates">
            {([{ value: "all", label: "All time" }, ...PERIODS, { value: "custom", label: "Custom" }] as const).map(
              (option) => (
                <button
                  key={option.value}
                  type="button"
                  className={`btn btn-sm ${dates === option.value ? "btn-primary" : "btn-outline-dark"}`}
                  aria-pressed={dates === option.value}
                  onClick={() => filtered(setDates)(option.value)}
                >
                  {option.label}
                </button>
              ),
            )}
          </div>

          {dates === "custom" && (
            <div className="transactions-filters__dates">
              <label className="visually-hidden" htmlFor="tx-from">
                From
              </label>
              <input
                id="tx-from"
                type="date"
                className="form-control form-control-sm"
                value={custom.from}
                max={custom.to || undefined}
                onChange={(event) => filtered(setCustom)({ ...custom, from: event.target.value })}
              />
              <span aria-hidden="true">–</span>
              <label className="visually-hidden" htmlFor="tx-to">
                To
              </label>
              <input
                id="tx-to"
                type="date"
                className="form-control form-control-sm"
                value={custom.to}
                min={custom.from || undefined}
                onChange={(event) => filtered(setCustom)({ ...custom, to: event.target.value })}
              />
            </div>
          )}

          <select
            className="form-select form-select-sm transactions-filters__select"
            aria-label="Account"
            value={accountId}
            onChange={(event) => filtered(setAccountId)(event.target.value)}
          >
            <option value="">All accounts</option>
            {accounts.map((account) => (
              <option key={account.id} value={account.id}>
                {account.label}
              </option>
            ))}
          </select>

          <select
            className="form-select form-select-sm transactions-filters__select"
            aria-label="Category"
            value={category}
            onChange={(event) => filtered(setCategory)(event.target.value)}
          >
            <option value="">All categories</option>
            {CATEGORIES.map((option) => (
              <option key={option.code} value={option.code}>
                {option.label}
              </option>
            ))}
          </select>

          {isFiltered && (
            <button type="button" className="btn btn-link btn-sm text-nav" onClick={clear}>
              Clear filters
            </button>
          )}
        </div>

        {ledger.status === "loading" && (
          <p className="text-body-secondary mb-0" role="status">
            Loading transactions…
          </p>
        )}

        {ledger.status === "error" && (
          <div className="alert alert-warning d-flex align-items-center gap-2 mb-0" role="alert">
            <span>{ledger.message}</span>
            <button type="button" className="btn btn-sm btn-outline-dark ms-auto" onClick={retry}>
              Try again
            </button>
          </div>
        )}

        {ledger.status === "ready" && ledger.data.items.length === 0 && (
          <p className="text-body-secondary mb-0">
            {isFiltered
              ? "No transactions match these filters."
              : "No transactions yet. Connect a bank or upload a statement to see them here."}
          </p>
        )}

        {ledger.status === "ready" && ledger.data.items.length > 0 && (
          <>
            <div className="table-responsive">
              <table className="table">
                <thead>
                  <tr>
                    <th>Date</th>
                    <th>Description</th>
                    <th>Category</th>
                    <th>Account</th>
                    <th className="text-end">Amount</th>
                  </tr>
                </thead>

                <tbody>
                  {ledger.data.items.map((row) => (
                    <tr key={row.id}>
                      <td>{formatDate(row.date)}</td>
                      <td>{row.description}</td>
                      <td>{row.category ? categoryLabel(row.category) : "Uncategorised"}</td>
                      <td className="text-body-secondary">{accountLabel(row)}</td>
                      <td className={`text-end ${row.amount < 0 ? "amount-negative" : "amount-positive"}`}>
                        {row.amount < 0 ? "-" : "+"}
                        {formatMoney(Math.abs(row.amount))}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>

            <div className="transactions-pager">
              <span className="text-body-secondary">
                Showing {(ledger.data.page - 1) * ledger.data.pageSize + 1}–
                {(ledger.data.page - 1) * ledger.data.pageSize + ledger.data.items.length} of {ledger.data.total}
              </span>
              <div className="btn-group">
                <button
                  type="button"
                  className="btn btn-sm btn-outline-dark"
                  disabled={ledger.data.page <= 1}
                  onClick={() => setPage(ledger.data.page - 1)}
                >
                  Previous
                </button>
                <button
                  type="button"
                  className="btn btn-sm btn-outline-dark"
                  disabled={ledger.data.page * ledger.data.pageSize >= ledger.data.total}
                  onClick={() => setPage(ledger.data.page + 1)}
                >
                  Next
                </button>
              </div>
            </div>
          </>
        )}
      </div>
    </div>
  );
};

export default Transactions;
