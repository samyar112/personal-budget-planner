import { useMemo } from "react";
import { renderMarkdown } from "./renderMarkdown";

/** Renders untrusted Markdown. All the safety lives in renderMarkdown. */
const MarkdownView = ({ text, className = "" }: { text: string; className?: string }) => {
  const html = useMemo(() => renderMarkdown(text), [text]);
  // Safe only because renderMarkdown sanitises; never pass anything else here.
  return <div className={`blog-prose ${className}`} dangerouslySetInnerHTML={{ __html: html }} />;
};

export default MarkdownView;
