/** "December 1, 2026" in the reader's locale. */
export const formatPostDate = (iso: string) =>
  new Date(iso).toLocaleDateString(undefined, { year: "numeric", month: "long", day: "numeric" });
