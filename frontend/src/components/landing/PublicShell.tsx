import { useState, type ReactNode } from "react";
import AmbientBackground from "../AmbientBackground";
import AuthDialog from "../auth/AuthDialog";
import type { AuthMode } from "../auth/AuthCard";
import PublicFooter from "./PublicFooter";
import PublicNav from "./PublicNav";
import "../../pages/Landing.css";

/** Public header, footer and the sign-in dialog they open, around a public page's content. */
const PublicShell = ({ children }: { children: ReactNode }) => {
  const [authOpen, setAuthOpen] = useState(false);
  const [authMode, setAuthMode] = useState<AuthMode>("signup");

  const openAuth = (mode: AuthMode) => {
    setAuthMode(mode);
    setAuthOpen(true);
  };

  return (
    <div className="landing-page">
      <AmbientBackground />
      <PublicNav onOpenAuth={openAuth} />
      <main>{children}</main>
      <PublicFooter onOpenAuth={openAuth} />
      <AuthDialog open={authOpen} mode={authMode} notice="" onClose={() => setAuthOpen(false)} />
    </div>
  );
};

export default PublicShell;
