import { CONTACT_EMAIL } from "../BrandName";
import "./SupportSection.css";

/**
 * Customer support: email only for now. A web form would need a public, rate-limited
 * backend endpoint and its own privacy wording, so it is a separate piece of work.
 */

const TOPICS = [
  {
    title: "Account and sign-in",
    body: "Trouble logging in, verification emails or sign-in codes.",
    subject: "Account and sign-in",
  },
  {
    title: "Privacy and your data",
    body: "Copies of your data, corrections or deleting your account.",
    subject: "Privacy request",
  },
  {
    title: "Billing",
    body: "Your subscription, payments or cancelling.",
    subject: "Billing",
  },
];

const mailto = (subject: string) =>
  `mailto:${CONTACT_EMAIL}?subject=${encodeURIComponent(`VaultBudget AI: ${subject}`)}`;

const SupportSection = () => (
  <section className="support" id="support" aria-labelledby="support-title">
    <div className="container">
      <div className="support__panel glass-card glass-card--strong">
        <div className="support__intro">
          <span className="landing-eyebrow mb-2">Support</span>
          <h2 id="support-title" className="support__title">
            Questions? We&rsquo;re here to help.
          </h2>
          <p className="text-body-secondary support__text">
            Email us about anything to do with your account, your data or billing. A real person
            reads every message.
          </p>
          <a className="btn btn-primary text-nav px-4" href={mailto("Support")}>
            Email support
          </a>
          <p className="support__address">
            or write to <a href={`mailto:${CONTACT_EMAIL}`}>{CONTACT_EMAIL}</a>
          </p>
        </div>

        <ul className="support__topics list-unstyled mb-0">
          {TOPICS.map((topic) => (
            <li key={topic.title}>
              <a className="support__topic" href={mailto(topic.subject)}>
                <span className="support__topic-title">{topic.title}</span>
                <span className="support__topic-body">{topic.body}</span>
                <span className="support__topic-arrow" aria-hidden="true">
                  →
                </span>
              </a>
            </li>
          ))}
        </ul>
      </div>
    </div>
  </section>
);

export default SupportSection;
