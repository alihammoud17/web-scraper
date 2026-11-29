# Site compliance notes

How each target site is crawled politely and within its rules. The crawler identifies itself with
`Crawler__UserAgent`, which includes a contact address. Anything marked **TODO: verify** has not been confirmed yet.
Theme since 2026-11-29: **Jenkins & CI/CD automation** (see "Theme history" below and ADR 0014).

**Rates.** None of the sites publishes a rate limit or a `Crawl-delay`. The values below are our own, deliberately gentle,
and seeded in `sites` (`SiteSeed.cs`); a model test keeps every real site at ≤ 1 req/s. The rate limit is shared by all
workers (Redis token bucket, ADR 0011), so adding workers never makes a site see more requests.

**Bot challenges.** If a site ever answers with a challenge page (Cloudflare "Just a moment", a captcha), stop: never
bypass it; choose a fallback site.

| Site | robots.txt | Terms and licence | Rate limit | Scope and notes |
|---|---|---|---|---|
| **jenkins.io** (`jenkins-io`, Site A, static) | **None:** `/robots.txt` answers 404 (checked 2026-11-29). Under RFC 9309 a 4xx means "allow all". | Website content: **CC BY-SA 4.0** "unless otherwise stated" (the site's source repository, `jenkins-infra/jenkins.io`, `LICENSE.adoc`, section "Content"); the site's code is MIT (`/license/`). The footer (web component `jio-footer`, © CD Foundation / The Linux Foundation) links the **Linux Foundation Terms of Use** and Privacy Policy. The LF Terms of Use (revised 16 Nov 2020, read in full) have no clause on robots, scraping, data mining or AI. | **1 req/s** (decided 2026-11-29): static pages behind a CDN, the official project site; the common courtesy rate. 150 pages take 2.5 min. | Prefixes `/doc/` and `/blog/`. Pages are server-rendered: titles, text, tables and code are in the raw HTML (checked on `/doc/book/pipeline/jenkinsfile/` and `/doc/pipeline/steps/workflow-basic-steps/`). Attribution: "© Jenkins project, CC BY-SA 4.0" with the page URL; share-alike applies to anything we publish from it. |
| **Artifact Hub** (`artifacthub`, Site B, JS-rendered) | `/robots.txt` answers **200 `text/html`**: the single-page app's index page, not a robots file (fixture `artifacthub-html.txt`). It contains no groups, so it parses as "no rules" = allowed. | No terms page: `/terms` is an empty app shell. The rendered footer (headless load, 2026-11-29) shows "Apache License 2.0" (the Artifact Hub software) and Linux Foundation links (Privacy Policy, Trademark Usage); Artifact Hub is a CNCF / Linux Foundation project, so the **LF Terms of Use** apply. Package READMEs and metadata belong to their **publishers** (each package names its repository and licence). **TODO: verify** whether Artifact Hub states terms anywhere else. | **0.2 req/s** (decided 2026-11-29): one navigation loads the app plus its API calls: **14 requests for a search page, 32 for a package page** (measured 2026-11-29), so one page costs the site far more than one request. | Prefix `/packages`. Seeded here; crawled with Playwright in P9 (Tekton tasks and pipelines, Argo templates: search `kind=7`, `kind=11`, `kind=18`, 20 packages per page). The headless check found no challenge. A maintenance banner announced downtime on 30 Nov 2026, 07:00–11:00 UTC. Cite the package page and its publisher. |
| **Jenkins community forum** (`jenkins-community`, Site C, Discourse, paginated) | `User-agent: *` disallows `/admin/`, `/auth/`, `/assets/js/browser-update*.js`, `/email/`, `/session`, `/user-api-key`, `/*?api_key*`, `/badges`, `/my`, `/search`, `/tag/*/l`, `/g`, `/t/*/*.rss`, `/c/*.rss`; named SEO bots (mauibot, semrushbot, ahrefsbot, blexbot, seo spider) get `Disallow: /`. `/u/` (user pages) is allowed. Fixture `jenkins-community.txt`, captured 2026-11-29. | The forum's "Terms of Service" link (`/tos`) redirects to the **Jenkins Code of Conduct**; `/privacy` is the standard Discourse privacy policy (nothing on crawling). The LF Terms of Use license non-code user submissions under **CC BY 3.0** (code under BSD). **TODO: verify** that the LF terms cover community.jenkins.io: the forum doesn't link them itself (jenkins.io does). Either way we attribute every post to its author handle and link the topic. | **0.5 req/s** (decided 2026-11-29): a community-run Discourse instance, so slower than the CDN-served docs. | Prefixes `/t/` (topics), `/latest` and `/c/` (listings: 30 topics per page, plain "next" links `?page=N`). **Excluded even though robots.txt allows them:** `/u/` (user profiles are personal data) and the per-topic `.md`/`.rss` alternates (`ExcludedPathPatterns`). Discourse serves **plain HTML to crawler user agents, and ours is one**: we read that HTML (`div.crawler-post` per post), **never the `.json` API**. Store author handles only, as attribution; no avatars, emails or profile data. |
| `testsite`, `testsite-bench`, `testsite-versions` | Our own (`/private/` disallowed). | Our own. | 5, 200 and 5 req/s. | Local only (`tools/Scraper.TestSite`, reachable only inside the compose network): politeness demo, worker benchmark, versioning demo. |

## Phase 2 compliance gate
Phase 2 runs RAG / GraphRAG over the crawled content. A site's content may feed Phase 2 only if all of these hold:
1. robots.txt and the terms allow crawling it (checked and recorded above, with dates);
2. no clause forbids AI use, text and data mining or "source material for generative AI" (the reason Rockstar Newswire was
   ruled out);
3. every answer **cites the source page and its licence** (CC BY-SA 4.0 for jenkins.io, CC BY 3.0 for forum posts, the
   publisher for Artifact Hub packages);
4. **nothing is used to train or fine-tune a model**;
5. personal data is minimized: forum author handles only, as the attribution CC BY requires; no `/u/` pages, avatars or
   emails; post text that names people is cited, never republished in bulk;
6. use stays non-commercial and academic.

All three current sites pass points 1–2 as of 2026-11-29; points 3–6 are obligations on Phase 2.

## Theme history
The project started with GTA V vehicles and updates (2026-11-23). Every site considered, and why it was kept, replaced or
ruled out:

| Site | Checked | Outcome |
|---|---|---|
| GTA Wiki (Fandom) | 2026-11-23 | **Ruled out:** its Terms of Use forbid robots, spiders and scrapers without written permission. |
| GTALens | 2026-11-23 | **Ruled out:** behind a Cloudflare challenge page. |
| GTACars.net | 2026-11-23 | Site A until 2026-11-29. **Replaced** by GTA BOOM: no terms page (`/terms` 404), so its content's licence was unknown. |
| GTA BOOM | 2026-11-29 | Site A for P7 (content CC BY-NC-SA 4.0, server-rendered vehicle pages). Compliant; **dropped with the theme**. |
| GTA5-Mods.com | 2026-11-23, terms read in full 2026-11-28 | Site C (no clause on automated access or AI). Compliant; **dropped with the theme**. |
| Rockstar Newswire | headless check 2026-11-27, Terms of Service read in full 2026-11-28 | **Ruled out:** Terms §2.3 forbid using the content "to develop, train, enhance, or provide source material for … any Generative AI Tools" (Phase 2 RAG is exactly that); §6.4(3) also covers information-collecting bots. |
| Plebmasters Forge | robots.txt read 2026-11-29 | **Ruled out:** the Cloudflare-managed block at the top says `User-agent: *` / `Allow: /`, but the operator's own section ends with `User-agent: *` / `Disallow: /` after allow-listing only named search engines and user-triggered agents. RFC 9309's tie-break would technically let us in; the operator's intent is a disallow, so we don't crawl it. |

**Why the theme changed (2026-11-29):** the brief needs one JS-rendered site, and no compliant JS-rendered GTA site was
found (Newswire: Gen-AI clause; Forge: robots.txt). Jenkins & CI/CD automation has three real sites with clear licences
and permissive robots rules, including a JS-rendered one (Artifact Hub). P7's generic pipeline (cleaner, validator,
versioning, incremental crawls) was kept; only the site-specific parts were replaced (P8, ADR 0014).

## Ruled out (current theme)
None yet.
