import { useEffect, useRef, useState, type FormEvent } from "react";
import { ApiError } from "../api/auth";
import {
  fetchStatement,
  fetchStatementAccounts,
  removeStatement,
  setStatementIncluded,
  uploadStatement,
  type StatementAccount,
  type StatementDetail,
} from "../api/statements";
import { formatMoney, formatMonth } from "../api/transactions";

// Below this, a monthly average means little; matches the server's coverage rule.
const ENOUGH_MONTHS = 3;

type ListState =
  | { status: "loading" }
  | { status: "ready"; accounts: StatementAccount[] }
  | { status: "error"; message: string };

type DetailState =
  | { status: "idle" }
  | { status: "loading" }
  | { status: "ready"; detail: StatementDetail }
  | { status: "error"; message: string };

/** yyyy-MM-dd to "Oct 3, 2026", built from parts so no time zone can move the day. */
function formatDate(date: string): string {
  const [year, month, day] = date.split("-").map(Number);
  return new Date(year, month - 1, day).toLocaleDateString("en-US", { month: "short", day: "numeric", year: "numeric" });
}

/**
 * Imported PDF statements, under the banks on Accounts. Each statement account starts out of every total; the
 * switch includes it in the dashboard, charts, bills, health score and AI tips, unless a linked bank account has
 * the same last four digits and already counts those rows.
 */
const StatementsSection = ({ onChanged }: { onChanged?: () => void }) => {
  const [list, setList] = useState<ListState>({ status: "loading" });
  const [selected, setSelected] = useState<string | null>(null);
  const [detail, setDetail] = useState<DetailState>({ status: "idle" });
  const [refresh, setRefresh] = useState(0);
  const [uploading, setUploading] = useState(false);
  const [notice, setNotice] = useState<{ kind: "success" | "danger"; text: string } | null>(null);
  const [switching, setSwitching] = useState(false);
  const [confirmingRemove, setConfirmingRemove] = useState(false);
  const [removing, setRemoving] = useState(false);
  const fileInput = useRef<HTMLInputElement>(null);

  const onToggle = async (account: StatementAccount) => {
    setSwitching(true);
    setNotice(null);
    try {
      const updated = await setStatementIncluded(account.id, !account.includeInInsights);
      setList((current) =>
        current.status === "ready"
          ? { status: "ready", accounts: current.accounts.map((item) => (item.id === updated.id ? updated : item)) }
          : current,
      );
      setDetail((current) =>
        current.status === "ready" && current.detail.account.id === updated.id
          ? { status: "ready", detail: { ...current.detail, account: updated } }
          : current,
      );
      onChanged?.();
    } catch (err) {
      setNotice({
        kind: "danger",
        text: err instanceof ApiError ? err.message : "Could not change this statement. Try again.",
      });
    } finally {
      setSwitching(false);
    }
  };

  const onRemove = async (account: StatementAccount) => {
    setRemoving(true);
    setNotice(null);
    try {
      await removeStatement(account.id);
      setNotice({ kind: "success", text: `Removed ${account.name} and its ${account.transactionCount} transactions.` });
      setSelected(null);
      setConfirmingRemove(false);
      setRefresh((n) => n + 1);
      onChanged?.();
    } catch (err) {
      setNotice({
        kind: "danger",
        text: err instanceof ApiError ? err.message : "Could not remove this statement. Try again.",
      });
    } finally {
      setRemoving(false);
    }
  };

  useEffect(() => {
    let cancelled = false;
    const load = async () => {
      setList({ status: "loading" });
      try {
        const accounts = await fetchStatementAccounts();
        if (cancelled) return;
        setList({ status: "ready", accounts });
        setSelected((current) => current ?? accounts[0]?.id ?? null);
      } catch (err) {
        if (!cancelled) {
          setList({
            status: "error",
            message: err instanceof ApiError ? err.message : "Could not load your statements. Try again.",
          });
        }
      }
    };

    void load();
    return () => {
      cancelled = true;
    };
  }, [refresh]);

  useEffect(() => {
    // No selection only happens with no statements, and then the detail is not rendered.
    if (!selected) return;

    let cancelled = false;
    const load = async () => {
      setDetail({ status: "loading" });
      try {
        const result = await fetchStatement(selected);
        if (!cancelled) setDetail({ status: "ready", detail: result });
      } catch (err) {
        if (!cancelled) {
          setDetail({
            status: "error",
            message: err instanceof ApiError ? err.message : "Could not load this statement. Try again.",
          });
        }
      }
    };

    void load();
    return () => {
      cancelled = true;
    };
  }, [selected, refresh]);

  const onUpload = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    const file = fileInput.current?.files?.[0];
    if (!file) {
      setNotice({ kind: "danger", text: "Choose a PDF statement first." });
      return;
    }

    setUploading(true);
    setNotice(null);
    try {
      const result = await uploadStatement(file);
      const skipped = result.skipped > 0 ? ` ${result.skipped} already imported.` : "";
      setNotice({ kind: "success", text: `Imported ${result.imported} transactions.${skipped}` });
      setSelected(result.accountId);
      setRefresh((n) => n + 1);
      if (fileInput.current) fileInput.current.value = "";
    } catch (err) {
      setNotice({
        kind: "danger",
        text: err instanceof ApiError ? err.message : "Could not upload the statement. Try again.",
      });
    } finally {
      setUploading(false);
    }
  };

  return (
    <div className="card glass-card dashboard-card">
      <div className="card-body">
        <h4 className="mb-0">Imported statements</h4>
        <p className="card-section-sub">
          For a bank you cannot connect. A statement stays out of your insights until you include it. The PDF is
          read once and not stored.
        </p>

        <form className="d-flex flex-wrap gap-2 align-items-center mb-3" onSubmit={onUpload}>
          <input
            ref={fileInput}
            type="file"
            accept="application/pdf,.pdf"
            className="form-control"
            style={{ maxWidth: 360 }}
            aria-label="PDF statement"
            disabled={uploading}
          />
          <button type="submit" className="btn btn-primary" disabled={uploading}>
            {uploading && <span className="spinner-border spinner-border-sm me-2" aria-hidden="true" />}
            Import statement
          </button>
        </form>

        {notice && (
          <div className={`alert alert-${notice.kind} py-2`} role={notice.kind === "danger" ? "alert" : "status"}>
            {notice.text}
          </div>
        )}

        {list.status === "loading" && (
          <div role="status">
            <span className="spinner-border spinner-border-sm me-2" aria-hidden="true" /> Loading…
          </div>
        )}

        {list.status === "error" && (
          <div role="alert">
            {list.message}
            <button type="button" className="btn btn-sm btn-outline-dark ms-3" onClick={() => setRefresh((n) => n + 1)}>
              Retry
            </button>
          </div>
        )}

        {list.status === "ready" && list.accounts.length === 0 && (
          <p className="text-body-secondary mb-0">No statements yet. Import a PDF statement to see it here.</p>
        )}

        {list.status === "ready" && list.accounts.length > 0 && (
          <>
            <select
              className="form-select mb-3"
              style={{ maxWidth: 360 }}
              aria-label="Statement account"
              value={selected ?? ""}
              onChange={(event) => {
                setSelected(event.target.value);
                setConfirmingRemove(false);
              }}
            >
              {list.accounts.map((account) => (
                <option key={account.id} value={account.id}>
                  {account.name} · {account.transactionCount} transactions
                  {account.includeInInsights ? " · included" : ""}
                </option>
              ))}
            </select>

            {detail.status === "loading" && (
              <div role="status">
                <span className="spinner-border spinner-border-sm me-2" aria-hidden="true" /> Loading…
              </div>
            )}

            {detail.status === "error" && <div role="alert">{detail.message}</div>}

            {detail.status === "ready" && (
              <>
                <StatementInclusion account={detail.detail.account} switching={switching} onToggle={onToggle} />

                <div className="mb-3">
                  {confirmingRemove ? (
                    <div className="d-flex flex-wrap gap-2 align-items-center">
                      <span>
                        Remove {detail.detail.account.name} and its {detail.detail.account.transactionCount}{" "}
                        transactions? This cannot be undone.
                      </span>
                      <button
                        type="button"
                        className="btn btn-sm btn-outline-danger"
                        disabled={removing}
                        onClick={() => void onRemove(detail.detail.account)}
                      >
                        {removing && <span className="spinner-border spinner-border-sm me-2" aria-hidden="true" />}
                        Yes, remove
                      </button>
                      <button
                        type="button"
                        className="btn btn-sm btn-outline-dark"
                        disabled={removing}
                        onClick={() => setConfirmingRemove(false)}
                      >
                        Cancel
                      </button>
                    </div>
                  ) : (
                    <button type="button" className="btn btn-sm btn-outline-danger" onClick={() => setConfirmingRemove(true)}>
                      Remove statement
                    </button>
                  )}
                </div>

                <div className="d-flex flex-wrap gap-4 mb-3">
                  <div>
                    <div className="card-section-sub">Income</div>
                    <strong className="amount-positive">{formatMoney(detail.detail.income)}</strong>
                  </div>
                  <div>
                    <div className="card-section-sub">Expenses</div>
                    <strong className="amount-negative">{formatMoney(detail.detail.expenses)}</strong>
                  </div>
                  <div>
                    <div className="card-section-sub">Net</div>
                    <strong>{formatMoney(detail.detail.net)}</strong>
                  </div>
                  {detail.detail.account.firstDate && detail.detail.account.lastDate && (
                    <div>
                      <div className="card-section-sub">Period</div>
                      <strong>
                        {formatDate(detail.detail.account.firstDate)} – {formatDate(detail.detail.account.lastDate)}
                      </strong>
                    </div>
                  )}
                </div>

                <div className="table-responsive">
                  <table className="table">
                    <thead>
                      <tr>
                        <th>Date</th>
                        <th>Description</th>
                        <th>Category</th>
                        <th className="text-end">Amount</th>
                      </tr>
                    </thead>
                    <tbody>
                      {detail.detail.transactions.map((row) => (
                        <tr key={row.id}>
                          <td>{formatDate(row.date)}</td>
                          <td>{row.description}</td>
                          <td>{row.category ?? "Uncategorised"}</td>
                          <td className={`text-end ${row.amount < 0 ? "amount-negative" : "amount-positive"}`}>
                            {row.amount < 0 ? "-" : "+"}
                            {formatMoney(Math.abs(row.amount))}
                          </td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              </>
            )}
          </>
        )}
      </div>
    </div>
  );
};

/** Coverage line, the include switch, and why it is locked or worth a second thought. */
const StatementInclusion = ({
  account,
  switching,
  onToggle,
}: {
  account: StatementAccount;
  switching: boolean;
  onToggle: (account: StatementAccount) => void;
}) => {
  const switchId = `include-${account.id}`;
  const first = account.firstDate?.slice(0, 7).split("-").map(Number);
  const last = account.lastDate?.slice(0, 7).split("-").map(Number);
  const span =
    first && last
      ? `${formatMonth({ year: first[0], month: first[1] })} – ${formatMonth({ year: last[0], month: last[1] })}`
      : null;
  const months = `${account.monthsCovered} month${account.monthsCovered === 1 ? "" : "s"}`;
  const missing = account.missingMonths.map((month) => formatMonth(month)).join(", ");

  return (
    <div className="mb-3">
      <p className="mb-2">
        {span ? `Covers ${span} · ${months}` : "No transactions yet"}
        {missing && <span className="text-body-secondary"> · missing {missing}</span>}
      </p>

      <div className="form-check form-switch mb-1">
        <input
          id={switchId}
          type="checkbox"
          role="switch"
          className="form-check-input"
          checked={account.includeInInsights}
          disabled={switching || (account.matchesLinkedAccount && !account.includeInInsights)}
          onChange={() => onToggle(account)}
        />
        <label htmlFor={switchId} className="form-check-label">
          <strong>Include in insights</strong>
        </label>
      </div>

      {account.matchesLinkedAccount && !account.includeInInsights ? (
        <p className="small text-body-secondary mb-0">
          Matches your linked account ending {account.mask}, which is already counted.
        </p>
      ) : (
        account.monthsCovered < ENOUGH_MONTHS && (
          <p className="small text-body-secondary mb-0">
            Fewer than {ENOUGH_MONTHS} months: insights may be skewed. Import earlier statements for a fuller picture.
          </p>
        )
      )}
    </div>
  );
};

export default StatementsSection;
