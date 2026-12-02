import { ApiError, apiFetch } from "./auth";

export type BlogSource = { title: string; url: string };

/** One post in the public list. ISO `publishedAt`. */
export type BlogPostSummary = { slug: string; title: string; summary: string; publishedAt: string };

export type BlogPostList = { items: BlogPostSummary[]; page: number; pageSize: number; total: number };

/** A published post. `bodyMarkdown` is untrusted text: render it only through MarkdownView. */
export type BlogPost = {
  slug: string;
  title: string;
  summary: string;
  bodyMarkdown: string;
  sources: BlogSource[];
  publishedAt: string;
};

/** A pipeline draft as the admin sees it. Drafts submitted together share a `batchId`. */
export type BlogDraft = {
  id: string;
  batchId: string;
  slug: string;
  title: string;
  summary: string;
  bodyMarkdown: string;
  sources: BlogSource[];
  reviewNotes: string | null;
  createdAt: string;
};

export type BlogDraftList = { items: BlogDraft[]; page: number; pageSize: number; total: number };

export type PublishedPost = { id: string; slug: string; title: string; publishedAt: string };

export type PublishedPostList = { items: PublishedPost[]; page: number; pageSize: number; total: number };

async function messageFrom(response: Response, fallback: string): Promise<string> {
  try {
    const body = (await response.json()) as { message?: unknown };
    return typeof body.message === "string" ? body.message : fallback;
  } catch {
    return fallback;
  }
}

/** Published posts, newest first. Open to everyone. */
export async function fetchBlogPosts(page: number, pageSize = 12): Promise<BlogPostList> {
  const response = await apiFetch(`/api/blog?page=${page}&pageSize=${pageSize}`);
  if (response.ok) {
    return (await response.json()) as BlogPostList;
  }

  throw new ApiError("Could not load the blog. Try again.", response.status);
}

/** One published post, or null when there is none by that slug (drafts and taken-down posts included). */
export async function fetchBlogPost(slug: string): Promise<BlogPost | null> {
  const response = await apiFetch(`/api/blog/${encodeURIComponent(slug)}`);
  if (response.ok) {
    return (await response.json()) as BlogPost;
  }

  if (response.status === 404) {
    return null;
  }

  throw new ApiError("Could not load this post. Try again.", response.status);
}

/** Drafts awaiting a decision, newest batch first. Admin only. */
export async function fetchBlogDrafts(): Promise<BlogDraftList> {
  const response = await apiFetch("/api/admin/blog/drafts?pageSize=100");
  if (response.ok) {
    return (await response.json()) as BlogDraftList;
  }

  throw new ApiError(await messageFrom(response, "Could not load drafts. Try again."), response.status);
}

/** Live posts, newest first. Admin only. */
export async function fetchPublishedPosts(): Promise<PublishedPostList> {
  const response = await apiFetch("/api/admin/blog/published?pageSize=100");
  if (response.ok) {
    return (await response.json()) as PublishedPostList;
  }

  throw new ApiError(await messageFrom(response, "Could not load published posts. Try again."), response.status);
}

/**
 * Publishes a draft (rejecting the rest of its batch), rejects one draft, or takes a live post down. A 409 carries
 * the server's reason, such as the batch already having a published post.
 */
export async function changeBlogPost(id: string, action: "publish" | "reject" | "unpublish"): Promise<void> {
  const response = await apiFetch(`/api/admin/blog/${id}/${action}`, { method: "POST" });
  if (response.ok) {
    return;
  }

  throw new ApiError(await messageFrom(response, `Could not ${action} the post. Try again.`), response.status);
}
