import { Link } from "react-router-dom";
import BrandName, { BRAND_NAME, CONTACT_EMAIL } from "../components/BrandName";
import "./PrivacyPolicy.css";

/**
 * Public privacy policy. Every statement here describes what the code does today; when the
 * data model, a provider or a cookie changes, this page and EFFECTIVE_DATE change with it.
 */

const EFFECTIVE_DATE = "November 30, 2026";

const ContactLink = () => <a href={`mailto:${CONTACT_EMAIL}`}>{CONTACT_EMAIL}</a>;

const SECTIONS = [
  { id: "collect", title: "Information we collect" },
  { id: "use", title: "How we use it" },
  { id: "ai", title: "AI tips and your privacy" },
  { id: "share", title: "Who we share it with" },
  { id: "cookies", title: "Cookies and local storage" },
  { id: "retention", title: "How long we keep it" },
  { id: "security", title: "How we protect it" },
  { id: "rights", title: "Your rights and choices" },
  { id: "children", title: "Children" },
  { id: "international", title: "Where data is processed" },
  { id: "changes", title: "Changes to this policy" },
  { id: "contact", title: "Contact us" },
];

const PrivacyPolicy = () => (
  <div className="policy-page">
    <header className="policy-header">
      <div className="container policy-header__inner">
        <Link to="/" className="text-decoration-none">
          <BrandName logoSize="sm" tagline />
        </Link>
        <Link to="/" className="policy-header__back">
          ← Back to home
        </Link>
      </div>
    </header>

    <main className="container policy-main">
      <div className="policy-intro">
        <span className="policy-eyebrow">Legal</span>
        <h1 className="policy-title">Privacy policy</h1>
        <p className="policy-meta">Effective {EFFECTIVE_DATE}</p>
      </div>

      <section className="policy-summary" aria-labelledby="summary-title">
        <h2 id="summary-title" className="policy-summary__title">The short version</h2>
        <ul>
          <li>We use your financial data to run {BRAND_NAME} for you, and for nothing else.</li>
          <li>We never sell your data, and we don't use advertising or analytics trackers.</li>
          <li>
            The AI only ever receives numbers and categories. Your name, email, merchants and
            account numbers are never sent to it, and nothing is sent until you agree.
          </li>
          <li>Card payments are handled by Stripe. Your card details never reach us.</li>
          <li>You can disconnect a bank at any time, and delete your account yourself from Settings.</li>
        </ul>
      </section>

      <div className="policy-layout">
        <nav className="policy-toc" aria-label="On this page">
          <p className="policy-toc__label">On this page</p>
          <ol>
            {SECTIONS.map((section) => (
              <li key={section.id}>
                <a href={`#${section.id}`}>{section.title}</a>
              </li>
            ))}
          </ol>
        </nav>

        <article className="policy-body">
          <p>
            This policy explains what {BRAND_NAME} (&ldquo;we&rdquo;, &ldquo;us&rdquo;) collects when you
            use our website and app, why, who else is involved, and the choices you have.{" "}
            {BRAND_NAME} is a personal finance app. We are not a bank and we never hold or move your
            money.
          </p>

          <h2 id="collect">1. Information we collect</h2>
          <h3>Account information</h3>
          <ul>
            <li>Your name and email address.</li>
            <li>
              Your password, stored only as a salted one-way hash. We can't see or recover it.
            </li>
            <li>
              If you sign in with Google: your Google account identifier, name and email address. We
              don't receive your Google password or access to anything else in your Google account.
            </li>
          </ul>

          <h3>Financial information from your bank</h3>
          <p>
            When you connect a bank, our partner Plaid gives us read-only access to:
          </p>
          <ul>
            <li>Account names, type, the institution&rsquo;s name and the last four digits of the account number.</li>
            <li>Balances and, for credit accounts, the credit limit.</li>
            <li>Transactions: date, description, amount and category.</li>
          </ul>
          <p>
            We never see or store your online banking username or password; you enter those with
            Plaid, not with us.
          </p>

          <h3>PDF statements you upload</h3>
          <p>
            We read the file to extract its transactions and the last four digits of the account.
            The PDF itself is not stored; only the extracted lines are kept.
          </p>

          <h3>Billing information</h3>
          <p>
            If you subscribe, we keep your Stripe customer reference and your subscription status.
            Your card details are entered on Stripe&rsquo;s own page and never reach us.
          </p>

          <h3>Security and service records</h3>
          <ul>
            <li>Sign-in sessions: how you signed in, when the session started and when it was last active.</li>
            <li>One-time sign-in codes, stored only as hashes, which expire after use.</li>
            <li>
              Error records when something breaks: the page or action involved, technical error
              details and, if you were signed in, your account identifier. We use these only to fix
              problems.
            </li>
            <li>AI tips we generated for you, so you can see them again.</li>
          </ul>

          <h2 id="use">2. How we use it</h2>
          <ul>
            <li>To provide the service: your ledger, charts, bills, health score and AI tips.</li>
            <li>To keep your account secure: emailed sign-in codes, lockout after repeated failed attempts, and automatic sign-out after 15 minutes of inactivity.</li>
            <li>To send account emails: verification, sign-in codes, password resets and security notices. We don&rsquo;t send marketing email.</li>
            <li>To process your subscription through Stripe.</li>
            <li>To find and fix errors.</li>
            <li>To meet legal obligations.</li>
          </ul>
          <p>
            We don&rsquo;t sell your personal information, and we don&rsquo;t share it for advertising,
            including cross-context behavioural advertising.
          </p>

          <h2 id="ai">3. AI tips and your privacy</h2>
          <p>
            AI tips are built from a short summary of your finances, assembled from a fixed list of
            allowed fields. Identifying text is never copied in, so there is nothing to redact.
          </p>
          <div className="policy-split">
            <div>
              <h3>What the AI receives</h3>
              <ul>
                <li>Monthly averages of income, spending and what&rsquo;s left over</li>
                <li>Your savings rate</li>
                <li>Average monthly spending per category</li>
                <li>Repeating charges by category, frequency and monthly cost</li>
                <li>Account types (for example &ldquo;checking&rdquo;) and how many months of data there are</li>
              </ul>
            </div>
            <div>
              <h3>What it never receives</h3>
              <ul>
                <li>Your name or email address</li>
                <li>Merchant names or transaction descriptions</li>
                <li>Account names, numbers or the last four digits</li>
                <li>Your bank&rsquo;s name</li>
              </ul>
            </div>
          </div>
          <p>
            Before anything is sent, the summary is checked a second time and blocked if any text
            matches your own details. The privacy preview in the app shows you the exact summary,
            and nothing is sent until you agree. Requests go through OpenRouter to a third-party AI
            model (currently Baidu&rsquo;s ERNIE). Those providers handle requests under their own
            terms and may retain them, which is why the summary contains no identifying information.
          </p>
          <p>AI tips are general information, not financial advice.</p>

          <h2 id="share">4. Who we share it with</h2>
          <p>We share information only with the service providers that make {BRAND_NAME} work, and only what each needs:</p>
          <div className="policy-table-wrap">
            <table className="policy-table">
              <thead>
                <tr>
                  <th scope="col">Provider</th>
                  <th scope="col">What for</th>
                  <th scope="col">What they receive</th>
                </tr>
              </thead>
              <tbody>
                <tr>
                  <td>
                    <a href="https://plaid.com/legal/#end-user-privacy-policy" target="_blank" rel="noreferrer">Plaid</a>
                  </td>
                  <td>Connecting your bank</td>
                  <td>Your bank sign-in (entered with Plaid directly); Plaid returns your accounts and transactions to us</td>
                </tr>
                <tr>
                  <td>
                    <a href="https://policies.google.com/privacy" target="_blank" rel="noreferrer">Google</a>
                  </td>
                  <td>Sign in with Google, if you choose it</td>
                  <td>Your sign-in request; Google returns your name, email and account identifier</td>
                </tr>
                <tr>
                  <td>
                    <a href="https://stripe.com/privacy" target="_blank" rel="noreferrer">Stripe</a>
                  </td>
                  <td>Subscription payments</td>
                  <td>An internal account reference from us; you enter your email and card details on Stripe&rsquo;s page</td>
                </tr>
                <tr>
                  <td>
                    <a href="https://openrouter.ai/privacy" target="_blank" rel="noreferrer">OpenRouter</a> and the AI model provider
                  </td>
                  <td>Generating AI tips, only after you agree</td>
                  <td>The number-and-category summary described above</td>
                </tr>
                <tr>
                  <td>Our email provider</td>
                  <td>Sending account emails</td>
                  <td>Your email address and the message</td>
                </tr>
                <tr>
                  <td>Our hosting providers</td>
                  <td>Running the app and database</td>
                  <td>The data described in this policy, stored on their infrastructure</td>
                </tr>
              </tbody>
            </table>
          </div>
          <p>
            Plaid&rsquo;s use of your bank data is governed by the{" "}
            <a href="https://plaid.com/legal/#end-user-privacy-policy" target="_blank" rel="noreferrer">
              Plaid End User Privacy Policy
            </a>
            . We may also disclose information if the law requires it, to protect the safety of our
            users, or as part of a merger or sale of the service, in which case this policy would
            continue to apply to your data.
          </p>

          <h2 id="cookies">5. Cookies and local storage</h2>
          <p>
            We use only what is strictly necessary to keep you signed in. We don&rsquo;t use analytics,
            advertising or tracking cookies, which is why you don&rsquo;t see a cookie banner.
          </p>
          <div className="policy-table-wrap">
            <table className="policy-table">
              <thead>
                <tr>
                  <th scope="col">Name</th>
                  <th scope="col">Type</th>
                  <th scope="col">Purpose</th>
                  <th scope="col">Lasts</th>
                </tr>
              </thead>
              <tbody>
                <tr>
                  <td><code>vb_access_token</code></td>
                  <td>Cookie, strictly necessary</td>
                  <td>Proves you are signed in. Not readable by scripts on the page.</td>
                  <td>15 minutes</td>
                </tr>
                <tr>
                  <td><code>vb_refresh_token</code></td>
                  <td>Cookie, strictly necessary</td>
                  <td>Renews your sign-in. Sent only to our sign-in service and not readable by scripts.</td>
                  <td>Up to 7 days</td>
                </tr>
                <tr>
                  <td><code>vaultbudget-user</code></td>
                  <td>Local storage</td>
                  <td>Remembers your display name and email on this device.</td>
                  <td>Until you sign out</td>
                </tr>
              </tbody>
            </table>
          </div>
          <p>
            Google, Plaid and Stripe may set their own cookies, but only when you use them (signing
            in with Google, connecting a bank, or paying). Their policies, linked above, cover those.
          </p>

          <h2 id="retention">6. How long we keep it</h2>
          <ul>
            <li>We keep your account and financial data for as long as your account is open.</li>
            <li>When you disconnect a bank, we revoke our access at Plaid and delete that bank&rsquo;s accounts and transactions straight away.</li>
            <li>Sign-in codes expire after 10 minutes. Sign-in sessions end after 15 minutes of inactivity and last at most 7 days.</li>
            <li>
              When you delete your account, we cancel your subscription, delete your Stripe customer record and
              disconnect your banks at Plaid straight away, along with those banks&rsquo; accounts and transactions.
              You are signed out everywhere. Everything else is permanently deleted 30 days later. Until then you
              can sign in to restore your account.
            </li>
            <li>
              Stripe keeps its own records of past payments and invoices, as the law requires. Records of actions
              our administrators took on your account are kept, but no longer identify you.
            </li>
          </ul>

          <h2 id="security">7. How we protect it</h2>
          <ul>
            <li>Passwords and sign-in codes are stored only as one-way hashes.</li>
            <li>The credential that lets us read your bank data is encrypted before it is stored, and never leaves our server.</li>
            <li>Sign-in cookies can&rsquo;t be read by scripts, and are sent only over HTTPS in production.</li>
            <li>Signing in with a password also needs a one-time code sent to your email, accounts lock after 5 failed attempts, and idle sessions end after 15 minutes.</li>
            <li>The AI never receives identifying information, as described above.</li>
          </ul>
          <p>
            No system is perfectly secure. If a breach affects your personal information, we will
            tell you as the law requires.
          </p>

          <h2 id="rights">8. Your rights and choices</h2>
          <p>Wherever you live, you can ask us to:</p>
          <ul>
            <li>Give you a copy of the personal information we hold about you</li>
            <li>Correct information that is wrong</li>
            <li>Delete your account and data</li>
          </ul>
          <p>You can also, at any time:</p>
          <ul>
            <li>Delete your account yourself from Settings, confirmed with a code sent to your email</li>
            <li>Disconnect any bank from the Accounts page</li>
            <li>Choose not to generate AI tips; nothing is sent to an AI provider unless you agree each time</li>
            <li>Cancel your subscription from the billing page</li>
          </ul>
          <p>
            Depending on where you live (for example in California or the European Economic Area),
            the law may give you further rights, including to object to or restrict certain uses. To
            make a request, contact us at <ContactLink />. We&rsquo;ll confirm it&rsquo;s you and respond
            within 30 days. We won&rsquo;t treat you differently for using these rights.
          </p>

          <h2 id="children">9. Children</h2>
          <p>
            {BRAND_NAME} is for people aged 18 and over. We don&rsquo;t knowingly collect information
            from anyone younger. If you believe a child has given us information, contact us and we
            will delete it.
          </p>

          <h2 id="international">10. Where data is processed</h2>
          <p>
            We and our providers process data in the United States and in other countries where those
            providers operate. Where the law requires it, we rely on appropriate safeguards for these
            transfers.
          </p>

          <h2 id="changes">11. Changes to this policy</h2>
          <p>
            If we change this policy, we&rsquo;ll update the effective date above. If the change is
            significant, we&rsquo;ll also tell you by email or in the app before it takes effect.
          </p>

          <h2 id="contact">12. Contact us</h2>
          <p>
            Questions or requests about your privacy: <ContactLink />.
          </p>
        </article>
      </div>
    </main>

    <footer className="policy-footer">
      <div className="container">
        © {new Date().getFullYear()} {BRAND_NAME}. All rights reserved.
      </div>
    </footer>
  </div>
);

export default PrivacyPolicy;
