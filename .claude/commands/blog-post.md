---
description: Research, write and fact-check 3 personal finance blog drafts, then submit them as one batch for an admin to choose from
---

# Daily blog drafts

You are running VaultBudget AI's blog pipeline (issue P29). Produce **3 drafts on 3 distinct topics**, each checked
claim by claim against its cited sources, and submit them in **one** POST. Nothing you send is published: an admin
picks one draft at `/admin/blog` and the rest of the batch is rejected.

Arguments: `$ARGUMENTS`. If it contains `dry-run`, do every step except the POST in step 5, and print the payload
instead.

## Setup

- `API_BASE` = `$BLOG_API_BASE` if set, otherwise `https://vaultbudgetai.vercel.app`. Always go through this public
  `/api` route, never the Pi directly.
- The key is in the environment variable `BLOG_INGEST_API_KEY`. **Never print it, echo it, write it to a file, or
  pass it to a subagent.** Reference it only as `"$BLOG_INGEST_API_KEY"` inside a curl header. Never use `curl -v`
  or `set -x`. If the variable is empty and this is not a dry run, stop and report that the key is missing.
- Work in a scratch directory outside the repository (`mktemp -d`). Do not change, commit or push anything in the
  repository.

## 1. Topics already used

```bash
curl -sS --fail-with-body -H "X-Blog-Ingest-Key: $BLOG_INGEST_API_KEY" "$API_BASE/api/admin/blog/drafts/topics"
```

It returns `{"items":[{"slug","title","status"}]}` for every post: `Draft`, `Published` and `Rejected`. All of them
count as used. In a dry run without a key, use `GET $API_BASE/api/blog?pageSize=50` (published posts only) instead.

## 2. Research (one subagent)

Give a research subagent the used titles and ask it for **3 topics** that:

- are practical personal finance for a US reader managing a household budget: budgeting, saving, debt, credit,
  bills and subscriptions, banking, taxes, retirement basics, insurance basics, or financial safety
- do not repeat or closely paraphrase a used title, and differ clearly from each other
- can be supported by **authoritative https sources**: US government (.gov: CFPB, IRS, FTC, FDIC, Federal Reserve,
  SSA, BLS, Investor.gov), established non-profits, or primary research. Avoid other blogs, affiliate sites,
  forums and sources behind paywalls. Prefer sources from the last two years for anything that changes yearly.

For each topic it returns: a working title, the angle in one sentence, and 2–5 sources (title + https URL) with the
specific facts each one supports. It must open every URL and confirm it loads and says what is claimed.

## 3. Write (three subagents, in parallel)

One writer per topic, given that topic's brief and sources. Each returns one draft:

| Field | Rule |
|---|---|
| `slug` | lower-case words joined by hyphens, `^[a-z0-9]+(-[a-z0-9]+)*$`, ≤ 120 chars, not a used slug |
| `title` | ≤ 200 chars |
| `summary` | one or two sentences, ≤ 500 chars |
| `bodyMarkdown` | Markdown, 700–1,200 words, ≤ 40,000 chars |
| `sources` | 1–10 of `{ "title", "url" }`, every `url` https |

Writing rules for the body:

- Start with a short intro paragraph, then `##` sections. No `#` heading: the page shows the title. No raw HTML.
- Plain, friendly, specific. Concrete steps a reader can act on this week.
- Every figure, limit, rate, date or rule must come from a listed source, with the year it applies to
  (e.g. "the 2026 IRA contribution limit"). Link the source inline where the claim is made.
- General education, not individual advice. No product, bank or brokerage recommendations, no promises of returns,
  and no claims about VaultBudget AI's features.
- No personal data, real people or invented anecdotes presented as true.

## 4. Review (one subagent per draft)

A separate reviewer for each draft, not its writer. The reviewer:

1. Lists every factual claim in the draft.
2. Opens the cited sources and checks each claim against them: numbers, years, names and conditions.
3. Fixes a claim the source supports differently, and **removes** any claim no source supports. It does not add
   new facts.
4. Checks the field rules in the table above and the writing rules.
5. Returns the corrected draft plus `reviewNotes` (≤ 4,000 chars) for the admin: how many claims were checked, what
   was changed or removed, and anything the admin should look at. Or it returns `FAIL` with the reason, if the draft
   cannot be fixed without new research.

A failed draft gets one more pass: a new writer on the same brief, then a new review. If fewer than 3 drafts pass,
stop **without posting** and report why. The endpoint takes 3–5 drafts and saves all or none.

## 5. Submit (one call)

Write the payload to `payload.json` in the scratch directory and check it parses (`python3 -m json.tool`):

```json
{ "drafts": [ { "slug": "", "title": "", "summary": "", "bodyMarkdown": "", "sources": [ { "title": "", "url": "" } ], "reviewNotes": "" } ] }
```

```bash
curl -sS -o response.json -w '%{http_code}' -X POST \
  -H "Content-Type: application/json" -H "X-Blog-Ingest-Key: $BLOG_INGEST_API_KEY" \
  --data @payload.json "$API_BASE/api/admin/blog/drafts"
```

- `201`: done. The body has `batchId` and `draftIds`.
- `400`: the body names the fields (`Drafts[1].Slug`). Fix only those, once, and resend. A taken slug gets a new
  slug. If it fails again, stop.
- `401` or `404`: the key is wrong or not configured on the API. Stop; do not retry.
- Anything else: retry once after 30 seconds, then stop.

## Report

End with a short report: the 3 titles and slugs, sources per draft, what each reviewer changed, the HTTP status
and `batchId`. On failure, the step that failed and why. Never include the key.
