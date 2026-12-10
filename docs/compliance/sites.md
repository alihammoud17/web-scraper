# Site compliance notes

How each target site is crawled politely and within its rules. The crawler identifies itself with
`Crawler__UserAgent`, which includes a contact address. Every open point has been checked; none is pending (2026-12-03).
Theme since 2026-11-29: **Jenkins & CI/CD automation** (see "Theme history" below and ADR 0014).

**Re-checked 2026-12-03 (P13):** the three robots.txt files are unchanged (jenkins.io 404; Artifact Hub the app's HTML
page, no rules; the forum identical to the fixture `jenkins-community.txt`), and Artifact Hub's banner (the
`artifacthub:motd` meta tag) announces no maintenance (a KubeCon notice, severity "info").

**Re-checked 2026-12-07 (P15a, before Phase 2): unchanged.** Each check was one request with our User-Agent.
- **robots.txt:**
  - [jenkins.io](https://www.jenkins.io/robots.txt): 404;
  - [Artifact Hub](https://artifacthub.io/robots.txt): 200 `text/html`, the app's page, with no `User-agent` lines;
  - [the forum](https://community.jenkins.io/robots.txt): byte-identical to the fixture.
- **Artifact Hub's banner:** a KubeCon Europe 2027 notice, severity "info", so no maintenance.
- **Terms and licences**, read in full:
  - [jenkins.io `LICENSE.adoc`](https://github.com/jenkins-infra/jenkins.io/blob/master/LICENSE.adoc): content CC BY-SA
    4.0 "unless otherwise stated", code MIT;
  - the [LF Terms of Use](https://www.linuxfoundation.org/legal/terms) ("Revised November 16, 2020"): still no clause on
    robots, scraping, data mining, machine learning or AI;
  - the forum's `/tos`: still a 302 to the [Jenkins Code of Conduct](https://www.jenkins.io/project/conduct/).

**Re-checked 2026-12-09 (P15c, before the live re-crawl): one change, Artifact Hub's robots.txt.**
- **robots.txt:**
  - jenkins.io: still 404;
  - **Artifact Hub: now a real robots file** (200 `text/plain`; still app HTML on 2026-12-07): `User-agent: *` / `Disallow: /api/v1/packages/*/*/views$`,
    the package-view counter. It matches the site's "Harden package views tracking" change (artifacthub/hub #4976,
    2026-12-07), against crawler sweeps that inflate view counts. Our crawl never requests that URL itself, but every
    package page we render runs the site's script, which POSTs to it after a few seconds. That script already skips
    automated browsers (`navigator.webdriver`), and the server filters bot User-Agents. **We don't rely on that:**
    since P15c the worker's browser aborts any request to that path (`PlaywrightBrowser.IsBlocked`), so a rendered
    page can never request a disallowed URL. Our own pages (`/packages/…`) stay allowed;
  - the forum: identical to the fixture (apart from the fixture's comment line).
- **Artifact Hub's banner:** the KubeCon Europe 2027 notice, severity "info", so no maintenance.

**Rates.** None of the sites publishes a rate limit or a `Crawl-delay`. The values below are our own, deliberately gentle,
and seeded in `sites` (`SiteSeed.cs`); a model test keeps every real site at ≤ 1 req/s. The rate limit is shared by all
workers (Redis token bucket, ADR 0011), so adding workers never makes a site see more requests.

**Bot challenges.** If a site ever answers with a challenge page (Cloudflare "Just a moment", a captcha), stop: never
bypass it; choose a fallback site.

| Site | robots.txt | Terms and licence | Rate limit | Scope and notes |
|---|---|---|---|---|
| **jenkins.io** (`jenkins-io`, Site A, static) | **None:** `/robots.txt` answers 404 (checked 2026-11-29). Under RFC 9309 a 4xx means "allow all". | Website content: **CC BY-SA 4.0** "unless otherwise stated" (the site's source repository, `jenkins-infra/jenkins.io`, `LICENSE.adoc`, section "Content"); the site's code is MIT (`/license/`). The footer (web component `jio-footer`, © CD Foundation / The Linux Foundation) links the **Linux Foundation Terms of Use** and Privacy Policy. The LF Terms of Use (revised 16 Nov 2020, read in full) have no clause on robots, scraping, data mining or AI. | **1 req/s** (decided 2026-11-29): static pages behind a CDN, the official project site; the common courtesy rate. The crawl's budget is 300 pages (P9): 5 min. | Prefixes `/doc/` and `/blog/`. Pages are server-rendered: titles, text, tables and code are in the raw HTML (checked on `/doc/book/pipeline/jenkinsfile/` and `/doc/pipeline/steps/workflow-basic-steps/`). Attribution: "© Jenkins project, CC BY-SA 4.0" with the page URL; share-alike applies to anything we publish from it. |
| **Artifact Hub** (`artifacthub`, Site B, JS-rendered) | **Found 2026-12-09 (P15c):** a real robots file that disallows only the package-view counter `/api/v1/packages/*/*/views$`, which the browser blocks (see "Re-checked 2026-12-09" above). **Before:** `/robots.txt` answered **200 `text/html`**: the single-page app's index page, not a robots file (fixture `artifacthub-html.txt`; re-checked 2026-11-29 for P9). It contains no groups, so it parses as "no rules" = allowed. | **LF Terms of Use apply** (checked 2026-11-29, P9): they are the "Terms and Conditions of Use for the Linux Foundation's Web Sites" ("by using Linux Foundation websites you are agreeing…"), and Artifact Hub's footer states "© The Linux Foundation. All rights reserved." and links the LF Privacy Policy and Trademark Usage (source: `web/src/layout/navigation/Footer.tsx` in `artifacthub/hub`). The site doesn't link the terms itself, and has no terms page (`/terms` is an empty app shell); the repository has no terms document (only `LICENSE`, Apache-2.0 for the software, `GOVERNANCE.md`, `SECURITY.md`). The LF terms have no clause on robots, scraping, data mining or AI (read in full for P8). Package READMEs and metadata belong to their **publishers** (each package names its repository; a licence where the publisher gives one). **Republishing (P12 sample export, 2026-12-02):** only 8 of 136 crawled packages name a licence in their metadata. When a package names none, the export uses the `LICENSE` of its **source repository** on GitHub, identified by the manifest the package page links (Red Hat: the manifest's `tekton.dev/source`) and checked by hand, with evidence and date, in [`artifacthub-repository-licences.csv`](artifacthub-repository-licences.csv); the document is marked `licenseSource: "repository"`. Packages without either licence are republished as metadata and link only, never their README text. | **0.2 req/s** (decided 2026-11-29): one navigation loads the app plus its API calls. Measured with images, fonts and media blocked (2026-11-29): **13–14 requests for a search page, 22–33 for a package page**, all to `artifacthub.io` except 2 to `cncf.github.io`. So one navigation costs the site far more than one request; at 0.2 req/s the peak is about 6 requests per second. | Prefixes for P9: `/packages/search`, `/packages/tekton-task`, `/packages/tekton-pipeline`, `/packages/argo-template` (package pages link related Helm charts, KCL modules and Tekton step actions, which stay out). Seeds: the search pages of Tekton tasks, Tekton pipelines and Argo templates (`kind=7&kind=11&kind=18`, 20 packages per page, 22 pages on 2026-11-29); search pagination is buttons, not links, so pages are seeded explicitly. **Rendered checks (2026-11-29, P8 and P9): no challenge on search, package, not-found or `/terms` pages.** Cite the package page and its publisher. **Maintenance: never run a live crawl or check during an announced window; look at the site's banner first** (announced: 30 Nov 2026, 07:00–11:00 UTC). |
| **Jenkins community forum** (`jenkins-community`, Site C, Discourse, paginated) | `User-agent: *` disallows `/admin/`, `/auth/`, `/assets/js/browser-update*.js`, `/email/`, `/session`, `/user-api-key`, `/*?api_key*`, `/badges`, `/my`, `/search`, `/tag/*/l`, `/g`, `/t/*/*.rss`, `/c/*.rss`; named SEO bots (mauibot, semrushbot, ahrefsbot, blexbot, seo spider) get `Disallow: /`. `/u/` (user pages) is allowed. Fixture `jenkins-community.txt`, captured 2026-11-29. | The forum's "Terms of Service" link (`/tos`) redirects to the **Jenkins Code of Conduct** (`jenkins.io/project/conduct/`); `/privacy` is the standard Discourse privacy policy (nothing on crawling). **Licence of posts: not stated (checked 2026-12-03, P13).** Read: the forum's footer (Home, Categories, Guidelines, Terms of Service, Privacy Policy, "Powered by Discourse"), `/about` (admins and moderators from the Jenkins project), `/faq` (redirects to `/guidelines`: "Post only your own stuff"; its "Terms of Service" section links `/tos`), `/tos` (the Code of Conduct: behaviour only, no licence; the page's own text is Contributor Covenant 3.0, CC BY-SA 4.0), `jenkins.io/chat/` ("The Jenkins Community forum is the project's discussion board") and the LF Terms of Use. The LF terms license non-code user submissions under **CC BY 3.0**, but their scope is "Linux Foundation websites" ("This Web site is a service made available by the Linux Foundation"), and the forum, on Discourse's hosting and run by Jenkins project admins, never names or links them; only the jenkins.io page `/tos` lands on links them in its footer. **Decision (the user's, 2026-12-03): treated as unlicensed.** Crawling stays allowed (robots.txt, no clause against it), but the public sample export carries forum topics as **metadata and links only**, never post text, the same rule as unlicensed Artifact Hub packages. We still link every topic. | **0.5 req/s** (decided 2026-11-29): a community-run Discourse instance, so slower than the CDN-served docs. | Prefixes `/t/` (topics), `/latest` and `/c/` (listings: 30 topics per page, plain "next" links `?page=N`). Since P9 listings are pagination: they stay at depth 0 and their topics are depth 1, so a 600-page crawl (20 min at 0.5 req/s) reaches 500+ pages without following topic-to-topic links. **Excluded even though robots.txt allows them:** `/u/` (user profiles are personal data) and the per-topic `.md`/`.rss` alternates (`ExcludedPathPatterns`). Discourse serves **plain HTML to crawler user agents, and ours is one**: we read that HTML (`div.crawler-post` per post), **never the `.json` API**. Store author handles only, as attribution; no avatars, emails or profile data. |
| `testsite`, `testsite-bench`, `testsite-versions` | Our own (`/private/` disallowed). | Our own. | 5, 200 and 5 req/s. | Local only (`tools/Scraper.TestSite`, reachable only inside the compose network): politeness demo, worker benchmark, versioning demo. |

## Phase 2 compliance gate
Phase 2 runs RAG over the crawled content (plain RAG only, ADR 0019). A site's content may feed Phase 2 only if all of these hold:
1. robots.txt and the terms allow crawling it (checked and recorded above, with dates);
2. no clause forbids AI use, text and data mining or "source material for generative AI" (the reason Rockstar Newswire was
   ruled out);
3. every answer **cites the source page and its licence** (CC BY-SA 4.0 for jenkins.io, the publisher's or source
   repository's licence for Artifact Hub packages). Forum posts have **no stated licence** (2026-12-03): an answer may
   use them only as short quotes with the topic's link, never republish post text;
4. **nothing is used to train or fine-tune a model.** Checked against the model providers (2026-12-07, ADR 0020):
   - **Anthropic:** the [Commercial Terms](https://www.anthropic.com/legal/commercial-terms) (effective Jun 17, 2025),
     §B: "Anthropic may not train models on Customer Content from Services". Inputs and outputs are Customer Content.
   - **Ollama** runs locally, so no content leaves the machine. The model licences:
     - `nomic-embed-text` v1.5: Apache-2.0, per its [model card](https://huggingface.co/nomic-ai/nomic-embed-text-v1.5);
     - `llama3.2`: the [Llama 3.2 Community License](https://www.llama.com/llama3_2/license/), which grants use with
       no commercial / non-commercial split. It asks for "Built with Llama" only when the model is distributed. Its EU
       restriction in the [Acceptable Use Policy](https://www.llama.com/llama3_2/use-policy/) covers only the
       multimodal models, not the text-only 1B and 3B models.
5. personal data is minimized:
   - forum author handles only, for attribution;
   - no `/u/` pages, avatars or emails;
   - post text that names people is cited, never republished in bulk;
   - in Phase 2, handles live in chunk metadata, never in chunk text, and email addresses in the text are masked
     (ADR 0019). Built in P16a: post headings lose their handle (`chunks.author_handles` keeps it), "@handle" mentions
     of a topic's post authors become `@user`, and emails become `[email]`. A handle a poster wrote as an ordinary word
     (a signature, a URL) is post text and is left as written;
6. use stays non-commercial and academic.

All three current sites pass points 1–2 as of 2026-11-29 (re-checked 2026-12-03 and 2026-12-07). The model providers pass point 4 (2026-12-07). Points 3–6 are obligations on Phase 2.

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
