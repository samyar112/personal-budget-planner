import type { ReactNode } from "react";
import {
  SAMPLE_BAND,
  SAMPLE_BARS,
  SAMPLE_BILLS,
  SAMPLE_BILLS_MONTHLY,
  SAMPLE_CASH_FLOW,
  SAMPLE_PILLARS,
  SAMPLE_SCORE,
  SAMPLE_TIP,
} from "./sampleData";
import "./FeatureBlocks.css";

/**
 * Landing feature section: alternating text + static preview blocks.
 * Every claim names something the app does today; previews use the shared sample data.
 */

type Block = {
  /** Anchor target for the footer links. */
  id: string;
  eyebrow: string;
  title: string;
  body: string;
  points: string[];
  /** Small print under the points. */
  note?: string;
  preview: ReactNode;
};

const RING_RADIUS = 34;
const RING_CIRCUMFERENCE = 2 * Math.PI * RING_RADIUS;

const SpendingPreview = () => (
  <div className="fb-split">
    <div className="fb-panel">
      <h4 className="fb-label">Spending by category</h4>
      <ul className="fb-bars">
        {SAMPLE_BARS.map((bar) => (
          <li key={bar.label}>
            <span className="fb-bars__label">{bar.label}</span>
            <span className="fb-track">
              <span
                className={`fb-fill${bar.highlight ? " fb-fill--primary" : ""}`}
                style={{ width: `${bar.share * 100}%` }}
              />
            </span>
            <span className="fb-bars__value">{bar.value}</span>
          </li>
        ))}
      </ul>
    </div>
    <div className="fb-panel">
      <h4 className="fb-label">Income vs spending</h4>
      <div className="fb-columns">
        {SAMPLE_CASH_FLOW.map((month) => (
          <div key={month.month} className="fb-columns__month">
            <div className="fb-columns__pair">
              <span className="fb-col fb-col--income" style={{ height: `${month.income * 100}%` }} />
              <span className="fb-col fb-col--spending" style={{ height: `${month.spending * 100}%` }} />
            </div>
            <span className="fb-columns__label">{month.month}</span>
          </div>
        ))}
      </div>
      <div className="fb-legend">
        <span><i className="fb-dot fb-dot--income" /> Income</span>
        <span><i className="fb-dot fb-dot--spending" /> Spending</span>
      </div>
    </div>
  </div>
);

const BillsPreview = () => (
  <div className="fb-panel">
    <h4 className="fb-label">Upcoming bills</h4>
    <ul className="fb-bills">
      {SAMPLE_BILLS.map((bill) => (
        <li key={bill.name}>
          <div className="fb-bills__main">
            <span className="fb-bills__name">{bill.name}</span>
            <span className="fb-bills__cadence">{bill.cadence}</span>
          </div>
          <span className="fb-bills__next">Next {bill.next}</span>
          <span className="fb-bills__amount">{bill.amount}</span>
        </li>
      ))}
    </ul>
    <p className="fb-bills__total">
      About <strong>{SAMPLE_BILLS_MONTHLY}</strong> a month in repeating charges
    </p>
  </div>
);

const HealthPreview = () => (
  <div className="fb-panel fb-health">
    <div className="fb-health__score">
      <svg viewBox="0 0 80 80" className="fb-ring">
        <circle className="fb-ring__track" cx="40" cy="40" r={RING_RADIUS} />
        <circle
          className="fb-ring__fill"
          cx="40"
          cy="40"
          r={RING_RADIUS}
          strokeDasharray={RING_CIRCUMFERENCE}
          strokeDashoffset={RING_CIRCUMFERENCE * (1 - SAMPLE_SCORE / 100)}
        />
      </svg>
      <div>
        <span className="fb-health__num">{SAMPLE_SCORE}</span>
        <span className="fb-health__band">{SAMPLE_BAND}</span>
      </div>
    </div>
    <ul className="fb-bars fb-health__pillars">
      {SAMPLE_PILLARS.map((pillar) => (
        <li key={pillar.label}>
          <span className="fb-bars__label">{pillar.label}</span>
          <span className="fb-track">
            <span className="fb-fill" style={{ width: `${pillar.share * 100}%` }} />
          </span>
          <span className="fb-bars__value">{Math.round(pillar.share * 100)}</span>
        </li>
      ))}
    </ul>
  </div>
);

const AiPreview = () => (
  <div className="fb-panel">
    <div className="fb-compare">
      <div>
        <h4 className="fb-label">In your ledger</h4>
        <ul className="fb-compare__list">
          <li className="fb-compare__item fb-compare__item--drop">Blue Fork Bistro</li>
          <li className="fb-compare__item fb-compare__item--drop">Card ••4821</li>
          <li className="fb-compare__item fb-compare__item--drop">Jane Smith</li>
          <li className="fb-compare__item">Dining · $48.20</li>
        </ul>
      </div>
      <span className="fb-compare__arrow">→</span>
      <div>
        <h4 className="fb-label">What the AI sees</h4>
        <ul className="fb-compare__list">
          <li className="fb-compare__item fb-compare__item--keep">Dining</li>
          <li className="fb-compare__item fb-compare__item--keep">$310 a month on average</li>
          <li className="fb-compare__item fb-compare__item--keep">Credit card</li>
        </ul>
      </div>
    </div>
    <p className="fb-tip">
      <strong>Tip:</strong> {SAMPLE_TIP}
    </p>
  </div>
);

const BLOCKS: Block[] = [
  {
    id: "spending",
    eyebrow: "Spending",
    title: "See where your money actually goes",
    body:
      "Every transaction is sorted into a category as it lands in the ledger. Compare categories side by side and watch income against spending month by month.",
    points: ["Spending by category", "Monthly income vs spending", "Your top merchants"],
    preview: <SpendingPreview />,
  },
  {
    id: "bills",
    eyebrow: "Bills",
    title: "Catch every repeating charge",
    body:
      "We look back over 13 months of transactions and find the charges that repeat, from monthly subscriptions to a once-a-year renewal you forgot about.",
    points: ["Found automatically, nothing to set up", "Next expected date for each", "One monthly total"],
    preview: <BillsPreview />,
  },
  {
    id: "health-score",
    eyebrow: "Health score",
    title: "One number, eight indicators",
    body:
      "A score from 0 to 100 across how you spend, save, borrow and plan. It follows the Financial Health Network's FinHealth framework, a research-backed standard used by banks and researchers, so the rules aren't ones we made up.",
    points: ["Healthy, Coping or Vulnerable", "Each indicator explains its rule", "Estimates are clearly marked"],
    preview: <HealthPreview />,
  },
  {
    id: "ai-tips",
    eyebrow: "AI tips",
    title: "Advice that never learns who you are",
    body:
      "Tips are built from monthly averages, categories and account types. Names, merchants and account numbers are never copied in, and you can see exactly what will be sent before you send it.",
    points: ["Only numbers and categories leave", "Double-checked before sending", "Nothing is sent until you agree"],
    note: "General information, not financial advice.",
    preview: <AiPreview />,
  },
];

const FeatureBlocks = () => (
  <section className="landing-features" id="features">
    <div className="container">
      <div className="fb-intro text-center">
        <span className="landing-eyebrow mb-3">One ledger, four views</span>
        <h2 className="fb-intro__title">From raw transactions to a plan</h2>
        <p className="text-body-brand text-body-secondary mb-0">
          Everything below reads from the same ledger your bank and statements fill.
        </p>
      </div>

      {BLOCKS.map((block, index) => (
        <div key={block.id} id={block.id} className="row align-items-center gx-lg-5 gy-4 fb-block">
          <div className={`col-lg-5${index % 2 === 1 ? " order-lg-2" : ""}`}>
            <span className="landing-eyebrow mb-2">{block.eyebrow}</span>
            <h3 className="fb-title">{block.title}</h3>
            <p className="text-body-secondary fb-body">{block.body}</p>
            <ul className="fb-points list-unstyled mb-0">
              {block.points.map((point) => (
                <li key={point}>{point}</li>
              ))}
            </ul>
            {block.note && <p className="fb-note">{block.note}</p>}
          </div>
          <div className={`col-lg-7${index % 2 === 1 ? " order-lg-1" : ""}`}>
            <div className="fb-preview glass-card glass-card--strong" aria-hidden="true">
              {block.preview}
            </div>
          </div>
        </div>
      ))}
    </div>
  </section>
);

export default FeatureBlocks;
