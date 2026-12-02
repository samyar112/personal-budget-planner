/**
 * Lets the /verify-email tab hand back to the tab the user signed up in.
 * Kept apart from AuthProvider's channel: these messages change wording only, never the session,
 * so they carry no email or token and a listener trusts them for nothing more than that.
 */
const CHANNEL_NAME = "vaultbudget-email-verified";
const VERIFIED = "email-verified";
const ACK = "email-verified-ack";

/**
 * Tells other tabs the email was just verified. Resolves true if one answers within the timeout,
 * meaning the user has a tab to go back to.
 */
export const announceEmailVerified = (timeoutMs = 500): Promise<boolean> => {
  if (typeof BroadcastChannel === "undefined") return Promise.resolve(false);

  const channel = new BroadcastChannel(CHANNEL_NAME);
  return new Promise((resolve) => {
    const finish = (answered: boolean) => {
      clearTimeout(timer);
      channel.close();
      resolve(answered);
    };
    const timer = setTimeout(() => finish(false), timeoutMs);
    channel.onmessage = (event) => {
      if (event.data === ACK) finish(true);
    };
    channel.postMessage(VERIFIED);
  });
};

/** Calls onVerified when another tab reports a verification, and answers it. Returns the cleanup. */
export const listenForEmailVerified = (onVerified: () => void): (() => void) => {
  if (typeof BroadcastChannel === "undefined") return () => {};

  const channel = new BroadcastChannel(CHANNEL_NAME);
  channel.onmessage = (event) => {
    if (event.data !== VERIFIED) return;
    channel.postMessage(ACK);
    onVerified();
  };
  return () => channel.close();
};
