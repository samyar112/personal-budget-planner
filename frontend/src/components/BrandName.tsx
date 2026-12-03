import BrandLogo from "./BrandLogo";

export const BRAND_NAME = "VaultBudget AI";
/** Project inbox for support and privacy requests. Public on purpose. */
export const CONTACT_EMAIL = "vaultbudgetai@gmail.com";
/** The user guide, a static PDF in public/. Opened in a new tab so the app or landing page stays put. */
export const USER_GUIDE_URL = "/VaultBudget-AI-User-Guide.pdf";
export const BRAND_TAGLINE ="Your money, in the clear. Your identity, in the vault.";
/** The two halves, in the wordmark's colours: orange first, then green. */
const TAGLINE_CLEAR = "Your money, in the clear.";
const TAGLINE_VAULT = "Your identity, in the vault.";
/**
 * Removes auth keys earlier versions kept in localStorage. Nothing about the session is stored there now; sign-in
 * state lives in memory (AuthProvider). Storage can be blocked, which leaves nothing to clear.
 */
export const clearAuthSession = () => {
  try {
    // The cached display profile.
    localStorage.removeItem("vaultbudget-user");
    // Earlier JWT-in-localStorage work.
    localStorage.removeItem("vaultbudget-auth");
    localStorage.removeItem("vaultbudget-token");
    // The old client-side Google bypass flag.
    localStorage.removeItem("vaultbudget-google-stub");
  } catch {
    // Nothing to clear.
  }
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
