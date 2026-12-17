import { useEffect, useState } from "react";
import { Link } from "react-router-dom";
import HealthScoreCard from "../components/HealthScoreCard";
import { LivePayloadReview } from "../components/AiPayloadReview";
import { useAuth } from "../auth/authContext";
import { ApiError } from "../api/auth";
import { fetchLatestTips, generateTips, type AiTipsResponse } from "../api/ai";

type Settled =
  | { status: "idle" }
  | { status: "ready"; result: AiTipsResponse }
  | { status: "error"; message: string }
  | { status: "paywall" };

/** `reviewing` keeps what was on screen before, so Cancel puts it back. */
type State = Settled | { status: "reviewing"; previous: Settled } | { status: "loading" };

function sourceLabel(result: AiTipsResponse): string {
  return result.source === "ai" ? "Written by AI · numbers checked" : "Standard wording";
}

/**
 * AI recommendations. The button opens a review of the user's own payload; nothing is sent until they choose
 * Go ahead there, and that choice is the consent. It lasts while the page stays open: after Go ahead, Refresh
 * sends straight away; after leaving the page, a reload or a failed attempt the review shows again. The last
 * recommendation is loaded from the API on arrival, which sends nothing and so is not consent. The AI writes the
 * analysis from the anonymised figures, and every number it writes is checked against them.
 */
const Insights = () => {
  const { recheck } = useAuth();
  const [state, setState] = useState<State>({ status: "idle" });
  const [consented, setConsented] = useState(false);
  const [restored, setRestored] = useState(false);

  useEffect(() => {
    let cancelled = false;
    fetchLatestTips()
      .then((latest) => {
        // Only fill an empty card: if the user has already pressed the button, their action wins.
        if (cancelled || !latest) return;
        setState((current) => (current.status === "idle" ? { status: "ready", result: latest } : current));
      })
      .catch(() => {
        // Not being able to show old tips is not worth an error; the button still works.
      })
      .finally(() => {
        if (!cancelled) setRestored(true);
      });
    return () => {
      cancelled = true;
    };
  }, []);

  const review = () => {
    if (state.status !== "reviewing" && state.status !== "loading") setState({ status: "reviewing", previous: state });
  };
  const generate = async () => {
    setConsented(true);
    setState({ status: "loading" });
    try {
      setState({ status: "ready", result: await generateTips() });
      // The Privacy tab switches from sample to real data once a recommendation exists.
      void recheck();
    } catch (err) {
      if (err instanceof ApiError && err.status === 402) {
        setState({ status: "paywall" });
        return;
      }
      setState({
        status: "error",
        message: err instanceof ApiError ? err.message : "Could not generate recommendations. Try again.",
      });
    }
  };

  return (
    <>
      <HealthScoreCard reloadKey={0} />

      <div className="card glass-card dashboard-card">
        <div className="card-body">
          <div className="d-flex flex-wrap align-items-start justify-content-between gap-3 mb-3">
            <div>
              <h4 className="mb-1">AI Recommendations</h4>
              <p className="card-section-sub mb-0">
                An analysis of your own income and spending. You review the anonymised figures before
                anything is sent.
              </p>
            </div>
            <button
              type="button"
              className="btn btn-primary text-nav"
              onClick={state.status === "ready" && consented ? () => void generate() : review}
              disabled={state.status === "loading" || state.status === "reviewing"}
            >
              {state.status === "loading" && (
                <span className="spinner-border spinner-border-sm me-2" aria-hidden="true" />
              )}
              {state.status === "ready" ? "Refresh recommendations" : "Get AI recommendations"}
            </button>
          </div>

          {state.status === "reviewing" && (
            <LivePayloadReview
              mode="review"
              actions={(preview) => (
                <div className="d-flex flex-wrap align-items-center gap-2">
                  <button
                    type="button"
                    className="btn btn-primary text-nav"
                    onClick={() => void generate()}
                    disabled={!preview.report.passed}
                  >
                    Go ahead
                  </button>
                  <button
                    type="button"
                    className="btn btn-outline-dark"
                    onClick={() => setState(state.previous)}
                  >
                    Cancel
                  </button>
                  {!preview.report.passed && (
                    <span className="card-section-sub">A privacy check failed, so nothing can be sent.</span>
                  )}
                </div>
              )}
            />
          )}

          {state.status === "idle" && restored && (
            <p className="card-section-sub mb-0">No recommendations yet. Press the button to get yours.</p>
          )}

          {state.status === "loading" && (
            <p className="card-section-sub mb-0" role="status">
              Analysing your figures…
            </p>
          )}

          {/* The layout normally sends an expired user to Accounts first; this covers a trial ending mid-visit. */}
          {state.status === "paywall" && (
            <p className="card-section-sub mb-0" role="alert">
              Your free trial has ended. <Link to="/accounts">Subscribe on the Accounts page</Link> to keep going.
            </p>
          )}

          {state.status === "error" && (
            <p className="text-danger mb-0" role="alert">
              {state.message}
            </p>
          )}

          {state.status === "ready" && (
            <>
              {state.result.summary && <p className="recommendation-summary">{state.result.summary}</p>}
              {state.result.tips.length === 0 ? (
                <p className="card-section-sub mb-0">
                  No analysis this time. Check the notes below, or try again later.
                </p>
              ) : (
                <ul className="recommendation-list">
                  {state.result.tips.map((tip) => (
                    <li key={tip.id}>
                      <span className="recommendation-title">{tip.title}</span>
                      <span className="recommendation-text">{tip.text}</span>
                    </li>
                  ))}
                </ul>
              )}
              <ul className="recommendation-notes">
                {state.result.dataGaps.map((gap) => (
                  <li key={gap}>{gap}</li>
                ))}
              </ul>
              <p className="recommendation-footer">
                {state.result.tips.length > 0 && (
                  <span className="recommendation-source">{sourceLabel(state.result)}</span>
                )}
                General information, not financial advice.
              </p>
            </>
          )}
        </div>
      </div>

      <div className="card glass-card dashboard-card mt-4">
        <div className="card-body d-flex flex-wrap align-items-center justify-content-between gap-3">
          <div>
            <h5 className="mb-1">Your data stays private</h5>
            <p className="card-section-sub mb-0">
              See what leaves VaultBudget AI for analysis and what stays behind.
            </p>
          </div>
          <Link className="btn btn-primary btn-sm text-nav" to="/privacy">
            See what the AI receives →
          </Link>
        </div>
      </div>
    </>
  );
};

export default Insights;
