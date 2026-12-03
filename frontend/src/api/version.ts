import { ApiError, apiFetch } from "./auth";

/** One build: `version` is the commit time in UTC as yyyy.MM.dd.HHmm, or "dev". `committedAt` is ISO 8601. */
export type BuildVersion = { version: string; commit: string; committedAt: string | null };

const pad = (value: number) => String(value).padStart(2, "0");

/** The same rule as the API, so a web build and an API build of one commit report the same version. */
export function versionFrom(commit: string, committedAt: string): BuildVersion {
  const time = new Date(committedAt);
  if (!commit || !committedAt || Number.isNaN(time.getTime())) {
    return { version: "dev", commit: commit || "dev", committedAt: null };
  }

  const version = `${time.getUTCFullYear()}.${pad(time.getUTCMonth() + 1)}.${pad(time.getUTCDate())}.${pad(time.getUTCHours())}${pad(time.getUTCMinutes())}`;
  return { version, commit, committedAt: time.toISOString() };
}

/**
 * This web build, baked in at build time. The typeof guards keep a dev server that has not reloaded
 * vite.config.ts from crashing the whole app; it reports "dev" instead.
 */
export const WEB_BUILD: BuildVersion = versionFrom(
  typeof __BUILD_COMMIT__ === "undefined" ? "" : __BUILD_COMMIT__,
  typeof __BUILD_COMMITTED_AT__ === "undefined" ? "" : __BUILD_COMMITTED_AT__,
);

/** The API's build. Public: no session needed. */
export async function fetchApiVersion(): Promise<BuildVersion> {
  const response = await apiFetch("/api/version");
  if (response.ok) {
    return (await response.json()) as BuildVersion;
  }

  throw new ApiError("Could not reach the server.", response.status);
}
