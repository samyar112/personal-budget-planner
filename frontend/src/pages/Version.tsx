import { useEffect } from "react";
import { Link } from "react-router-dom";
import { fetchApiVersion, WEB_BUILD, type BuildVersion } from "../api/version";
import BrandName from "../components/BrandName";
import { useChartData } from "../components/charts/chartSupport";
import "./PrivacyPolicy.css";
import "./Version.css";

function released(build: BuildVersion): string {
  if (!build.committedAt) return "Local build";
  // Spelled out field by field: dateStyle/timeStyle cannot be combined with timeZoneName and throw.
  return new Date(build.committedAt).toLocaleString("en-US", {
    year: "numeric",
    month: "short",
    day: "numeric",
    hour: "numeric",
    minute: "2-digit",
    timeZone: "UTC",
    timeZoneName: "short",
  });
}

const short = (commit: string) => (commit === "dev" ? "dev" : commit.slice(0, 7));

const RECHECK_MS = 60_000;

/**
 * Public, no sign-in: the version that is live, meaning both the web app and the API run it, and any newer
 * build still rolling out. Versions are commit times, so the larger one is the newer build and the two
 * builds of one commit match. Vercel usually lands before the Pi pulls, so a mismatch is normal for a few
 * minutes after a release; while they differ the page checks the API again every minute.
 */
const Version = () => {
  const [api, retry] = useChartData("version", fetchApiVersion);
  const mismatched =
    api.status === "ready" &&
    api.data.version !== "dev" &&
    WEB_BUILD.version !== "dev" &&
    api.data.commit !== WEB_BUILD.commit;

  useEffect(() => {
    if (!mismatched) return;
    const timer = window.setInterval(retry, RECHECK_MS);
    return () => window.clearInterval(timer);
    // retry is rebuilt each render; the interval only needs to follow the mismatch.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [mismatched]);

  let headline: string;
  let detail;
  if (api.status === "loading") {
    headline = WEB_BUILD.version;
    detail = <span role="status">Checking the server…</span>;
  } else if (api.status === "error") {
    headline = WEB_BUILD.version;
    detail = (
      <span role="alert">
        <strong>Server unreachable.</strong> Showing the web version only.{" "}
        <button type="button" className="btn btn-link btn-sm p-0 align-baseline text-nav" onClick={retry}>
          Try again
        </button>
      </span>
    );
  } else if (api.data.version === "dev" || WEB_BUILD.version === "dev") {
    headline = "dev";
    detail = <strong>Local build</strong>;
  } else if (!mismatched) {
    headline = api.data.version;
    detail = (
      <span>
        <strong>Up to date.</strong> Web and API both run this version, released {released(api.data)}.
      </span>
    );
  } else {
    const apiBehind = api.data.version < WEB_BUILD.version;
    const [live, latest] = apiBehind ? [api.data, WEB_BUILD] : [WEB_BUILD, api.data];
    headline = live.version;
    detail = (
      <span>
        <strong>Update {latest.version} rolling out.</strong> {apiBehind ? "Web" : "API"} is ready,{" "}
        {apiBehind ? "API" : "web"} is still on {live.version}. Checking again every minute.
      </span>
    );
  }

  const rows: [string, BuildVersion | null][] = [
    ["Web", WEB_BUILD],
    ["API", api.status === "ready" ? api.data : null],
  ];

  return (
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
          <span className="policy-eyebrow">Status</span>
          <h1 className="policy-title">Version {headline}</h1>
          <p className="policy-meta">{detail}</p>
        </div>

        <div className="table-responsive">
          <table className="table version-table">
            <thead>
              <tr>
                <th scope="col">Part</th>
                <th scope="col">Version</th>
                <th scope="col">Released</th>
                <th scope="col">Build</th>
              </tr>
            </thead>
            <tbody>
              {rows.map(([name, build]) => (
                <tr key={name}>
                  <th scope="row">{name}</th>
                  <td className="version-table__version">{build ? build.version : "—"}</td>
                  <td>{build ? released(build) : "—"}</td>
                  <td>
                    <code>{build ? short(build.commit) : "—"}</code>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </main>
    </div>
  );
};

export default Version;
