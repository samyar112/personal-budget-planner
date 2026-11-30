import type { ReactNode } from "react";
import { Link, useLocation } from "react-router-dom";

/**
 * A link to a section of the landing page. On "/" it is a plain anchor (instant scroll); from any other public
 * page it routes to "/#id", and Landing scrolls to the section once it has rendered.
 */
const SectionLink = ({ id, className, children }: { id: string; className?: string; children: ReactNode }) => {
  const { pathname } = useLocation();
  return pathname === "/" ? (
    <a className={className} href={`#${id}`}>
      {children}
    </a>
  ) : (
    <Link className={className} to={`/#${id}`}>
      {children}
    </Link>
  );
};

export default SectionLink;
