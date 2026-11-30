import { createContext, useContext } from "react";
import type { MeResult } from "../api/auth";

/**
 * What the server last said about this browser's session. Held in memory only, never in browser storage, and
 * used only to choose what to show: the API enforces access itself.
 */
export type AuthState =
  | { status: "loading" }
  | { status: "signedIn"; me: MeResult }
  | { status: "signedOut" }
  /** The first check could not reach the server. Not the same as signed out. */
  | { status: "unreachable"; message: string };

export type AuthContextValue = {
  state: AuthState;
  /** Asks /api/auth/me again and updates this tab only. */
  recheck: () => Promise<void>;
  /** After sign-in: updates this tab from the server, then tells the other tabs. */
  signedIn: () => Promise<void>;
  /** After logout or deletion: marks this tab signed out at once, then tells the other tabs. */
  signedOut: () => void;
};

export const AuthContext = createContext<AuthContextValue | null>(null);

export const useAuth = (): AuthContextValue => {
  const value = useContext(AuthContext);
  if (!value) throw new Error("useAuth must be used inside AuthProvider.");
  return value;
};

/** The signed-in user, for components that only render behind RequireAuth. */
export const useCurrentUser = (): MeResult => {
  const { state } = useAuth();
  if (state.status !== "signedIn") throw new Error("useCurrentUser must be used behind RequireAuth.");
  return state.me;
};
