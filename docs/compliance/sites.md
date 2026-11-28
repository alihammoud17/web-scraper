# Site compliance notes

How each target site is crawled politely and within its rules. The crawler identifies itself with
`Crawler__UserAgent`, which includes a contact address. Anything marked **TODO: verify** has not
been confirmed yet.

**Rates.** None of the sites publishes a rate limit or a `Crawl-delay`. The values below are our own, deliberately
gentle, and seeded in `sites` (`SiteSeed.cs`); a model test keeps every real site at ≤ 1 req/s. The rate limit is
shared by all workers (Redis token bucket, ADR 0011), so adding workers never makes a site see more requests.

| Site | robots.txt | Terms | Rate limit | Notes |
|---|---|---|---|---|
| **GTA BOOM** (`gtaboom.com`, Site A since 2026-11-29) | One group, `User-Agent: *`: `Allow: /`, `Allow: /api/cheats/`; `Disallow:` `/account`, `/account-deletion`, `/bookie/me`, `/matchmaking/login`, `/matchmaking/onboarding`, `/newsletter`, `/newsletter/`, `/preview/`, `/api`. No named-bot rules, no `Crawl-delay`, no Content-Signal; two `Sitemap:` lines (fixture `tests/Scraper.Domain.Tests/Fixtures/robots/gtaboom.txt`, captured 2026-11-29). | **Read in full on 2026-11-29** ([Terms of Use](https://www.gtaboom.com/terms-of-use-f4c3), no date shown): "Any non-user generated content (i.e. our content) is licensed under a Creative Commons Attribution-NonCommercial-ShareAlike 4.0 International License." Users license their submissions to GTA BOOM only. No clause on robots, scraping, bots, automated access, data mining or AI. See the licence conditions below. | **0.5 req/s** (decided 2026-11-29). An independent publication: the same gentle rate as the other sites. Depth 3 and 200 pages give database pages 1–4 and **144 vehicle pages** (about 155 requests, 5–6 min). | Vehicle pages (`/vehicles/<name>-<4 hex>`) are server-rendered (Next.js): every spec is in the raw HTML. They link to no other vehicles, so the crawl starts at the vehicles database (`/gta-v-vehicles-database-1fbe`, 48 per page, `/page/N`). Allowed prefixes: `/vehicles` and the database page. |
| **Rockstar Newswire** (`rockstargames.com/newswire`) | No rule for generic crawlers; it only blocks named bots (ia_archiver, CCBot, GPTBot, ClaudeBot, Meta-ExternalAgent and others). | **Read in full on 2026-11-28 (version "Last Updated: February 28, 2025"): conflicts with Phase 2, see below.** | 0.2 req/s, ≤ 200 pages (seeded). | **Being replaced as Site B (decided 2026-11-28; the switch is the first step of P8).** Stay on `/newswire` pages only; never touch Social Club or anything that needs a login. **Headless check passed (2026-11-27):** headless Chromium (Playwright 1.65.1) with our User-Agent, images/fonts/media blocked, got HTTP 200, title "Newswire - Rockstar Games" and 21 article links (`/newswire/article/…`) in about 2.4 s, with no challenge page or captcha. Two page loads in total. **AI crawlers:** robots.txt blocks named AI bots (ClaudeBot, GPTBot, CCBot, cohere-ai, Meta-ExternalAgent and others); our bot isn't one of them. |
| **GTA5-Mods.com** | Disallows `/*/*/download/*` in each category and `/search/*`; lists a sitemap. | **Read in full on 2026-11-28** ([Terms of Use](https://www.gta5-mods.com/terms), no date shown; [Privacy Policy](https://www.gta5-mods.com/privacy), last updated 2025-08-27): no clause on robots, spiders, scraping, bots, automated access, data mining or AI. The only content licence runs from users to the site ("User Content"); nothing restricts visitors. | **0.5 req/s** (decided 2026-11-28). Behind Cloudflare: gentle enough to never look like a burst. 884+ listing pages plus details fit the 1000-page budget in about 35 min. | Behind Cloudflare. A curl with our User-Agent returned 200 (tested 2026-11-23). If a challenge ever appears, stop and don't bypass it. Never follow download links. Store mod authors' usernames only as the author field; don't crawl profiles. Mod descriptions are the authors' content: store them for the project, credit the author and link the source page. |
| `testsite`, `testsite-bench` | Our own (`/private/` disallowed). | Our own. | 5 req/s and 200 req/s. | Local only (`tools/Scraper.TestSite`, reachable only inside the compose network). `testsite` is the politeness demo; `testsite-bench` is the same container under a second host name for the worker benchmark. |

## GTA BOOM licence conditions (CC BY-NC-SA 4.0)
GTA BOOM's own content is licensed CC BY-NC-SA 4.0 (attribution, non-commercial, share-alike). Users' submissions are
licensed to GTA BOOM only, not to us. So:
- **Credit and source:** every GTA BOOM document keeps its source URL (`documents.page_id` → `pages.url`) and is credited
  to GTA BOOM.
- **No user content:** never store user comments or Q&A (the vehicle pages have none today; the HTML cleaner drops comment
  sections and the extractor reads only the vehicle content).
- **No images:** never store images (they are often Rockstar's); the cleaner removes `img`, `picture` and `figure`.
- **Exports:** anything exported or published from GTA BOOM text (P11 sample data, the report) carries
  "CC BY-NC-SA 4.0, © GTA BOOM" with a link to the source page, and stays non-commercial and share-alike.

## Rockstar Games Terms of Service (read 2026-11-28)
Source: [rockstargames.com/legal](https://www.rockstargames.com/legal), US version, "Last Updated: February 28, 2025".
The page is rendered by JavaScript, so it was read with one headless page load (HTTP 200, no challenge), like the
2026-11-27 Newswire check. The Terms define the "Services" as "our games, apps, products, websites, and other
services", so they cover the Newswire pages.

| Section | What it says | What it means for us |
|---|---|---|
| §2.2 Personal, Non-Commercial Use Only | A licence "to access and use the Services … for your personal, non-commercial enjoyment". | An academic project is non-commercial, but storing and reprocessing articles stretches "personal enjoyment". |
| §2.3 Restrictions | No right to "copy … distribute … create derivative works … or otherwise exploit the Services (including the Content)". And: nothing in the licence "authorizes the use of the Services (including the Content) … in any manner to develop, train, enhance, or provide source material for, or promote, any Generative AI Tools; and any such uses are hereby explicitly prohibited." | **Blocker.** Phase 2 runs RAG over the crawled content: an AI model answers from it, which is providing source material for a Generative AI Tool. |
| §6.4(3) No Technical Exploits | You will not use any "script, bot, unauthorized mod, or other methods that interact with the Services resulting in a breach this Agreement. This includes any such methods that collect information or user data". | Only applies together with a breach, but it names information-collecting bots, so a crawler is at best a grey area. |
| (none) | No blanket "no robots / spiders / scrapers" clause (unlike Fandom, below). | Not forbidden outright, but §2.3 rules out the Phase 2 use. |

Not read: the per-site "Community Standards" that §6.3(11) incorporates by reference (moot after the decision below).

**Decision (2026-11-28):** replace Rockstar Newswire as Site B with another JS-rendered site whose terms allow
crawling and AI use. This matches the Fandom precedent and is the easiest choice to defend in the report.
Phase 1 doesn't crawl Newswire in the meantime: `POST /crawls` rejects browser sites until P8. P8 starts by choosing
the replacement, checking its robots.txt, terms and a headless load, and replacing the `newswire` seed.

## Replaced
Not ruled out, but replaced by a site with a stronger compliance story.

| Site | Replaced by | Why |
|---|---|---|
| GTACars.net (Site A until 2026-11-29) | GTA BOOM | It has no terms page (`/terms` returns 404), so its content's licence is unknown; GTA BOOM licenses its content CC BY-NC-SA 4.0 and has one page per vehicle. The notes from 2026-11-23 for reference: robots.txt disallowed only `/api/` for generic crawlers and blocked named SEO bots; planned at 0.5 req/s; never call `/api/`. |

## Ruled out

| Site | Reason |
|---|---|
| GTA Wiki (Fandom) | Its Terms of Use forbid robots, spiders and scrapers without written permission. |
| GTALens | Behind a Cloudflare challenge page. |
| Rockstar Newswire | Terms of Service §2.3 explicitly forbid using its content as source material for Generative AI Tools, which Phase 2 RAG does; §6.4(3) also covers information-collecting bots (read 2026-11-28). Still seeded until P8 replaces it. |
