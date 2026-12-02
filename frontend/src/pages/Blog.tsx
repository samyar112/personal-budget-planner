import { useEffect, useState } from "react";
import { Link, useLocation } from "react-router-dom";
import { ApiError } from "../api/auth";
import { fetchBlogPosts, type BlogPostList } from "../api/blog";
import PublicShell from "../components/landing/PublicShell";
import { formatPostDate } from "./blogFormat";
import "./Blog.css";

const PAGE_SIZE = 12;

/** Public list of published posts. Signed-in readers arrive from the sidebar; their way back rides in the route state. */
const Blog = () => {
  const location = useLocation();
  const [page, setPage] = useState(1);
  const [list, setList] = useState<BlogPostList | null>(null);
  const [error, setError] = useState("");
  const [loadedPage, setLoadedPage] = useState(0);
  const loading = loadedPage !== page;

  useEffect(() => {
    let cancelled = false;
    fetchBlogPosts(page, PAGE_SIZE)
      .then((result) => {
        if (cancelled) return;
        setList(result);
        setError("");
      })
      .catch((err) => {
        if (!cancelled) setError(err instanceof ApiError ? err.message : "Could not load the blog. Try again.");
      })
      .finally(() => {
        if (!cancelled) setLoadedPage(page);
      });
    return () => {
      cancelled = true;
    };
  }, [page]);

  const totalPages = list ? Math.max(1, Math.ceil(list.total / list.pageSize)) : 1;

  return (
    <PublicShell>
      <section className="blog-hero">
        <div className="container text-center">
          <span className="landing-eyebrow mb-2">Blog</span>
          <h1 className="blog-hero__title">Money, made a little simpler</h1>
          <p className="text-body-secondary blog-hero__sub">
            Plain-language guides to budgeting, saving and debt, each with its sources.
          </p>
        </div>
      </section>

      <section className="container blog-list">
        {error && (
          <div className="alert alert-danger" role="alert">
            {error}
          </div>
        )}

        {loading && !list ? (
          <p className="text-center text-body-secondary py-5" role="status">
            Loading posts…
          </p>
        ) : list && list.items.length === 0 ? (
          <p className="text-center text-body-secondary py-5">No posts yet. Check back soon.</p>
        ) : (
          <div className="blog-list__grid">
            {list?.items.map((post) => (
              <article key={post.slug} className="glass-card blog-card">
                <time className="blog-card__date" dateTime={post.publishedAt}>
                  {formatPostDate(post.publishedAt)}
                </time>
                <h2 className="blog-card__title">
                  {/* Keeps the signed-in reader's way back to the app. */}
                  <Link to={`/blog/${post.slug}`} state={location.state} className="stretched-link">
                    {post.title}
                  </Link>
                </h2>
                <p className="blog-card__summary mb-0">{post.summary}</p>
              </article>
            ))}
          </div>
        )}

        {totalPages > 1 && (
          <div className="d-flex justify-content-center align-items-center gap-3 mt-4">
            <button
              type="button"
              className="btn btn-sm btn-secondary"
              disabled={page <= 1 || loading}
              onClick={() => setPage((current) => current - 1)}
            >
              Newer
            </button>
            <span className="small text-body-secondary">
              Page {page} of {totalPages}
            </span>
            <button
              type="button"
              className="btn btn-sm btn-secondary"
              disabled={page >= totalPages || loading}
              onClick={() => setPage((current) => current + 1)}
            >
              Older
            </button>
          </div>
        )}
      </section>
    </PublicShell>
  );
};

export default Blog;
