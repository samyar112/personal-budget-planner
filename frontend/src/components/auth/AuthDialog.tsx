import { useEffect, useRef, useState } from "react";
import AuthCard, { AUTH_DIALOG_TITLE_ID, type AuthMode } from "./AuthCard";

type AuthDialogProps = {
  open: boolean;
  /** Which tab the card starts on each time the dialog opens. */
  mode: AuthMode;
  notice: string;
  /** Called for every close: Escape, the × button, a backdrop click. */
  onClose: () => void;
};

/**
 * Native <dialog> shell around AuthCard. showModal() supplies focus trapping, Escape and the backdrop.
 * The `open` prop is the single source of truth; the effect below mirrors it onto the element.
 */
const AuthDialog = ({ open, mode, notice, onClose }: AuthDialogProps) => {
  const dialogRef = useRef<HTMLDialogElement>(null);
  /** Element focused when the dialog opened, so focus can return to it. */
  const openerRef = useRef<HTMLElement | null>(null);
  /** Login pause after a 429. Lives here, not in AuthCard, so closing and reopening can't skip it. */
  const [cooldownUntil, setCooldownUntil] = useState<number | null>(null);

  useEffect(() => {
    const dialog = dialogRef.current;
    if (!dialog) return;
    if (open && !dialog.open) {
      openerRef.current = document.activeElement instanceof HTMLElement ? document.activeElement : null;
      dialog.showModal();
      dialog.querySelector<HTMLInputElement>("input")?.focus();
    } else if (!open && dialog.open) {
      dialog.close();
    }
  }, [open]);

  useEffect(() => {
    if (cooldownUntil === null) return;
    const timerId = window.setTimeout(() => setCooldownUntil(null), Math.max(0, cooldownUntil - Date.now()));
    return () => window.clearTimeout(timerId);
  }, [cooldownUntil]);

  const handleClose = () => {
    onClose();
    openerRef.current?.focus();
    openerRef.current = null;
  };

  return (
    <dialog
      ref={dialogRef}
      className="auth-dialog"
      aria-labelledby={AUTH_DIALOG_TITLE_ID}
      onClose={handleClose}
      onClick={(event) => {
        // A click on the dialog element itself, not the card, is a click on the backdrop.
        if (event.target === event.currentTarget) dialogRef.current?.close();
      }}
    >
      {open && (
        <AuthCard
          initialMode={mode}
          notice={notice}
          cooldownUntil={cooldownUntil}
          onRateLimited={setCooldownUntil}
          onDismiss={() => dialogRef.current?.close()}
        />
      )}
    </dialog>
  );
};

export default AuthDialog;
