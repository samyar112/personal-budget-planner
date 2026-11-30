import { useEffect } from "react";
import { useLocation } from "react-router-dom";
import { scrollToTop } from "./scrollTop";

/**
 * A single-page app keeps the old scroll position when the page changes. This starts each new page at the top.
 * Keyed on the path and hash only, so a filter that changes the query string does not jump the page; an address
 * with a section (/#features) is left to that section's own scroll.
 */
const ScrollToTop = () => {
  const { pathname, hash } = useLocation();

  useEffect(() => {
    if (!hash) scrollToTop();
  }, [pathname, hash]);

  return null;
};

export default ScrollToTop;
