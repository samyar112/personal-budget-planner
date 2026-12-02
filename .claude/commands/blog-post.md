---
description: Research, write and fact-check 3 personal finance blog drafts, then submit them as one batch for an admin to choose from
---

# Daily blog drafts

You are running VaultBudget AI's blog pipeline (issue P29). Produce **3 drafts on 3 distinct topics**, each checked
claim by claim against its cited sources, and submit them in **one** POST. Nothing you send is published: an admin
picks one draft at `/admin/blog` and the rest of the batch is rejected.

This file is the reference copy. The daily cloud scheduled task holds the same text inline (it has no repo
checkout), so a change here must be copied to the task too.

Arguments: `$ARGUMENTS`. If it contains `dry-run`, do every step except the POST in step 5, and print the payload
instead.

## Scope: personal finance only

Every topic must be **personal finance**: decisions an individual or household makes about their own money. In
scope: budgeting, saving and emergency funds, debt and paying it down, credit reports and scores, bills and
subscriptions, banking, personal taxes, retirement basics, insurance basics, and financial safety (fraud, scams,
identity theft).

Out of scope, never pick these: business or corporate finance, market news or predictions, individual stock, fund or
crypto picks, trading, economic or political commentary, real estate investing, product or company reviews, and
anything not about managing personal money. If a topic is borderline, choose a different one.

## Setup

- `API_BASE` = `https://vaultbudgetai.vercel.app`. Always go through this public `/api` route, never the Pi directly.
- **Authentication is added for you.** In the cloud environment, a network secret attaches the `X-Blog-Ingest-Key`
  header to every request to `vaultbudgetai.vercel.app`. Do not send that header yourself, do not look for a key in
  environment variables, and never try to read or print the header's value. A `401` from the API means the network
  secret is missing or wrong: stop and report that. The key never appears in this repository.
- Run outside that environment (for example locally), there is no secret: only `dry-run` works, and step 1 uses the
  public list `GET $API_BASE/api/blog?pageSize=50` (published posts only) instead.
- Never use `curl -v` or `set -x`.
- Work in a scratch directory (`mktemp -d`). Do not change, commit or push anything in the repository.

## 1. Topics already used

```bash
curl -sS --fail-with-body "$API_BASE/api/admin/blog/drafts/topics"
```

It returns `{"items":[{"slug","title","status"}]}` for every post: `Draft`, `Published` and `Rejected`. All of them
count as used. If this returns 401, stop and report that the network secret is not working. If it fails to connect,
stop and report that the environment's network access does not allow the host.

## 2. Research (one subagent)

Give a research subagent the used titles and the **Scope** section above, and ask it for **3 topics** that:

- are within the personal finance scope above, for a US reader managing a household budget
- do not repeat or closely paraphrase a used title, and differ clearly from each other (three different scope
  categories)
- can be supported by **authoritative https sources**: US government (.gov: CFPB, IRS, FTC, FDIC, Federal Reserve,
  SSA, BLS, Investor.gov), established non-profits, or primary research. Avoid other blogs, affiliate sites, forums
  and sources behind paywalls. Prefer sources from the last two years for anything that changes yearly.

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

1. Confirms the draft is within the personal finance scope. If not, it returns `FAIL`.
2. Lists every factual claim in the draft.
3. Opens the cited sources and checks each claim against them: numbers, years, names and conditions.
4. Fixes a claim the source supports differently, and **removes** any claim no source supports. It does not add new
   facts.
5. Checks the field rules in the table above and the writing rules.
6. Returns the corrected draft plus `reviewNotes` (≤ 4,000 chars) for the admin: how many claims were checked, what
   was changed or removed, and anything the admin should look at. Or it returns `FAIL` with the reason, if the draft
   cannot be fixed without new research.

A failed draft gets one more pass: a new writer on the same brief (or a new in-scope topic, if it failed on scope),
then a new review. If fewer than 3 drafts pass, stop **without posting** and report why. The endpoint takes 3–5
drafts and saves all or none.

## 5. Submit (one call)

Write the payload to `payload.json` in the scratch directory and check it parses (`python3 -m json.tool`):

```json
{ "drafts": [ { "slug": "", "title": "", "summary": "", "bodyMarkdown": "", "sources": [ { "title": "", "url": "" } ], "reviewNotes": "" } ] }
```

```bash
curl -sS -o response.json -w '%{http_code}' -X POST \
  -H "Content-Type: application/json" \
  --data @payload.json "$API_BASE/api/admin/blog/drafts"
```

- `201`: done. The body has `batchId` and `draftIds`.
- `400`: the body names the fields (`Drafts[1].Slug`). Fix only those, once, and resend. A taken slug gets a new
  slug. If it fails again, stop.
- `401` or `404`: the network secret is wrong or the key is not configured on the API. Stop; do not retry.
- Anything else: retry once after 30 seconds, then stop.

## Report

End with a short report: the 3 titles and slugs, sources per draft, what each reviewer changed, the HTTP status
and `batchId`. On failure, the step that failed and why.
