import BrandLogo from "./BrandLogo";

export const BRAND_NAME = "VaultBudget AI";
/** Project inbox for support and privacy requests. Public on purpose. */
export const CONTACT_EMAIL = "vaultbudgetai@gmail.com";
export const BRAND_TAGLINE = "Your money, in the clear. Your identity, in the vault.";
/** The two halves, in the wordmark's colours: orange first, then green. */
const TAGLINE_CLEAR = "Your money, in the clear.";
const TAGLINE_VAULT = "Your identity, in the vault.";
/** UX-only cache (display name). Not used for API authorization. */
export const AUTH_USER_STORAGE_KEY = "vaultbudget-user";

/** Clears the client-side cached display profile. */
export const clearAuthSession = () => {
  localStorage.removeItem(AUTH_USER_STORAGE_KEY);
  // Remove legacy keys from earlier JWT-in-localStorage work.
  localStorage.removeItem("vaultbudget-auth");
  localStorage.removeItem("vaultbudget-token");
  // The old client-side Google bypass flag; clears it from browsers that still have it.
  localStorage.removeItem("vaultbudget-google-stub");
};

type BrandNameProps = {
  className?: string;
  showLogo?: boolean;
  logoSize?: "sm" | "md" | "lg" | "xl";
  layout?: "inline" | "stacked";
  /** Show the tagline in small italics underneath the logo and name. */
  tagline?: boolean;
};

const BrandName = ({
  className,
  showLogo = true,
  logoSize = "sm",
  layout = "inline",
  tagline = false,
}: BrandNameProps) => {
  const name = (
  <span
    className={[
      "brand-name",
      showLogo ? `brand-name--${layout}` : "",
      className,
    ]
      .filter(Boolean)
      .join(" ")}
  >
    {showLogo && <BrandLogo size={logoSize} className="brand-name__logo" />}
    <span className="brand-name__text">
      <span className="brand-name__title">VaultBudget</span>{" "}
      <span className="brand-name__ai">AI</span>
    </span>
  </span>
  );

  if (!tagline) return name;

  return (
    <span className={`brand-lockup${layout === "stacked" ? " brand-lockup--stacked" : ""}`}>
      {name}
      <span className="brand-name__tagline" aria-label={BRAND_TAGLINE}>
        <span className="brand-name__tagline-clear">{TAGLINE_CLEAR}</span>{" "}
        <span className="brand-name__tagline-vault">{TAGLINE_VAULT}</span>
      </span>
    </span>
  );
};

export default BrandName;
