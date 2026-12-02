import { useEffect, useState } from "react";
import { Link } from "react-router-dom";
import { ApiError } from "../api/auth";
import {
  changeBlogPost,
  fetchBlogDrafts,
  fetchPublishedPosts,
  type BlogDraft,
  type PublishedPost,
} from "../api/blog";
import MarkdownView from "../components/MarkdownView";
import { formatPostDate } from "./blogFormat";
import "./Blog.css";

type Tab = "drafts" | "published";
type Action = "publish" | "reject" | "unpublish";
type Pending = { id: string; action: Action };

/** Drafts that arrived together, in the order the server listed them (newest batch first). */
const groupByBatch = (drafts: BlogDraft[]) => {
  const batches = new Map<string, BlogDraft[]>();
  for (const draft of drafts) {
    batches.set(draft.batchId, [...(batches.get(draft.batchId) ?? []), draft]);
  }
  return [...batches.values()];
};

/**
 * The admin's review desk for the blog. Each day's pipeline run arrives as a batch of options; publishing one rejects
 * the rest of its batch. Every action takes a second click, because none can be undone from here.
 */
const AdminBlog = () => {
  const [tab, setTab] = useState<Tab>("drafts");
  const [reloadKey, setReloadKey] = useState(0);
  const [drafts, setDrafts] = useState<BlogDraft[] | null>(null);
  const [published, setPublished] = useState<PublishedPost[] | null>(null);
  const [error, setError] = useState("");
  const [notice, setNotice] = useState<{ text: string; slug?: string } | null>(null);
  const [confirming, setConfirming] = useState<Pending | null>(null);
  const [busyId, setBusyId] = useState<string | null>(null);

  useEffect(() => {
    let cancelled = false;
    const load = tab === "drafts"
      ? fetchBlogDrafts().then((list) => !cancelled && setDrafts(list.items))
      : fetchPublishedPosts().then((list) => !cancelled && setPublished(list.items));
    load
      .then(() => {
        if (!cancelled) setError("");
      })
      .catch((err) => {
        if (!cancelled) setError(err instanceof ApiError ? err.message : "Could not load posts. Try again.");
      });
    return () => {
      cancelled = true;
    };
  }, [tab, reloadKey]);

  const switchTab = (next: Tab) => {
    setTab(next);
    setConfirming(null);
    setNotice(null);
  };

  const run = async ({ id, action }: Pending, slug: string) => {
    setBusyId(id);
    setError("");
    setNotice(null);
    try {
      await changeBlogPost(id, action);
      setConfirming(null);
      setNotice(
        action === "publish"
          ? { text: "Published. The other drafts from that day were rejected.", slug }
          : action === "unpublish"
            ? { text: "Taken down. The post is no longer on the site." }
            : { text: "Draft rejected." },
      );
      setReloadKey((key) => key + 1);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "Could not update the post. Try again.");
    } finally {
      setBusyId(null);
    }
  };

  /** A button that asks once more before doing anything. */
  const confirmable = (id: string, action: Action, slug: string, label: string, question: string, danger: boolean) =>
    confirming?.id === id && confirming.action === action ? (
      <span className="d-inline-flex flex-wrap align-items-center gap-2">
        <span className="small fw-semibold">{question}</span>
        <button
          type="button"
          className={`btn btn-sm ${danger ? "btn-danger" : "btn-primary"}`}
          disabled={busyId === id}
          onClick={() => void run({ id, action }, slug)}
        >
          {busyId === id ? "Working…" : `Yes, ${label.toLowerCase()}`}
        </button>
        <button type="button" className="btn btn-sm btn-secondary" disabled={busyId === id} onClick={() => setConfirming(null)}>
          Cancel
        </button>
      </span>
    ) : (
      <button
        type="button"
        className={`btn btn-sm ${danger ? "btn-outline-danger" : "btn-primary"}`}
        disabled={busyId !== null}
        onClick={() => setConfirming({ id, action })}
      >
        {label}
      </button>
    );

  return (
    <div className="card glass-card dashboard-card">
      <div className="card-body">
        <h4 className="mb-1">Blog drafts</h4>
        <p className="card-section-sub mb-3">
          Each daily run sends a few options. Read them, check the sources and the reviewer&apos;s notes, then publish
          one. Nothing reaches the site until you do.
        </p>

        <ul className="nav nav-tabs mb-3">
          <li className="nav-item">
            <button type="button" className={`nav-link ${tab === "drafts" ? "active" : ""}`} onClick={() => switchTab("drafts")}>
              Drafts
            </button>
          </li>
          <li className="nav-item">
            <button
              type="button"
              className={`nav-link ${tab === "published" ? "active" : ""}`}
              onClick={() => switchTab("published")}
            >
              Published
            </button>
          </li>
        </ul>

        {error && (
          <div className="alert alert-danger" role="alert">
            {error}
          </div>
        )}
        {notice && (
          <p className="fw-semibold" role="status">
            {notice.text}{" "}
            {notice.slug && (
              <Link to={`/blog/${notice.slug}`} target="_blank" rel="noopener noreferrer">
                View post
              </Link>
            )}
          </p>
        )}

        {tab === "drafts" ? (
          drafts === null ? (
            <p className="text-body-secondary" role="status">Loading drafts…</p>
          ) : drafts.length === 0 ? (
            <p className="text-body-secondary mb-0">No drafts waiting. The next run will add some.</p>
          ) : (
            groupByBatch(drafts).map((batch) => (
              <section key={batch[0].batchId} className="mb-4">
                <h5 className="mb-2">
                  {formatPostDate(batch[0].createdAt)}{" "}
                  <span className="small text-body-secondary fw-normal">
                    · {batch.length} {batch.length === 1 ? "option" : "options"}
                  </span>
                </h5>
                <div className="row g-3">
                  {batch.map((draft) => (
                    <div key={draft.id} className="col-12 col-xl-4">
                      <article className="glass-card p-3 h-100 d-flex flex-column">
                        <h6 className="fw-bold mb-1">{draft.title}</h6>
                        <p className="small text-body-secondary mb-2">{draft.summary}</p>
                        <p className="small mb-2 text-break">
                          <span className="fw-semibold">URL:</span> /blog/{draft.slug}
                        </p>

                        {draft.reviewNotes && (
                          <div className="small mb-2">
                            <span className="fw-semibold">Reviewer notes</span>
                            <p className="mb-0" style={{ whiteSpace: "pre-wrap" }}>{draft.reviewNotes}</p>
                          </div>
                        )}

                        <div className="small mb-2">
                          <span className="fw-semibold">Sources ({draft.sources.length})</span>
                          <ul className="mb-0 ps-3">
                            {draft.sources.map((source, index) => (
                              <li key={`${index}-${source.url}`} className="text-break">
                                <a href={source.url} target="_blank" rel="noopener noreferrer nofollow">
                                  {source.title}
                                </a>
                              </li>
                            ))}
                          </ul>
                        </div>

                        <details className="mb-3">
                          <summary className="small fw-semibold">Read the full draft</summary>
                          <MarkdownView text={draft.bodyMarkdown} className="mt-2 small" />
                        </details>

                        <div className="mt-auto d-flex flex-wrap gap-2">
                          {confirmable(
                            draft.id,
                            "publish",
                            draft.slug,
                            "Publish",
                            batch.length > 1 ? `Publish and reject the other ${batch.length - 1}?` : "Publish this post?",
                            false,
                          )}
                          {!(confirming?.id === draft.id && confirming.action === "publish") &&
                            confirmable(draft.id, "reject", draft.slug, "Reject", "Reject this draft?", true)}
                        </div>
                      </article>
                    </div>
                  ))}
                </div>
              </section>
            ))
          )
        ) : published === null ? (
          <p className="text-body-secondary" role="status">Loading posts…</p>
        ) : published.length === 0 ? (
          <p className="text-body-secondary mb-0">Nothing published yet.</p>
        ) : (
          <div className="table-responsive">
            <table className="table align-middle mb-0">
              <thead>
                <tr>
                  <th>Title</th>
                  <th>Published</th>
                  <th className="text-end">Action</th>
                </tr>
              </thead>
              <tbody>
                {published.map((post) => (
                  <tr key={post.id}>
                    <td>
                      <Link to={`/blog/${post.slug}`} target="_blank" rel="noopener noreferrer">
                        {post.title}
                      </Link>
                    </td>
                    <td className="text-nowrap">{formatPostDate(post.publishedAt)}</td>
                    <td className="text-end">
                      {confirmable(post.id, "unpublish", post.slug, "Unpublish", "Take this post down?", true)}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </div>
    </div>
  );
};

export default AdminBlog;
