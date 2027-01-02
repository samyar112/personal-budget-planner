const PUBLIC_PAGE = /^\/(?:pricing|privacy-policy|blog(?:\/[a-z0-9-]+)?)?\/?$/;

/**
 * Filters what Vercel Analytics may send. Only the public pages listed above are counted; any other page,
 * including one added later, is dropped. The query and hash are always removed, because emailed links carry
 * secret tokens there.
 */
export const publicPageView = <T extends { url: string }>(event: T): T | null => {
  const { origin, pathname } = new URL(event.url);
  return PUBLIC_PAGE.test(pathname) ? { ...event, url: origin + pathname } : null;
};
