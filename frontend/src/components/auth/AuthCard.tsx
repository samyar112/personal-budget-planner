import { useEffect, useState } from "react";
import { Link, useNavigate } from "react-router-dom";
import BrandName from "../BrandName";
import { useAuth } from "../../auth/authContext";
import { listenForEmailVerified } from "../../auth/emailVerifiedChannel";
import GoogleSignInButton from "../GoogleSignInButton";
import LoginCodeStep from "../LoginCodeStep";
import { ApiError, googleSignIn, loginUser, registerUser, type LoginChallenge } from "../../api/auth";

export type AuthMode = "login" | "signup";

/** Shared with AuthDialog, which labels itself by this heading. */
export const AUTH_DIALOG_TITLE_ID = "auth-dialog-title";

/** Matches AuthSecurity:LoginWindowSeconds so the UI stops calling /login after 429. */
const LOGIN_RATE_LIMIT_COOLDOWN_MS = 60_000;

type FormState = {
  firstName: string;
  lastName: string;
  email: string;
  password: string;
};

/** Returns which password policy rules the current value satisfies (for the live checklist). */
const getPasswordChecks = (password: string) => ({
  minLength: password.length >= 8,
  hasUpper: /[A-Z]/.test(password),
  hasLower: /[a-z]/.test(password),
  hasNumber: /\d/.test(password),
  hasSpecial: /[^A-Za-z0-9]/.test(password),
});

/** Letters (incl. accents); spaces, hyphens, and apostrophes allowed between name parts. */
const NAME_PATTERN = /^[\p{L}]+(?:[ '\-][\p{L}]+)*$/u;

/** Validates a name field and returns an inline error message, or "" if valid. */
const getNameError = (value: string, label: string) => {
  const trimmed = value.trim();
  if (!trimmed) return `${label} is required.`;
  if (trimmed.length > 50) return `${label} must be 50 characters or less.`;
  if (!NAME_PATTERN.test(trimmed)) {
    return `Enter a valid ${label.toLowerCase()}.`;
  }
  return "";
};

const emptyForm: FormState = {
  firstName: "",
  lastName: "",
  email: "",
  password: "",
};

type FieldErrors = {
  firstName: string;
  lastName: string;
  email: string;
  password: string;
};

const emptyFieldErrors: FieldErrors = {
  firstName: "",
  lastName: "",
  email: "",
  password: "",
};

type AuthCardProps = {
  initialMode: AuthMode;
  /** Why the visitor was sent here, e.g. idle sign-out. */
  notice: string;
  /** Epoch ms until which /login stays paused after a 429. Owned by AuthDialog so it survives close. */
  cooldownUntil: number | null;
  onRateLimited: (until: number) => void;
  /** What the dialog's loading overlay says while a request runs, or null when idle. */
  onBusyChange: (message: string | null) => void;
  /** Close the dialog (the × button). */
  onDismiss: () => void;
};

/**
 * Login / sign-up form, emailed-code step and Google sign-in.
 * Mounted only while the dialog is open, so closing it discards the password and any code step.
 * Sign up → POST /api/auth/register; login → POST /api/auth/login (HttpOnly JWT cookie).
 */
const AuthCard = ({ initialMode, notice, cooldownUntil, onRateLimited, onBusyChange, onDismiss }: AuthCardProps) => {
  const navigate = useNavigate();
  const { signedIn } = useAuth();
  const [isLogin, setIsLogin] = useState(initialMode === "login");
  /** Set after a correct password when a login code was emailed; no cookies exist yet. */
  const [challenge, setChallenge] = useState<LoginChallenge | null>(null);
  const [loading, setLoading] = useState(false);
  const [googleLoading, setGoogleLoading] = useState(false);
  /** Code step's verify request plus the session load and redirect after it. */
  const [codeSubmitting, setCodeSubmitting] = useState(false);
  const [showPassword, setShowPassword] = useState(false);
  const [passwordSubmitted, setPasswordSubmitted] = useState(false);
  const [error, setError] = useState<string>("");
  const [successMessage, setSuccessMessage] = useState<string>("");
  /** True after signup, until the verify link is opened in another tab of this browser. */
  const [awaitingVerification, setAwaitingVerification] = useState(false);
  const [fieldErrors, setFieldErrors] = useState<FieldErrors>(emptyFieldErrors);
  const isLoginCoolingDown =
    isLogin && cooldownUntil !== null && Date.now() < cooldownUntil;
  const isAuthBusy = loading || googleLoading || isLoginCoolingDown;
  const busyMessage =
    loading && !isLogin
      ? "Creating your account..."
      : loading || googleLoading || codeSubmitting
        ? "Signing you in..."
        : null;

  useEffect(() => {
    if (!awaitingVerification) return;
    return listenForEmailVerified(() => {
      setAwaitingVerification(false);
      setError("");
      setSuccessMessage("Email verified. Log in to continue.");
    });
  }, [awaitingVerification]);

  useEffect(() => {
    onBusyChange(busyMessage);
  }, [busyMessage, onBusyChange]);

  // Never leave the dialog locked once the card is gone.
  useEffect(() => () => onBusyChange(null), [onBusyChange]);

  const [form, setForm] = useState<FormState>(emptyForm);

  const passwordChecks = getPasswordChecks(form.password);
  const isPasswordValid = Object.values(passwordChecks).every(Boolean);

  /** Clears all per-field validation messages. */
  const clearFieldErrors = () => setFieldErrors(emptyFieldErrors);

  /** Switches Login ↔ Sign Up and resets form, password visibility, and errors. */
  const switchAuthMode = (nextIsLogin: boolean, options?: { preserveSuccess?: boolean }) => {
    setIsLogin(nextIsLogin);
    setChallenge(null);
    setForm(emptyForm);
    setShowPassword(false);
    setPasswordSubmitted(false);
    setError("");
    if (!options?.preserveSuccess) {
      setSuccessMessage("");
      setAwaitingVerification(false);
    }
    clearFieldErrors();
  };

  /** Updates a form field and clears that field's error as the user types. */
  const handleChange = (e: React.ChangeEvent<HTMLInputElement>) => {
    const { name, value } = e.target;
    setForm((prev) => ({
      ...prev,
      [name]: value,
    }));

    if (name in fieldErrors && fieldErrors[name as keyof FieldErrors]) {
      setFieldErrors((prev) => ({ ...prev, [name]: "" }));
    }
  };

  /**
   * Runs client-side auth validation.
   * Puts errors under each field; returns true only when the form can submit.
   */
  const validate = () => {
    setError("");
    if (!isLogin) setPasswordSubmitted(true);
    const nextErrors: FieldErrors = { ...emptyFieldErrors };
    let isValid = true;

    if (!isLogin) {
      const firstNameError = getNameError(form.firstName, "First name");
      const lastNameError = getNameError(form.lastName, "Last name");

      if (firstNameError) {
        nextErrors.firstName = firstNameError;
        isValid = false;
      }
      if (lastNameError) {
        nextErrors.lastName = lastNameError;
        isValid = false;
      }
    }

    if (!form.email.trim()) {
      nextErrors.email = "Email is required.";
      isValid = false;
    } else if (!/\S+@\S+\.\S+/.test(form.email)) {
      nextErrors.email = "Please enter a valid email address.";
      isValid = false;
    }

    if (!form.password) {
      nextErrors.password = "Password is required.";
      isValid = false;
    } else if (!isLogin && !isPasswordValid) {
      nextErrors.password = "Password does not meet all requirements.";
      isValid = false;
    }

    setFieldErrors(nextErrors);
    return isValid;
  };

  /**
   * The HttpOnly cookies are set by now. Loads the session from the server and tells other tabs, then opens the
   * dashboard. Nothing about the user is kept in browser storage.
   */
  const completeSignIn = async () => {
    await signedIn();
    navigate("/home");
  };

  /** Sends Google's ID token to the API, which verifies it and sets the HttpOnly session cookies. */
  const handleGoogleCredential = async (idToken: string) => {
    setError("");
    setSuccessMessage("");
    clearFieldErrors();
    setGoogleLoading(true);

    try {
      await googleSignIn(idToken);
      await completeSignIn();
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "Google sign-in failed. Please try again.");
    } finally {
      setGoogleLoading(false);
    }
  };

  /**
   * Submits login/sign-up after validation.
   * Sign up → register API; login → login API (sets HttpOnly cookie).
   */
  const handleSubmit: React.FormEventHandler<HTMLFormElement> = async (e) => {
    e.preventDefault();
    setSuccessMessage("");

    // Prevent double-submit and stop calling the API during a rate-limit cooldown.
    if (loading || googleLoading) return;
    if (isLogin && cooldownUntil !== null && Date.now() < cooldownUntil) {
      setError("Too many login attempts. Please try again later.");
      return;
    }

    if (!validate()) return;

    setLoading(true);
    setError("");

    try {
      if (!isLogin) {
        const registeredEmail = form.email.trim();
        await registerUser({
          firstName: form.firstName.trim(),
          lastName: form.lastName.trim(),
          email: registeredEmail,
          password: form.password,
        });

        switchAuthMode(true, { preserveSuccess: true });
        setForm((prev) => ({ ...prev, email: registeredEmail }));
        setAwaitingVerification(true);
        setSuccessMessage(
          `Check ${registeredEmail}. If this is a new account, open the verification link we sent, then log in. If you already have one, the email explains how to get back in.`,
        );
        return;
      }

      const result = await loginUser({
        email: form.email.trim(),
        password: form.password,
      });

      if (result.kind === "challenge") {
        setChallenge(result.challenge);
        return;
      }

      await completeSignIn();
    } catch (err) {
      if (err instanceof ApiError) {
        const hasFieldErrors = Object.keys(err.fieldErrors).length > 0;
        if (hasFieldErrors) {
          // Show under the field only — do not also show the form banner.
          setFieldErrors((prev) => ({
            ...prev,
            ...err.fieldErrors,
          }));
        } else if (err.status === 429 && !isLogin) {
          // The server's 429 body says "login attempts" for every policy; register needs its own wording.
          setError("Too many sign-up attempts. Please wait a few minutes and try again.");
        } else {
          setError(err.message);
        }

        // Only a /login 429 pauses the Login button; register has its own limiter.
        if (err.status === 429 && isLogin) {
          onRateLimited(Date.now() + LOGIN_RATE_LIMIT_COOLDOWN_MS);
        }
      } else {
        setError("Something went wrong. Please try again.");
      }
    } finally {
      setLoading(false);
    }
  };

  return (
    <div className="auth-card glass-card glass-card--strong">
      <button
        type="button"
        className="auth-dialog__close"
        aria-label="Close"
        onClick={onDismiss}
      >
        ×
      </button>
      <h2 id={AUTH_DIALOG_TITLE_ID} className="visually-hidden">
        {isLogin ? "Log in" : "Create account"}
      </h2>
      <div className="text-center mb-3">
        <BrandName layout="stacked" logoSize="sm" showLogo tagline />
      </div>

      {challenge ? (
        <LoginCodeStep
          email={form.email.trim()}
          challenge={challenge}
          onVerified={completeSignIn}
          onSubmittingChange={setCodeSubmitting}
          onCancel={() => {
            setChallenge(null);
            setForm((prev) => ({ ...prev, password: "" }));
          }}
        />
      ) : (
        <>
      <ul className="nav nav-pills nav-fill auth-pills mb-3" role="tablist">
        <li className="nav-item" role="presentation">
          <button
            type="button"
            className={`nav-link w-100 ${isLogin ? "active" : ""}`}
            role="tab"
            aria-selected={isLogin}
            onClick={() => switchAuthMode(true)}
          >
            Login
          </button>
        </li>
        <li className="nav-item" role="presentation">
          <button
            type="button"
            className={`nav-link w-100 ${!isLogin ? "active" : ""}`}
            role="tab"
            aria-selected={!isLogin}
            onClick={() => switchAuthMode(false)}
          >
            Sign Up
          </button>
        </li>
      </ul>

      <form onSubmit={handleSubmit} noValidate>
        {!isLogin && (
          <div className="row g-2 mb-3">
            <div className="col-6">
              <label htmlFor="firstName" className="form-label">
                First Name
              </label>
              <input
                id="firstName"
                name="firstName"
                type="text"
                className={`form-control${fieldErrors.firstName ? " is-invalid" : ""}`}
                placeholder="Jane"
                autoComplete="given-name"
                maxLength={50}
                aria-invalid={Boolean(fieldErrors.firstName)}
                value={form.firstName}
                onChange={handleChange}
              />
              {fieldErrors.firstName && (
                <div className="field-error">{fieldErrors.firstName}</div>
              )}
            </div>
            <div className="col-6">
              <label htmlFor="lastName" className="form-label">
                Last Name
              </label>
              <input
                id="lastName"
                name="lastName"
                type="text"
                className={`form-control${fieldErrors.lastName ? " is-invalid" : ""}`}
                placeholder="Smith"
                autoComplete="family-name"
                maxLength={50}
                aria-invalid={Boolean(fieldErrors.lastName)}
                value={form.lastName}
                onChange={handleChange}
              />
              {fieldErrors.lastName && (
                <div className="field-error">{fieldErrors.lastName}</div>
              )}
            </div>
          </div>
        )}

        <div className="mb-3">
          <label htmlFor="email" className="form-label">
            Email
          </label>
          <input
            id="email"
            name="email"
            type="email"
            className={`form-control${fieldErrors.email ? " is-invalid" : ""}`}
            placeholder="you@example.com"
            autoComplete="email"
            aria-invalid={Boolean(fieldErrors.email)}
            aria-describedby={fieldErrors.email ? "email-error" : undefined}
            value={form.email}
            onChange={handleChange}
          />
          {fieldErrors.email && (
            <div id="email-error" className="field-error">
              {fieldErrors.email}
            </div>
          )}
        </div>

        <div className="mb-3">
          <label htmlFor="password" className="form-label">
            Password
          </label>
          <div className="password-field">
            <input
              id="password"
              name="password"
              type={showPassword ? "text" : "password"}
              className={`form-control${fieldErrors.password ? " is-invalid" : ""}`}
              placeholder="••••••••"
              autoComplete={isLogin ? "current-password" : "new-password"}
              aria-invalid={Boolean(fieldErrors.password)}
              value={form.password}
              onChange={handleChange}
            />
            <button
              type="button"
              className="password-field__toggle"
              onClick={() => setShowPassword((visible) => !visible)}
              aria-label={showPassword ? "Hide password" : "Show password"}
            >
              {showPassword ? "Hide" : "Show"}
            </button>
          </div>

          {fieldErrors.password && (
            <div className="field-error">{fieldErrors.password}</div>
          )}

          {!isLogin && (
            <ul
              className={`password-checklist${passwordSubmitted ? " is-validated" : ""}`}
              aria-live="polite"
            >
              <li className={passwordChecks.minLength ? "is-met" : ""}>
                At least 8 characters
              </li>
              <li className={passwordChecks.hasUpper ? "is-met" : ""}>
                One uppercase letter
              </li>
              <li className={passwordChecks.hasLower ? "is-met" : ""}>
                One lowercase letter
              </li>
              <li className={passwordChecks.hasNumber ? "is-met" : ""}>
                One number
              </li>
              <li className={passwordChecks.hasSpecial ? "is-met" : ""}>
                One special character
              </li>
            </ul>
          )}
        </div>

        {notice && !error && !successMessage && (
          <div className="alert alert-info py-2 mb-3" role="status">
            {notice}
          </div>
        )}

        {successMessage && (
          <div className="alert alert-success py-2 mb-3" role="status">
            {successMessage}
          </div>
        )}

        {error && (
          <div className="alert alert-danger py-2 mb-3" role="alert">
            {error}
          </div>
        )}

        {isLogin && (
          <div className="text-end mb-3">
            <Link to="/forgot-password" className="small text-primary text-decoration-none">
              Forgot password?
            </Link>
          </div>
        )}

        <button
          type="submit"
          className="btn btn-primary w-100 text-nav"
          disabled={isAuthBusy}
        >
          {loading
            ? "Processing..."
            : isLoginCoolingDown
              ? "Try again shortly"
              : isLogin
                ? "Login to Dashboard"
                : "Create Account"}
        </button>

        <div className="auth-divider" role="separator" aria-label="or">
          <span>or</span>
        </div>

        <GoogleSignInButton
          disabled={isAuthBusy}
          onCredential={(idToken) => void handleGoogleCredential(idToken)}
          onError={(message) => {
            setGoogleLoading(false);
            setError(message);
          }}
        />

        {googleLoading && (
          <p className="text-center text-body-secondary small mt-2 mb-0">
            Connecting to Google...
          </p>
        )}

      </form>
        </>
      )}

      <div className="auth-privacy mt-3">
        🔒 Your data is minimized before AI processing.{" "}
        {/* New tab, so a half-filled form isn't lost. */}
        <Link to="/privacy-policy" target="_blank" rel="noreferrer" className="text-primary">
          Privacy policy
        </Link>
      </div>
    </div>
  );
};

export default AuthCard;
