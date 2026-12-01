import { useState } from "react";
import { useOutletContext } from "react-router-dom";
import AccountsSection from "../components/AccountsSection";
import StatementsSection from "../components/StatementsSection";
import type { AppAccess } from "../components/AppLayout";
import { SubscribeCard } from "../components/Subscription";

/**
 * The one place to add data: linked banks first, then imported statements. Also the landing page for an
 * expired trial: subscribe, or see and disconnect banks.
 */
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
      {!locked && <StatementsSection onChanged={() => setReloadKey((key) => key + 1)} />}
    </>
  );
};

export default Accounts;
