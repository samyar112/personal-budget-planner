import { useEffect, useState } from "react";
import { ApiError } from "../api/auth";

/** Sends the browser to a Stripe-hosted page (Checkout or the billing portal). */
const useStripeRedirect = (getUrl: () => Promise<string>) => {
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");

  // Back from Stripe, the browser can restore this page from its back/forward cache exactly as it was left:
  // still busy, with no remount. pageshow with `persisted` is the only signal that happened.
  useEffect(() => {
    const onPageShow = (event: PageTransitionEvent) => {
      if (event.persisted) setBusy(false);
    };
    window.addEventListener("pageshow", onPageShow);
    return () => window.removeEventListener("pageshow", onPageShow);
  }, []);

  const go = async () => {
    setBusy(true);
    setError("");
    try {
      window.location.assign(await getUrl());
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "Something went wrong. Try again.");
      setBusy(false);
    }
  };

  return { busy, error, go };
};

export default useStripeRedirect;
