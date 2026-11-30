import { useState } from "react";
import { ApiError } from "../api/auth";

/** Sends the browser to a Stripe-hosted page (Checkout or the billing portal). */
const useStripeRedirect = (getUrl: () => Promise<string>) => {
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");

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
