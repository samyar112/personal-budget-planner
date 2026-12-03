import { Link } from "react-router-dom";
import AiPayloadReview, { LivePayloadReview } from "../components/AiPayloadReview";
import { SAMPLE_PAYLOAD_PREVIEW } from "../components/samplePayloadPreview";
import { useCurrentUser } from "../auth/authContext";

/**
 * The Privacy tab. Until the user has completed one AI recommendation it shows made-up sample data, so the user's
 * own figures are first seen in the review step on Insights. After that it shows their current preview.
 * Read-only either way: nothing is sent to any AI provider from this page.
 */
const Privacy = () => {
  const me = useCurrentUser();

  if (me.hasAiRecommendations) return <LivePayloadReview mode="current" />;

  return (
    <AiPayloadReview
      preview={SAMPLE_PAYLOAD_PREVIEW}
      mode="sample"
      intro={
        <>
          Example figures, not yours. Your own appear after you review and send them from{" "}
          <Link to="/insights">Get AI recommendations</Link>.
        </>
      }
    />
  );
};

export default Privacy;
