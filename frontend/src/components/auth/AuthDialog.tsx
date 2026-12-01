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
  /** Set while a sign-in or sign-up request runs; the dialog cannot be closed or used meanwhile. */
  const [busyMessage, setBusyMessage] = useState<string | null>(null);
  const busy = busyMessage !== null;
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
    // Chrome closes anyway on a second Escape after a prevented cancel; reopen rather than drop the request.
    if (busy) {
      dialogRef.current?.showModal();
      return;
    }
    onClose();
    openerRef.current?.focus();
    openerRef.current = null;
  };

  return (
    <dialog
      ref={dialogRef}
      className="auth-dialog"
      aria-labelledby={AUTH_DIALOG_TITLE_ID}
      aria-busy={busy}
      onClose={handleClose}
      onCancel={(event) => {
        // Escape. Blocked while a request runs so the sign-in can't be abandoned half way.
        if (busy) event.preventDefault();
      }}
      onClick={(event) => {
        // A click on the dialog element itself, not the card, is a click on the backdrop.
        if (event.target === event.currentTarget && !busy) dialogRef.current?.close();
      }}
    >
      {open && (
        <>
          {/* inert: no clicks, focus or Tab into the card while busy. showModal already blocks the page. */}
          <div inert={busy}>
            <AuthCard
              initialMode={mode}
              notice={notice}
              cooldownUntil={cooldownUntil}
              onRateLimited={setCooldownUntil}
              onBusyChange={setBusyMessage}
              onDismiss={() => dialogRef.current?.close()}
            />
          </div>
          {busy && (
            <div className="auth-dialog__busy" role="status">
              <span className="spinner-border text-primary" aria-hidden="true" />
              <span>{busyMessage}</span>
            </div>
          )}
        </>
      )}
    </dialog>
  );
};

export default AuthDialog;
