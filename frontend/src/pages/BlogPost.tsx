import { useEffect, useState } from "react";
import { Link, useLocation, useParams } from "react-router-dom";
import { ApiError } from "../api/auth";
import { fetchBlogPost, type BlogPost as Post } from "../api/blog";
import { BRAND_NAME } from "../components/BrandName";
import MarkdownView from "../components/MarkdownView";
import PublicShell from "../components/landing/PublicShell";
import { formatPostDate } from "./blogFormat";
import "./Blog.css";

type Loaded = { slug: string; post: Post | null; error: string };

/** One published post with its sources. Drafts and taken-down posts read as "not available", like an unknown slug. */
const BlogPost = () => {
  const { slug = "" } = useParams();
  const location = useLocation();
  const [loaded, setLoaded] = useState<Loaded | null>(null);
  const current = loaded?.slug === slug ? loaded : null;

  useEffect(() => {
    let cancelled = false;
    fetchBlogPost(slug)
      .then((post) => {
        if (!cancelled) setLoaded({ slug, post, error: "" });
      })
      .catch((err) => {
        if (!cancelled) {
          setLoaded({ slug, post: null, error: err instanceof ApiError ? err.message : "Could not load this post." });
        }
      });
    return () => {
      cancelled = true;
    };
  }, [slug]);

  const back = (
    <Link to="/blog" state={location.state} className="blog-post__back">
      ← All posts
    </Link>
  );

  return (
    <PublicShell>
      <div className="container blog-post">
        {back}
        {!current ? (
          <p className="text-body-secondary py-5" role="status">
            Loading…
          </p>
        ) : current.error ? (
          <div className="alert alert-danger mt-4" role="alert">
            {current.error}
          </div>
        ) : !current.post ? (
          <div className="py-5">
            <h1 className="blog-post__title">This post isn&apos;t available</h1>
            <p className="text-body-secondary">It may have been taken down, or the link may be wrong.</p>
          </div>
        ) : (
          <article>
            <header className="blog-post__header">
              <time className="blog-card__date" dateTime={current.post.publishedAt}>
                {formatPostDate(current.post.publishedAt)}
              </time>
              <h1 className="blog-post__title">{current.post.title}</h1>
              <p className="blog-post__lead">{current.post.summary}</p>
            </header>

            <MarkdownView text={current.post.bodyMarkdown} />

            <section className="blog-post__sources" aria-labelledby="sources-title">
              <h2 id="sources-title" className="blog-post__sources-title">
                Sources
              </h2>
              <ol className="mb-0">
                {current.post.sources.map((source, index) => (
                  <li key={`${index}-${source.url}`}>
                    {/* The API accepts only https links, so this is never a script URL. */}
                    <a href={source.url} target="_blank" rel="noopener noreferrer nofollow">
                      {source.title}
                    </a>
                  </li>
                ))}
              </ol>
            </section>

            <p className="blog-post__disclaimer small">
              This article is general information, not financial, investment, tax or legal advice. It was drafted
              with AI assistance and reviewed by the {BRAND_NAME} team before publishing. For decisions about your
              situation, talk to a qualified professional.
            </p>
          </article>
        )}
      </div>
    </PublicShell>
  );
};

export default BlogPost;
