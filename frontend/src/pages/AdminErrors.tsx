import { Fragment, useEffect, useState } from "react";
import { ApiError } from "../api/auth";
import { fetchAdminErrors, type AdminErrorList } from "../api/admin";

const PAGE_SIZE = 50;

/** Unhandled server errors from the A7 log, newest first. Read-only: rows age out after 30 days. */
const AdminErrors = () => {
  const [page, setPage] = useState(1);
  const [list, setList] = useState<AdminErrorList | null>(null);
  const [error, setError] = useState("");
  // Loading is derived: a request is in flight until its page has been answered.
  const [loadedPage, setLoadedPage] = useState(0);
  const [openId, setOpenId] = useState<string | null>(null);

  const loading = loadedPage !== page;

  useEffect(() => {
    let cancelled = false;
    fetchAdminErrors({ page, pageSize: PAGE_SIZE })
      .then((result) => {
        if (cancelled) return;
        setList(result);
        setError("");
      })
      .catch((err) => {
        if (cancelled) return;
        setError(err instanceof ApiError ? err.message : "Could not load the error log. Please try again.");
      })
      .finally(() => {
        if (!cancelled) setLoadedPage(page);
      });

    return () => {
      cancelled = true;
    };
  }, [page]);

  const goTo = (next: number) => {
    setOpenId(null);
    setPage(next);
  };

  const totalPages = list ? Math.max(1, Math.ceil(list.total / list.pageSize)) : 1;

  return (
    <div className="card glass-card dashboard-card">
      <div className="card-body">
        <h4 className="mb-1">Errors</h4>
        <p className="card-section-sub mb-3">
          Unhandled server errors from the last 30 days. Paths only: query strings are never stored. Click a row
          for its stack trace.
        </p>

        {error && (
          <div className="alert alert-danger" role="alert">
            {error}
          </div>
        )}

        <div className="table-responsive">
          <table className="table align-middle">
            <thead>
              <tr>
                <th>Time</th>
                <th>Request</th>
                <th>Status</th>
                <th>Exception</th>
                <th>Message</th>
                <th>User</th>
              </tr>
            </thead>
            <tbody>
              {loading && !list && (
                <tr>
                  <td colSpan={6}>Loading…</td>
                </tr>
              )}
              {list?.items.length === 0 && (
                <tr>
                  <td colSpan={6}>No errors in the last 30 days.</td>
                </tr>
              )}
              {list?.items.map((entry) => {
                const open = openId === entry.id;
                return (
                  <Fragment key={entry.id}>
                    <tr
                      role="button"
                      aria-expanded={open}
                      onClick={() => setOpenId(open ? null : entry.id)}
                    >
                      <td className="text-nowrap">{new Date(entry.occurredAt).toLocaleString()}</td>
                      <td className="text-break">
                        <code>{entry.method}</code> {entry.path}
                      </td>
                      <td>{entry.statusCode}</td>
                      {/* Namespace dropped for the table; the full type is in the stack trace. */}
                      <td className="text-break">{entry.exceptionType.split(".").pop()}</td>
                      <td className="text-break">{entry.message}</td>
                      <td className="small text-body-secondary">{entry.userId ?? "Anonymous"}</td>
                    </tr>
                    {open && (
                      <tr>
                        <td colSpan={6}>
                          <div className="small mb-2">
                            <strong>Trace id</strong> <code>{entry.traceId}</code>
                          </div>
                          <pre className="small mb-0" style={{ whiteSpace: "pre-wrap", maxHeight: 400 }}>
                            {entry.exceptionType}
                            {"\n"}
                            {entry.stackTrace}
                          </pre>
                        </td>
                      </tr>
                    )}
                  </Fragment>
                );
              })}
            </tbody>
          </table>
        </div>

        {list && list.total > 0 && (
          <div className="d-flex justify-content-between align-items-center">
            <span className="small text-body-secondary">
              {list.total} {list.total === 1 ? "error" : "errors"} · page {page} of {totalPages}
            </span>
            <span className="d-inline-flex gap-2">
              <button
                type="button"
                className="btn btn-sm btn-secondary"
                disabled={page <= 1 || loading}
                onClick={() => goTo(page - 1)}
              >
                Previous
              </button>
              <button
                type="button"
                className="btn btn-sm btn-secondary"
                disabled={page >= totalPages || loading}
                onClick={() => goTo(page + 1)}
              >
                Next
              </button>
            </span>
          </div>
        )}
      </div>
    </div>
  );
};

export default AdminErrors;
