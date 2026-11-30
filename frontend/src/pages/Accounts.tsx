import { useState } from "react";
import { useOutletContext } from "react-router-dom";
import AccountsSection from "../components/AccountsSection";
import type { AppAccess } from "../components/AppLayout";
import { SubscribeCard } from "../components/Subscription";

/** Also the landing page for an expired trial: subscribe, or see and disconnect banks. */
const Accounts = () => {
  const [reloadKey, setReloadKey] = useState(0);
  const { locked, refreshAccess } = useOutletContext<AppAccess>();
  return (
    <>
      {locked && <SubscribeCard onRecheck={refreshAccess} />}
      <AccountsSection
        reloadKey={reloadKey}
        onChanged={() => setReloadKey((key) => key + 1)}
        locked={locked}
      />
    </>
  );
};

export default Accounts;
