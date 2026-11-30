import { useEffect, useRef, useState, type CSSProperties } from "react";
import { SAMPLE_BARS, SAMPLE_ROWS, SAMPLE_SCORE, SAMPLE_TIP } from "./sampleData";
import "./HeroAnimation.css";

/**
 * Decorative product preview for the landing hero. Sample data only; nothing is fetched.
 * A step counter drives CSS transitions (transform/opacity, plus the score ring's dash offset).
 * Pauses on hover and off screen; reduced-motion users get the final frame with no timers.
 */

const ROWS = SAMPLE_ROWS;
const BARS = SAMPLE_BARS;
const SCORE = SAMPLE_SCORE;
const RING_RADIUS = 26;
const RING_CIRCUMFERENCE = 2 * Math.PI * RING_RADIUS;

/** Playback pace: multiplies step holds, stagger delays and CSS transitions. 1 = original. */
const SPEED = 0.6;

/** How long each step is held at SPEED 1, in ms. Index = step number. */
const BASE_STEP_MS = [
  250, // 0  empty frames
  450, // 1  bank row: connecting
  300, // 2  bank linked
  450, // 3  PDF row: uploading
  350, // 4  PDF uploaded
  180, // 5  ledger row 1
  180, // 6  ledger row 2
  180, // 7  ledger row 3
  350, // 8  ledger row 4
  550, // 9  categories tagged
  600, // 10 bars grow
  650, // 11 score ring fills
  550, // 12 payload card: full transaction
  700, // 13 identifying fields drop out
  2200, // 14 tip appears, hold (not scaled, so the tip stays readable)
  400, // 15 fade out, then loop
];

const FINAL_STEP = 14;
const FADE_STEP = 15;

const STEP_MS = BASE_STEP_MS.map((ms, index) => (index === FINAL_STEP ? ms : ms * SPEED));
const ROOT_STYLE = { "--hero-anim-speed": SPEED } as CSSProperties;

const prefersReducedMotion = () =>
  typeof window !== "undefined" &&
  window.matchMedia?.("(prefers-reduced-motion: reduce)").matches;

const HeroAnimation = () => {
  const rootRef = useRef<HTMLDivElement>(null);
  const [reduced] = useState(prefersReducedMotion);
  const [step, setStep] = useState(() => (reduced ? FINAL_STEP : 0));
  const [hovered, setHovered] = useState(false);
  const [onScreen, setOnScreen] = useState(true);

  useEffect(() => {
    const node = rootRef.current;
    if (!node || typeof IntersectionObserver === "undefined") return;
    const observer = new IntersectionObserver(([entry]) => setOnScreen(entry.isIntersecting));
    observer.observe(node);
    return () => observer.disconnect();
  }, []);

  const running = !reduced && !hovered && onScreen;

  useEffect(() => {
    if (!running) return;
    const timerId = window.setTimeout(
      () => setStep((current) => (current >= FADE_STEP ? 0 : current + 1)),
      STEP_MS[step],
    );
    return () => window.clearTimeout(timerId);
  }, [running, step]);

  const on = (threshold: number) => (step >= threshold && step < FADE_STEP ? " is-on" : "");

  return (
    <div
      ref={rootRef}
      className={`hero-showcase${step >= FADE_STEP ? " is-fading" : ""}`}
      style={ROOT_STYLE}
      aria-hidden="true"
      onMouseEnter={() => setHovered(true)}
      onMouseLeave={() => setHovered(false)}
    >
      <div className="hero-src glass-card glass-card--strong">
        <h3 className="hero-anim__label">Add your money</h3>
        <div className="hero-src__grid">
          <SourceTile
            icon="🏦"
            title="Link a bank"
            busyText="Connecting…"
            doneText="2 accounts linked"
            started={on(1)}
            done={on(2)}
          />
          <SourceTile
            icon="📄"
            title="october-statement.pdf"
            busyText="Uploading…"
            doneText="Statement added"
            started={on(3)}
            done={on(4)}
          />
        </div>
      </div>

      <div className={`hero-src__flow${on(5)}`}>
        <span>into one ledger</span>
      </div>

      <div className="hero-anim glass-card glass-card--strong">
        <div className="hero-anim__bar">
          <span className="hero-anim__dot" />
          <span className="hero-anim__dot" />
          <span className="hero-anim__dot" />
          <span className="hero-anim__title">Dashboard · November</span>
        </div>

        <div className="hero-anim__grid">
          <section className="hero-anim__panel hero-anim__ledger">
            <h3 className="hero-anim__label">Ledger</h3>
            <ul className="hero-anim__rows">
              {ROWS.map((row, index) => (
                <li key={row.merchant} className={`hero-anim__row${on(index + 5)}`}>
                  <div className="hero-anim__row-main">
                    <span className="hero-anim__merchant">{row.merchant}</span>
                    <span className="hero-anim__meta">
                      {row.account}
                      <span
                        className={`hero-anim__category${on(9)}`}
                        style={{ transitionDelay: `${index * 120 * SPEED}ms` }}
                      >
                        <i
                          className={`hero-anim__swatch${
                            BARS.find((bar) => bar.label === row.category)?.highlight
                              ? " hero-anim__swatch--primary"
                              : ""
                          }`}
                        />
                        {row.category}
                      </span>
                    </span>
                  </div>
                  <span className="hero-anim__amount">{row.amount}</span>
                </li>
              ))}
            </ul>
          </section>

          <section className="hero-anim__panel hero-anim__spending">
            <h3 className="hero-anim__label">Spending by category</h3>
            <ul className="hero-anim__bars">
              {BARS.map((bar, index) => (
                <li key={bar.label} className="hero-anim__bar-row">
                  <span className="hero-anim__bar-label">{bar.label}</span>
                  <span className="hero-anim__track">
                    <span
                      className={`hero-anim__fill${bar.highlight ? " hero-anim__fill--primary" : ""}${on(10)}`}
                      style={{
                        transform: on(10) ? `scaleX(${bar.share})` : "scaleX(0)",
                        transitionDelay: `${index * 110 * SPEED}ms`,
                      }}
                    />
                  </span>
                  <span className={`hero-anim__bar-value${on(10)}`}>{bar.value}</span>
                </li>
              ))}
            </ul>
          </section>

          <section className="hero-anim__panel hero-anim__score">
            <svg viewBox="0 0 64 64" className="hero-anim__ring">
              <circle className="hero-anim__ring-track" cx="32" cy="32" r={RING_RADIUS} />
              <circle
                className="hero-anim__ring-fill"
                cx="32"
                cy="32"
                r={RING_RADIUS}
                strokeDasharray={RING_CIRCUMFERENCE}
                strokeDashoffset={
                  on(11) ? RING_CIRCUMFERENCE * (1 - SCORE / 100) : RING_CIRCUMFERENCE
                }
              />
            </svg>
            <div>
              <span className={`hero-anim__score-num${on(11)}`}>{SCORE}</span>
              <span className="hero-anim__label d-block">Health score</span>
            </div>
          </section>

          <section className={`hero-anim__panel hero-anim__ai${on(12)}`}>
            <h3 className="hero-anim__label">What the AI receives</h3>
            <div className="hero-anim__payload">
              <span className={`hero-anim__field hero-anim__field--drop${on(13)}`}>Blue Fork Bistro</span>
              <span className={`hero-anim__field hero-anim__field--drop${on(13)}`}>Card ••4821</span>
              <span className="hero-anim__field hero-anim__field--keep">Dining</span>
              <span className="hero-anim__field hero-anim__field--keep">Credit card</span>
              <span className="hero-anim__field hero-anim__field--keep">$48.20</span>
            </div>
            <p className={`hero-anim__tip${on(14)}`}>
              <strong>Tip:</strong> {SAMPLE_TIP}
            </p>
          </section>
        </div>
      </div>
    </div>
  );
};

type SourceTileProps = {
  icon: string;
  title: string;
  busyText: string;
  doneText: string;
  /** " is-on" or "", from the shared step counter. */
  started: string;
  done: string;
};

/** One way money gets in: appears, shows progress, then a done state. */
const SourceTile = ({ icon, title, busyText, doneText, started, done }: SourceTileProps) => (
  <div className={`hero-src__tile${started}${done ? " is-done" : ""}`}>
    <span className="hero-src__icon">{icon}</span>
    <div className="hero-src__body">
      <span className="hero-src__title">{title}</span>
      <span className="hero-src__status">
        <span className="hero-src__busy">{busyText}</span>
        <span className="hero-src__done">✓ {doneText}</span>
      </span>
      <span className="hero-src__track">
        <span className="hero-src__progress" />
      </span>
    </div>
  </div>
);

export default HeroAnimation;
