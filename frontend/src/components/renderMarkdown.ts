import { Marked } from "marked";
import DOMPurify from "dompurify";

/**
 * The only place Markdown becomes HTML. Blog posts are written by AI agents reading the web, so the text is
 * untrusted and gets three layers:
 * 1. `marked` escapes raw HTML in the Markdown and drops images (tracking pixels, off-site content), keeping alt text.
 * 2. DOMPurify keeps only a short list of text tags, and only https links.
 * 3. Links open in a new tab with no referrer and no ranking credit for the target.
 */

const escapeHtml = (text: string) =>
  text.replace(/[&<>"']/g, (char) => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" })[char]!);

const markdown = new Marked({
  gfm: true,
  async: false,
  renderer: {
    html: ({ text }) => escapeHtml(text),
    image: ({ text }) => escapeHtml(text),
  },
});

const ALLOWED_TAGS = [
  "p", "h2", "h3", "h4", "ul", "ol", "li", "strong", "em", "del", "a", "blockquote",
  "code", "pre", "hr", "br", "table", "thead", "tbody", "tr", "th", "td",
];

DOMPurify.addHook("afterSanitizeAttributes", (node) => {
  if (node.tagName === "A") {
    node.setAttribute("target", "_blank");
    node.setAttribute("rel", "noopener noreferrer nofollow");
  }
});

export function renderMarkdown(text: string): string {
  const html = markdown.parse(text) as string;
  return DOMPurify.sanitize(html, {
    ALLOWED_TAGS,
    ALLOWED_ATTR: ["href", "title", "target", "rel"],
    ALLOWED_URI_REGEXP: /^https:\/\//i,
  });
}
