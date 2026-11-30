import { useCallback, useEffect, useMemo, useRef, useState, type ReactNode } from "react";
import { ApiError, fetchCurrentUser, SESSION_LOST_EVENT } from "../api/auth";
import { clearAuthSession } from "../components/BrandName";
import { AuthContext, type AuthContextValue, type AuthState } from "./authContext";

/** Shared by every tab of this origin. The only message is "changed": it carries no token or user data. */
const CHANNEL_NAME = "vaultbudget-auth";
const CHANGED = "changed";

/**
 * One app-wide answer to "is this browser signed in?", taken from /api/auth/me. Other tabs announce sign-in and
 * logout over a BroadcastChannel; a tab that hears one asks the server again rather than trusting the message.
 * A 401 the refresh could not fix also triggers a check, which catches idle timeout and deactivation.
 */
const AuthProvider = ({ children }: { children: ReactNode }) => {
  const [state, setState] = useState<AuthState>({ status: "loading" });
  const stateRef = useRef(state);
  useEffect(() => {
    stateRef.current = state;
  }, [state]);
  const checking = useRef<Promise<void> | null>(null);
  const channel = useRef<BroadcastChannel | null>(null);

  const recheck = useCallback(() => {
    // Concurrent triggers share one request.
    if (checking.current) return checking.current;

    checking.current = (async () => {
      try {
        const me = await fetchCurrentUser();
        setState({ status: "signedIn", me });
      } catch (err) {
        // Status 0 is a network failure; any 5xx is the server's problem. Neither says the session is gone.
        if (err instanceof ApiError && (err.status === 0 || err.status >= 500)) {
          // An outage mid-session changes nothing we know; only a first check without an answer is "unreachable".
          if (stateRef.current.status === "loading" || stateRef.current.status === "unreachable") {
            setState({ status: "unreachable", message: err.message });
          }
          return;
        }
        setState({ status: "signedOut" });
      }
    })().finally(() => {
      checking.current = null;
    });

    return checking.current;
  }, []);

  /** For a change that just happened: a request already in flight may have left before it, so ask once more. */
  const freshCheck = useCallback(async () => {
    if (checking.current) await checking.current;
    await recheck();
  }, [recheck]);

  const announce = useCallback(() => {
    channel.current?.postMessage(CHANGED);
  }, []);

  const signedIn = useCallback(async () => {
    await freshCheck();
    announce();
  }, [freshCheck, announce]);

  const signedOut = useCallback(() => {
    setState({ status: "signedOut" });
    announce();
  }, [announce]);

  useEffect(() => {
    // Profiles cached by earlier versions; nothing about the session is kept in storage any more.
    clearAuthSession();
    void recheck();

    // Older browsers without BroadcastChannel still catch up on their next 401.
    if (typeof BroadcastChannel !== "undefined") {
      const ch = new BroadcastChannel(CHANNEL_NAME);
      ch.onmessage = (event) => {
        if (event.data === CHANGED) void freshCheck();
      };
      channel.current = ch;
    }

    // Only a signed-in tab cares; this also stops a signed-out tab's own /me 401 from looping.
    const onSessionLost = () => {
      if (stateRef.current.status === "signedIn") void recheck();
    };
    window.addEventListener(SESSION_LOST_EVENT, onSessionLost);

    return () => {
      channel.current?.close();
      channel.current = null;
      window.removeEventListener(SESSION_LOST_EVENT, onSessionLost);
    };
  }, [recheck, freshCheck]);

  const value = useMemo<AuthContextValue>(
    () => ({ state, recheck, signedIn, signedOut }),
    [state, recheck, signedIn, signedOut],
  );

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
};

export default AuthProvider;
