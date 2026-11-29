# P8: Theme switch to Jenkins & CI/CD automation

- **Date:** 2026-11-29
- **Milestone:** M3 Content pipeline
- **Branch:** `p8-theme-switch` (from `main` at `cef8179`)
- **Goal:** Replace the GTA sites with Jenkins & CI/CD automation everywhere: seeds, extractors, fixtures, type, field and
  enum names, tests, scripts and docs. The generic pipeline (P3–P7) keeps working unchanged. Site B (Artifact Hub) is
  seeded here; P9 fetches it with Playwright.
- **Status:** done (PR #6)
- **Approval:** approved in plan mode (2026-11-29)

## Context
No compliant JS-rendered GTA site exists:
- Rockstar Newswire's Terms §2.3 forbid using its content for generative AI.
- Plebmasters Forge's robots.txt ends, in the operator's own section, with `User-agent: *` / `Disallow: /` after an
  allow-list of search engines that doesn't include our bot.

The planning chat therefore switched the theme to Jenkins & CI/CD automation on 2026-11-29:
- **A:** jenkins.io (static)
- **B:** Artifact Hub (JS-rendered: Tekton and Argo packages)
- **C:** community.jenkins.io (a Discourse forum, paginated)

P7 built a generic pipeline (cleaner, validator, versioning, incremental re-queue) plus GTA-specific extractors, types,
seeds and fixtures. P8 replaces the GTA-specific parts; the generic ones stay.

## Drift check (2026-11-29, live checks with our User-Agent)
| # | Finding | Effect on P8 |
|---|---|---|
| 1 | **jenkins.io has no robots.txt** (404, an HTML 404 page) | RFC 9309 and `RobotsTxt.FromResponse`: a 4xx means allow all; a test asserts it. Scope comes from our prefixes (`/doc/`, `/blog/`) |
| 2 | **community.jenkins.io robots.txt:** `User-agent: *` disallows `/admin/`, `/auth/`, `/email/`, `/session`, `/user-api-key`, `/*?api_key*`, `/badges`, `/my`, `/search`, `/tag/*/l`, `/g`, `/t/*/*.rss`, `/c/*.rss`; named SEO bots get `Disallow: /`; `/u/` is allowed | We exclude `/u/` ourselves (personal data). Captured as a fixture with tests |
| 3 | **artifacthub.io/robots.txt answers 200 `text/html`** (the SPA's index page) | Parses as no groups → allow all. A fixture test pins it |
| 4 | **Discourse serves plain "crawler" HTML to our bot** (no JS needed): listings are `table.topic-list` with `tr.topic-list-item` (title link `a.raw-topic-link`, category badge, tags `a.discourse-tag`, replies `span.posts`, views `span.views`) and a plain `rel=next` link `/latest?no_definitions=true&page=2`. Topics have one `div.crawler-post` per post (`#post_N`) with `.creator [itemprop=name]` (handle), `time[datetime]`, `.post[itemprop=text]`; QAPage JSON-LD (`answerCount`, per-answer `upvoteCount`, `datePublished`); the accepted answer is `itemprop="acceptedAnswer"`; links use single quotes | Selectors below. **The topic page has no topic view count** (the `span.views` cells there belong to the "related topics" table at the bottom, which the extractor must ignore): views are null for topics |
| 5 | Topic pages link `…/<id>.rss` (robots-blocked) and **`…/<id>.md`** (allowed, in the `/t/` prefix) | Wasted budget, so `SiteConfig` gains **excluded path patterns** (robots syntax, reusing `RobotsPattern`): `/u/`, `/t/*.md$`, `/t/*.rss$`, `/t/*/print` |
| 6 | **Licences.** LF Terms of Use (revised 16 Nov 2020): content and non-code user submissions under **CC BY 3.0**, code under BSD; no scraping/AI clause. `community.jenkins.io/tos` **redirects to the Jenkins Code of Conduct**. jenkins.io `/license/` is the **MIT software licence**; its footer (a JS web component `jio-footer`) isn't in the raw HTML, so **CC BY-SA 4.0 for jenkins.io text is not yet confirmed**. `artifacthub.io/terms` is an **empty SPA shell** | Step 1 confirms CC BY-SA 4.0 from the jenkins.io source repository's licence, reads the forum footer's terms and privacy links, and does one rendered load of Artifact Hub's terms. Anything unconfirmed stays `TODO: verify` |
| 7 | jenkins.io pages: content in `div.col-lg-9`; book pages have an `h1`, many `pre` (Jenkinsfile examples) and `table`s; steps-reference pages (e.g. `/doc/pipeline/steps/workflow-basic-steps/`) have no `h1`, one `h2`, an `h3` per step and nested parameter lists; navigation is a JS web component (`jio-navbar`) | Root `div.col-lg-9`; the title falls back to `h2`; parameter lists are kept as lists |
| 8 | The repo is still GTA everywhere (Prompt 0 inventory below). The dev database holds gtaboom (1 job, 200 pages, 190 documents), gta5mods (1, 71, 40) and newswire (no rows) | The migration purges them (decision 2) |
| 9 | The **"Phase 2 compliance gate" isn't written down** anywhere (only CLAUDE.md's "Phase 2 requirement" and per-site notes) | `sites.md` gets an explicit gate section |
| 10 | Plan numbers shift (P9 JS rendering, P10 API … P14 autoscaling): `CLAUDE.md`, `docs/plans/README.md`, README, `.env.example:12`, ADR 0008:3, `CrawlEndpoints.cs:7`, `StartCrawl.cs:42`, `SiteSeed.cs:21–22`, `ModelTests.cs:85`, `sites.md:26, 46` | Updated in the docs commit |
| 11 | `testsite-versions` (P7) isn't in the planning chat's "unchanged" list | Kept (generic; the versioning demo needs it) |

## Inventory and rename table (old → new)
| Layer | Old | New / action |
|---|---|---|
| Domain | `GtaBoomFields`, `Gta5ModsFields`, `NewswireFields` | `JenkinsDocFields`, `ForumTopicFields`, `ArtifactHubPackageFields` (fields in the JSON examples) |
| Domain | `DocumentKind.Vehicle`, `.NewsArticle`, `.Mod` (+ `.Page`) | `Documentation`, `BlogPost`, `ForumTopic`, `Package` (+ `Page` for TestSite) |
| Domain | `VehicleName` on `DocumentContent`/`DocumentVersion` (hashed as `"vehicle"`) | Removed. **`Concepts`** (`IReadOnlyList<string>`) on `DocumentVersion`, **not hashed** (decision 4). Hash format `v1` → **`v2`** (`CanonicalWriter.FormatVersion`) |
| Domain | `MetricsSnapshot.Downloads` | Removed. Counters are `Views`, `Likes`, **`Replies`** (forum) and **`Stars`** (Artifact Hub, P9) |
| Domain | `SiteConfig` | Gains `ExcludedPathPatterns` (robots syntax), checked by `IsInScope` |
| Domain | doc comments (`Document.cs:4–5`, `MetricsSnapshot.cs:4`, `TableBlock.cs:3`, `SiteConfig.cs:29, 57, 66, 80–81`) | Jenkins examples |
| Application | `DocumentValidator` GTA branches; `DocumentCandidate.VehicleName` | Rules for `jenkins-io`, `jenkins-community`, `artifacthub`; `Concepts` replaces `VehicleName` |
| Application | (new) | `ConceptTagger`: rule-based shared concepts (decision 5) |
| Infrastructure | `GtaBoomExtractor`, `Gta5ModsExtractor` | `JenkinsIoExtractor`, `JenkinsCommunityExtractor` (Artifact Hub's extractor is P9) |
| Infrastructure | `SiteSeed` gtaboom/newswire/gta5mods; converter discriminators; `vehicle_name` mapping, index and store insert; DI registrations | `jenkins-io`, `artifacthub`, `jenkins-community`; new discriminators; `concepts text[]` + GIN index; new registrations |
| Infrastructure | `AngleSharpHtmlCleaner.cs:78` "Buy Adder" comment | Neutral example |
| Infrastructure | migrations `AddDomainModel`, `UpdateSiteSeedsForContentPipeline`, snapshot | **Kept** (history; the snapshot is regenerated) |
| Hosts | `StartCrawl.cs:42` "arrives in P8", `CrawlEndpoints.cs:7` "P9" | P9, P10 |
| Tests | `GtaBoomExtractorTests`, `Gta5ModsExtractorTests`, fixtures `gtaboom/*` (3), `gta5mods/*` (5), robots `gtaboom.txt`, `gta5mods.txt`, `rockstar.txt` | Deleted. New Jenkins extractor tests, fixtures and robots fixtures |
| Tests | GTA data in generic tests: `DocumentValidatorTests`, `DocumentContentHashTests`, `DocumentVersioningTests`, `RobotsTxtTests`, `ModelTests`, `AngleSharpHtmlCleanerTests`, `PostgresContentStoreTests`; example URLs in `NormalizedUrlTests`, `SiteScopeTests`, `PoliteFetcherTests`, `AngleSharpLinkExtractorTests`, `RedisSeenUrlStoreTests`, `StartCrawlTests`, `CrawlFakes` (`BrowserSite` = newswire) | Jenkins data and URLs (`CrawlFakes.BrowserSite` → `artifacthub`). The RFC cases that used the Rockstar fixture (multi-agent groups, trailing space) move to inline strings |
| Scripts | `scripts/demo-content.sh` | Rewritten for jenkins.io and the forum |
| Docs | CLAUDE.md, README, `sites.md`, ADRs 0005, 0009, 0010, 0013, `docs/plans/README.md`, `.env.example` | Rewritten or annotated (step 7). The CHANGELOG and P3–P7 plans stay as history, with dated Changes notes where needed |

## Steps (one commit each; each updates `docs/CHANGELOG.md`)
- [x] 1. `docs(compliance): rewrite site notes for the Jenkins theme`
- [x] 2. `feat(domain): add Jenkins site types, concepts and excluded paths`
- [x] 3. `feat(infrastructure): add jenkins.io extractor with raw-response fixtures`
- [x] 4. `feat(infrastructure): add Jenkins community extractor with raw-response fixtures`
- [x] 5. `refactor: remove the GTA sites, types, extractors and fixtures`
- [x] 6. `feat(scripts): rewrite the content demo for the Jenkins sites`
- [x] 7. `docs: add ADR 0014 and renumber plans P8–P14`

The plan file is committed with step 1.

### 1. Compliance first (`docs/compliance/sites.md` rewritten)
- **Re-verify:**
  - each robots.txt (captured as fixtures);
  - the LF Terms of Use in full;
  - the forum footer's terms and privacy links (`/privacy`, `/guidelines`);
  - CC BY-SA 4.0 for jenkins.io text, from its source repository's licence;
  - a raw-response check of one page each for A and C;
  - **one rendered headless load of Artifact Hub** (a package page and `/terms`, via the throwaway Playwright console used in P4/P7, never committed).
- **Per site:** robots.txt, terms, licence, rate, prefixes and exclusions, with reasons.
  - **jenkins-io** at **1 req/s**: static pages behind a CDN, the official project site; the gentlest common courtesy rate still crawls 150 pages in 2.5 min. Prefixes `/doc/`, `/blog/`.
  - **jenkins-community** at **0.5 req/s**: a community-run Discourse, so slower. Prefixes `/t/`, `/latest`, `/c/`. Excluded: `/u/` (personal data, even though robots.txt allows it) plus the `.md`/`.rss` alternates. Everything robots.txt disallows is respected anyway.
  - **artifacthub** at **0.2 req/s**: every navigation loads the SPA plus API sub-requests, so one page costs the site several requests. Prefix `/packages`; seeded only (P9 crawls it).
- **Licences:**
  - jenkins.io: CC BY-SA 4.0, if confirmed;
  - LF Terms of Use: forum posts are CC BY 3.0, code BSD;
  - Artifact Hub: package READMEs belong to their publishers; cite the package page and publisher.
- **Phase 2 compliance gate** (new section): a site's content may feed Phase 2 RAG only if
  - its robots.txt and terms allow crawling,
  - there is no AI/data-mining prohibition,
  - every answer cites the source page and the licence,
  - nothing is used for training,
  - personal data is minimized: forum author handles only as attribution (required by CC BY), no `/u/` pages, avatars or emails.
- **Theme history** (report material):
  - GTACars was replaced: no terms page.
  - GTA BOOM and GTA5-Mods were compliant but dropped with the theme.
  - Rockstar Newswire was ruled out: Terms §2.3.
  - Plebmasters Forge was ruled out: robots.txt ends with `Disallow: /` for unlisted bots.
  - Fandom and GTALens were ruled out earlier.
  - Why the theme changed: no compliant JS-rendered GTA site.
- **Bot-challenge rule unchanged:** stop and choose a fallback; never bypass.
- **If any check fails** (a terms clause forbids crawling or AI use, or a challenge appears): stop and report before going on, as with Newswire and Forge.

### 2. Domain and Application: theme-neutral core plus the new types
- **`DocumentContent(title, publishedAt, siteFields, blocks)`:** `VehicleName` is removed; the canonical format is `v2`.
- **`DocumentVersion.Concepts`:** set by the store, not part of the hash.
- **`MetricsSnapshot`:** `Views`, `Likes`, `Replies`, `Stars`.
- **`SiteConfig.ExcludedPathPatterns`:** `IsInScope` = prefix match and no excluded pattern matches (robots syntax: `*` and `$`, via `RobotsPattern`).
- **New site fields:** `JenkinsDocFields(Section, PageKind, Plugins, Authors)` (blog authors as credit), `ForumTopicFields(Category, Tags, AuthorHandle, CreatedAt, AcceptedAnswerPost)`, `ArtifactHubPackageFields(Kind, Repository, Version, Publisher, License)`.
- **`DocumentKind`:** `Documentation`, `BlogPost`, `ForumTopic`, `Package`, `Page`.
- **`ConceptTagger`** (Application, pure): plugin ids from `plugins.jenkins.io/<id>` links and `Plugins` fields, plus a fixed dictionary of tools (Maven, Gradle, Docker, Kubernetes, Helm, Git, GitHub, GitLab, credentials, Tekton, Argo, JCasC, agents …), matched as whole words in block text; lower-case and sorted.
- **`DocumentValidator`:** common rules unchanged, plus per site:
  - jenkins-io: a page kind; a blog post also needs a publish date;
  - jenkins-community: category, author handle, creation date, ≥ 1 post block;
  - artifacthub: kind, repository, version.
- **Migration `AddThemeNeutralColumns`:** `document_versions.concepts text[] NOT NULL DEFAULT '{}'` + GIN index; `metrics_snapshots.replies`, `.stars`; `sites.excluded_path_patterns text[] NOT NULL DEFAULT '{}'`. The old types and columns stay until step 5, so each commit builds and passes.

### 3. `JenkinsIoExtractor`
- **Documents:** `/doc/**` and `/blog/YYYY/MM/DD/<slug>/`. Index and listing pages (`/blog/`, `/blog/page/N/`) have no document.
- **Root:** `div.col-lg-9`, without the prev/up/next link row.
- **Title:** `h1`, falling back to the first `h2` (steps reference).
- **Page kind:** `StepsReference` (`/doc/pipeline/steps/`), `BlogPost`, otherwise `Documentation`.
- **Section:** the second path segment (`book`, `pipeline`, …).
- **Plugins:** ids from `plugins.jenkins.io/<id>` links.
- **Authors and date:** a blog post's authors and date come from its byline.
- **Blocks:** from the cleaner. **Tables stay tables** (Asciidoctor `table.tableblock`); Jenkinsfile examples become code blocks; step parameter lists stay lists.
- **Fixtures:** a book page with tables and code (`/doc/book/pipeline/jenkinsfile/`), a steps-reference page (`/doc/pipeline/steps/workflow-basic-steps/`) and a blog post.

### 4. `JenkinsCommunityExtractor`
- **Documents:** `/t/<slug>/<id>`. Listings (`/latest`, `/c/…`) have no document.
- **Fields:**
  - title (`h1 a`);
  - category (`.topic-category .category-name`, the last breadcrumb);
  - tags (`.discourse-tags a.discourse-tag`);
  - author handle and created date (the first post);
  - accepted answer (the post number of `[itemprop=acceptedAnswer]`, or null).
- **Blocks, per post in order:** a heading `#N · <handle> · <date>`, with `· accepted answer` on the accepted one, then the post body from the cleaner (root `#post_N .post`). Only `div.crawler-post` is read, so the "related topics" table, navigation and footer never reach a block.
- **A new reply** adds a post, so the content hash changes and a new version is created (the versioning demo story).
- **Metrics (not hashed):** `Likes` = the sum of the posts' `upvoteCount`, `Replies` = `answerCount`, `Views` = null (not on the topic page; drift #4).
- **Discourse serves plain HTML to bot user agents, and ours is one.** We use that HTML, **never the `.json` API**; recorded in `sites.md` and ADR 0014.
- **Fixtures:** a listing page, a topic with replies, a topic with an accepted answer, plus a synthetic copy with only the like counts changed and one with a reply added.

### 5. Remove GTA (one coherent commit)
- **Delete:**
  - the GTA field records and the `DocumentKind.Vehicle`/`NewsArticle`/`Mod` values;
  - `VehicleName` and `Downloads`;
  - the GTA extractors, their tests and fixtures, and the robots fixtures `gtaboom.txt`, `gta5mods.txt`, `rockstar.txt`.
- **Seeds:** `jenkins-io`, `jenkins-community`, `artifacthub` replace `gtaboom`, `gta5mods`, `newswire`. `testsite`, `testsite-bench` and `testsite-versions` stay.
- **Migration `SwitchThemeToJenkins`:**
  1. **purges the old sites' rows in dependency order** (raw SQL, only `site_id IN ('gtaboom','gta5mods','newswire')`):
     - `content_blocks`, `metrics_snapshots` and `document_rejections`;
     - documents' `current_version_id` → null, then `document_versions` and `documents`;
     - `page_fetches`, `links`, `dead_letter_entries`;
     - `crawl_tasks` (self-FK: `discovered_by_task_id` → null first), `crawl_jobs`, `pages`;
  2. deletes and inserts the seed rows;
  3. drops `document_versions.vehicle_name` (and its index) and `metrics_snapshots.downloads`.

  On a fresh database (CI, a clean checkout) the purge deletes nothing.
- **Generic tests** switch to Jenkins data and URLs. RFC robots cases that used the Rockstar fixture become inline strings.

### 6. Demos
- **`scripts/demo-content.sh` (live, manual, not CI):**
  - a jenkins.io crawl from `/doc/book/pipeline/`, bounded by the site budget, expecting ≥ 20 valid documents with ≥ 1 table and ≥ 1 code block;
  - a forum crawl of `/latest` and `/latest?no_definitions=true&page=2` (depth 1: topics), expecting ≥ 40 valid topic documents with likes/replies snapshots;
  - 0 blocks with image URLs, 0 pages under `/u/`;
  - prints rejection reasons and the top concepts.
- **`scripts/demo-versioning.sh`:** unchanged (TestSite: v1 → edit → v2 → 304 → removed → restored).

### 7. Docs
- **New ADR 0014 "Theme switch to Jenkins & CI/CD automation":**
  - context: the compliance failures;
  - decision: the three sites, what's kept from P7, the purge migration;
  - rejected alternative: keep GTA with a scraping sandbox as Site B (a sandbox isn't a real site; the brief asks for real sites and their compliance);
  - consequences: GTA data and fixtures gone; the hash format is `v2`; concepts replace the vehicle-name join key.
- **ADR notes:** 0005 (Artifact Hub replaces Newswire as the reason for Playwright), 0009 (counters are forum likes/replies/views and Artifact Hub stars), 0010 (site fields and the join key), 0013 (the extractors were replaced in P8; the pipeline stays). Each gets a dated "Updated" line; the text is kept.
- **CLAUDE.md:** theme and site table, compliance line, volatile-fields rule, layout, milestones P8–P14.
- **README:** intro, target sites, settings, demos, manual-testing steps (SQL examples with Jenkins sites), plan numbers.
- **`docs/plans/README.md`:** P8–P14 under the new numbering; P7 noted as "built against the GTA sites, generic parts kept".
- **`.env.example`, ADR 0008, `CrawlEndpoints.cs`, `StartCrawl.cs`:** plan numbers.
- **Final grep** (case-insensitive) for `gta|vehicle|\bmods?\b|newswire|forge|boom|rockstar|adder|plebmasters` across the repo. Every hit is listed with its reason; history (CHANGELOG, P3–P7 plans, the Theme history section, migrations) is expected.

## JSON examples (one per site)
```json
{ "site": "jenkins-io", "kind": "Documentation", "url": "https://www.jenkins.io/doc/book/pipeline/jenkinsfile/",
  "title": "Using a Jenkinsfile", "concepts": ["credentials", "docker", "git", "maven"],
  "siteFields": { "site": "jenkins-io", "section": "book", "pageKind": "Documentation", "plugins": ["workflow-aggregator"], "authors": [] },
  "blocks": [ { "kind": "Heading", "level": 1, "text": "Using a Jenkinsfile" },
              { "kind": "Paragraph", "text": "This section builds on the information covered in Getting started …" },
              { "kind": "Code", "language": "groovy", "text": "pipeline { agent any stages { stage('Build') { … } } }" },
              { "kind": "Table", "caption": "…", "header": ["…", "…"], "rows": [["…", "…"]] } ] }
```
```json
{ "site": "jenkins-community", "kind": "ForumTopic", "url": "https://community.jenkins.io/t/upgrade-jenkins-from-v2-426-3-to-newer-version-plugins-update/37561",
  "title": "Upgrade Jenkins from v2.426.3 to newer version - Plugins update", "publishedAt": "2026-11-05T03:42:28Z",
  "concepts": ["plugin-installation-manager-tool"],
  "siteFields": { "site": "jenkins-community", "category": "Using Jenkins", "tags": ["question"], "authorHandle": "doer.map8h",
                  "createdAt": "2026-11-05T03:42:28Z", "acceptedAnswerPost": null },
  "blocks": [ { "kind": "Heading", "level": 3, "text": "#1 · doer.map8h · 2026-11-05" },
              { "kind": "Paragraph", "text": "Hi all," },
              { "kind": "Paragraph", "text": "I need to upgrade my current Jenkins instance v2.426.3 to the new version 2.562. …" },
              { "kind": "Heading", "level": 3, "text": "#2 · Mradul_Sharma · 2026-11-05" }, "…" ],
  "metrics (separate row, not hashed)": { "likes": 0, "replies": 3, "views": null } }
```
```json
{ "site": "artifacthub", "kind": "Package", "siteFields": { "site": "artifacthub", "kind": "tekton-task", "repository": "…",
  "version": "…", "publisher": "…", "license": "Apache-2.0" }, "metrics": { "stars": 12 } }
```
(Artifact Hub's extractor and fixtures come with P9; the type exists now so the seed, converter and validator are complete.)

## Decisions (each with one rejected alternative; recorded in ADR 0014)
| # | Decision | Rejected alternative |
|---|---|---|
| 1 | Switch the theme to Jenkins & CI/CD automation | Keep GTA with a scraping sandbox (e.g. a quotes/books test site) as Site B: not a real site, and it sidesteps the compliance work the brief grades |
| 2 | **The migration purges the old sites' rows in dependency order**, so an existing dev database migrates by itself | README requires `docker compose down -v`: a manual step everyone must remember, and forgetting it crashes the migrator on the RESTRICT keys. The purge is a one-off removal of a dropped theme, not crawler behaviour; "never delete" still governs the crawler (ADR 0010) |
| 3 | Forum posts as blocks with a heading per post (`#N · handle · date`, accepted answer marked) | New per-block author/date columns: a schema change for one site; the heading keeps attribution in the text Phase 2 cites |
| 4 | **Concepts are a separate `text[]` (GIN-indexed), not hashed** | Concepts in the hash: changing the tool dictionary would create a fake new version of every page (ADR 0009's rule about derived data) |
| 5 | Concepts come from a fixed tool dictionary plus plugin-id links | An NLP or LLM tagger: not rule-based, not reproducible, and against "no AI extraction" |
| 6 | Excluded path patterns in `SiteConfig` (robots syntax) | Hard-coding `/u/` and `.md` in the forum extractor: the pages would still be fetched (budget, personal data); exclusion must happen before the fetch |
| 7 | Use Discourse's crawler HTML, never the `.json` API | The JSON API: easier to parse, but it isn't the "web page" the brief asks to scrape, and the HTML is what robots.txt and the static check are about |
| 8 | Metrics `Downloads` → removed; `Replies`, `Stars` added | Keeping `downloads` "for later": no site has it (YAGNI) |
| 9 | Hash format `v1` → `v2` | Keep `v1` with a different field set: the same label for two canonical formats would make old and new hashes look comparable |

## Files touched
- **Domain:**
  - `Content/{JenkinsDocFields, ForumTopicFields, ArtifactHubPackageFields}.cs` (new)
  - edits to `DocumentContent`, `DocumentVersion`, `DocumentKind`, `MetricsSnapshot` and `CanonicalWriter`
  - `Sites/SiteConfig.cs`
  - deleted: the three GTA field records
- **Application:**
  - `Content/{ConceptTagger (new), DocumentValidator, ExtractionResult, ValidationResult}.cs`
  - `Crawling/StartCrawl.cs` (message)
- **Infrastructure:**
  - `Content/{JenkinsIoExtractor, JenkinsCommunityExtractor}.cs` (new); deleted: `GtaBoomExtractor.cs`, `Gta5ModsExtractor.cs`
  - `Persistence/{Configurations/SiteSeed, DocumentVersionConfiguration, SiteConfigConfiguration, MetricsSnapshotConfiguration}.cs`
  - `Converters/SiteFieldsJsonConverter.cs`, `Stores/PostgresCrawlStore.cs`
  - DI registrations
  - migrations `AddThemeNeutralColumns`, `SwitchThemeToJenkins`
- **Api:** `CrawlEndpoints.cs` (comment).
- **Tests:**
  - new: `JenkinsIoExtractorTests`, `JenkinsCommunityExtractorTests`, `ConceptTaggerTests`
  - fixtures `jenkins-io/*` and `jenkins-community/*` (with `Fixtures/README.md`); robots fixtures `jenkins-community.txt` and `artifacthub-html.txt`
  - edits to the generic tests listed in the inventory
  - deleted: the GTA tests and fixtures
- **Scripts:** `scripts/demo-content.sh`.
- **Docs:**
  - `docs/compliance/sites.md`, `docs/decisions/0014-theme-switch-jenkins.md` (new)
  - ADRs 0005, 0008, 0009, 0010, 0013 (dated notes)
  - `CLAUDE.md`, `README.md`, `docs/plans/README.md`, `docs/CHANGELOG.md`, `.env.example`
  - this plan

## Tests
- **Extractors (fixtures, no live sites):**
  - jenkins.io: title (including the `h2` fallback), page kind, section, plugins, blog authors and date; tables kept as rows and columns; Jenkinsfile examples as code blocks; listings have no document.
  - Forum: title, category, tags, handle, created date, accepted answer; one heading per post plus bodies; the related-topics table excluded; listings and `/c/` have no document.
- **Static check** for both extractors: every extracted field and table cell is in the raw response, with scripts removed (JSON-LD values checked against the raw response, as in P7).
- **Change detection:**
  - changed like counts give the same hash and different metrics;
  - an added reply gives a new hash;
  - a changed concept dictionary doesn't change the hash.
- **Validator:** the required fields of each new site, each missing one with its reason.
- **`ConceptTagger`:** whole-word matching (`git` doesn't match `digit`), plugin ids from links, sorted and de-duplicated.
- **Scope:** an excluded pattern makes a URL out of scope (`/u/x`, `/t/a/1.md`, `/t/a/1.rss`); prefixes still apply.
- **Robots:**
  - the `jenkins-community.txt` fixture: `/t/x/1` allowed; `/search`, `/admin/`, `/t/x/1.rss` disallowed; `semrushbot` blocked;
  - `artifacthub-html.txt` (the HTML robots response) parses as no rules: everything allowed;
  - a 404 (jenkins.io) means allow all.
- **Store (`[PostgresFact]`):** concepts stored and not hashed; `replies`/`stars` metrics stored.
- **Migration:** a fresh database migrates through `SwitchThemeToJenkins` (CI); a database seeded with GTA rows (created in a test) is purged without RESTRICT errors.
- **Model:** the seeds (rates, prefixes, exclusions, `artifacthub` = Browser) and the real sites ≤ 1 req/s.

## Manual demo
```bash
docker compose up --build -d && docker compose up -d --scale worker=2   # the migrator purges GTA rows, seeds the Jenkins sites
scripts/demo-content.sh       # jenkins.io ≥ 20 documents (tables, code), forum ≥ 40 topics with likes/replies, 0 rejections
scripts/demo-versioning.sh    # TestSite: version 1 → edit → version 2 → 304 → removed → restored
```

## Done criteria
- `sites.md` covers the three sites with evidence, licences, the Phase 2 compliance gate and the Theme history. Anything unverified is `TODO: verify`.
- **A case-insensitive grep for `gta|vehicle|\bmods?\b|newswire|forge|boom|rockstar|adder|plebmasters` returns no hits in `src/` (migrations excepted) or `tests/`.** Remaining hits elsewhere are listed with reasons.
- An existing dev database with GTA rows migrates by itself; a clean checkout migrates from scratch (CI).
- The demo yields ≥ 20 valid jenkins.io documents (with tables and code blocks) and ≥ 40 valid forum topics with metrics, and `demo-versioning.sh` passes.
- All tests pass locally (integration variables set) and in CI; format and Release build are clean.
- ADR 0014 is written; CLAUDE.md, README, `docs/plans/README.md` (P8–P14) and the CHANGELOG are updated.

## Risks
- **Fragile selectors:** jenkins.io's Asciidoctor markup is stable; Discourse markup changes between versions. Breakage shows up as a jump in rejection reasons (P7's alarm query).
- **Discourse might stop serving crawler HTML to our user agent:** the static check against the fixtures catches it in tests; live, the extractor rejects ("no posts"). If that happens, stop; don't switch to the JSON API without a decision.
- **Personal data on the forum:**
  - handles only, as CC BY attribution;
  - no `/u/` pages, avatars or emails;
  - post text can name people, so Phase 2 cites, never republishes in bulk;
  - noted in the gate.
- **The licences aren't fully confirmed yet** (jenkins.io CC BY-SA 4.0; Artifact Hub's terms are JS-only). Step 1 stops if a check fails.
- **A large refactor commit (step 5):** mitigated by adding the new types first (steps 2–4) so step 5 is mostly deletion.
- **The hash format bump (`v2`):** any surviving TestSite documents get one new version on their next crawl. Expected and documented.

## Changes
- **2026-11-29: plan saved.** The `save-plan` skill wasn't available in the session, so the approved plan was written to
  this file directly (as for P6 and P7).
- **2026-11-29: step 1, compliance checks and their results.**
  - **jenkins.io content licence confirmed:** `jenkins-infra/jenkins.io` `LICENSE.adoc`, section "Content": CC BY-SA 4.0
    "unless otherwise stated" for the website's content; MIT for its code. The footer web component (`jio-footer.ts` in
    `jenkins-infra/jenkins-io-components`) links the LF Terms of Use and Privacy Policy.
  - **Forum:** `/tos` redirects to the Jenkins Code of Conduct, `/privacy` is the standard Discourse policy, `/guidelines`
    points back to `/tos`. The forum doesn't link the LF Terms itself, so "forum posts are CC BY 3.0 under the LF terms"
    is recorded with a `TODO: verify` on the coverage. It isn't a blocker: no page forbids crawling, and every post is
    attributed to its handle anyway.
  - **Artifact Hub, one rendered load** (throwaway Playwright console in `mcr.microsoft.com/playwright/dotnet:v1.65.1-noble`,
    not committed; our User-Agent; images, fonts and media blocked): the search page for Tekton tasks/pipelines and Argo
    templates returned 200 with 20 package links (`/packages/tekton-task/…`), **14 requests per navigation**; a package
    page took **32 requests**. No challenge. The footer names Apache-2.0 (the software) and LF privacy/trademark links;
    there's no terms page (`/terms` is an empty shell): `TODO: verify`. A maintenance banner announced downtime on
    30 Nov 2026, 07:00–11:00 UTC (relevant for P9's crawl).
  - Robots fixtures captured now as evidence (one request each); their tests come with step 2.
  - No check failed, so the plan continues (the stop condition in step 1 wasn't triggered).
- **2026-11-29: step 2, additive only.**
  - As planned, the new types and columns sit **next to** the GTA ones; `VehicleName`, `Downloads`, the GTA field records
    and `DocumentKind.Vehicle`/`NewsArticle`/`Mod` go in step 5, together with the hash format bump to `v2` (removing the
    `"vehicle"` part of the canonical string is what changes the format). So `DocumentContent`'s signature is unchanged
    in this step.
  - Concepts are computed by `DocumentValidator` (via the static `ConceptTagger`) when it builds the `ValidDocument`, from
    the title, the blocks and the extractor's `PluginIds`; the store writes them. Plugin ids are stored as `plugin:<id>`
    so they don't collide with tools (`git` the tool vs `plugin:git`).
  - Excluded path patterns reuse the domain's `RobotsPattern` (`*`, `$`) on the normalized path and query.
  - Verified: full suite 437 passed, 0 skipped; format and Release build clean.
- **2026-11-29: step 3, jenkins.io extractor and what the pages showed.**
  - **The Jenkinsfile page has no data tables:** its 17 `<table>`s are Asciidoctor admonitions (7, "Note"/"Tip"/"Warning"
    boxes) and code-callout lists (10). As tables they'd be noise, so the extractor rewrites them before cleaning:
    admonition → a "Note:" label paragraph plus its content; callouts → an ordered list. The real tables live on the
    Pipeline Syntax page (`table.tableblock`: "Required / Parameters / Allowed", cron syntax), so
    `book-syntax.html` was added as a fifth fixture (one extra request). That page yields 30 table blocks: 13 data tables
    plus 17 option lists (`dl`) such as "Available Options".
  - Blog posts don't use `div.col-lg-9`: the body is `div.blog-content`, authors are `a.app-author-link[data-user-name]`,
    and the date is plain text in `.post-attrs` ("November 27, 2026").
  - The in-page "Table of Contents" (`#toc`) and the prev/up/next links are dropped (navigation).
  - Plugin ids are hrefs, not text, so the static check verifies them against the raw response (as P7 did for JSON-LD);
    everything else is checked against the markup with scripts removed.
  - Verified: 14 extractor tests; full suite 451 passed, 0 skipped; format and Release build clean.
- **2026-11-29: step 4, forum extractor and two Discourse surprises.**
  - **Finding a topic with an accepted answer:** none of five topics in "Ask a question" had one (capped at five), so one
    more request used Discourse's solved filter (`/latest?solved=yes`): its first topic (37742) has post #2 marked
    `itemprop="acceptedAnswer"`. 9 requests for this step in total, 2 s apart.
  - **Tags aren't rendered for the topic itself.** Every `a.discourse-tag` on a topic page belongs to the related-topics
    list; the topic's own tags are only in the QAPage's `<meta itemprop='keywords'>` (37561: `question`; 37742: none).
    The extractor reads that meta, and the static check verifies it against the raw response.
  - **Category:** the breadcrumb's most specific entry (37561: "Using Jenkins › Ask a question" → "Ask a question"),
    read outside the related-topics list, which repeats other topics' categories.
  - Views aren't on a topic page (the view counts there belong to related topics), as found in planning; likes = the sum
    of the posts' `upvoteCount`, replies = `answerCount`.
  - Synthetic fixtures: likes changed (post #3: 1 → 7, microdata and JSON-LD) and a fifth post inserted before the
    related-topics list (the extractor reads every `div.crawler-post`, wherever it is).
  - Verified: 13 extractor tests; full suite 464 passed, 0 skipped; format and Release build clean.
- **2026-11-29: step 5, removing GTA.**
  - **Purge migration verified twice:** `ThemeSwitchMigrationTests` migrates a throw-away database to
    `AddThemeNeutralColumns`, inserts a gtaboom crawl with rows in every dependent table (job, tasks with lineage, page,
    fetch, link, document with current version, block, metrics, rejection, dead letter) plus a testsite page, then
    migrates to the latest: no RESTRICT error, no old-site rows, the testsite page kept. Live, the migrator ran it on the
    dev database: 271 GTA pages and 230 documents purged, 3,599 TestSite pages kept. The purge uses temporary tables
    inside the migration's transaction.
  - The test seeds its SQL through plain Npgsql: EF's `ExecuteSqlRawAsync` reads `{…}` in JSON literals as format
    placeholders.
  - **Robots tests:** the cases that used the deleted Rockstar/GTA fixtures (no `*` group, a trailing space after an agent
    name, wildcard download patterns, a longer Allow beating a Disallow) are now inline robots strings; the forum and
    Artifact Hub fixtures stay.
  - **The grep needs word boundaries:** a plain substring search also hits `UseAntiforgery` ("forge"), `buildingTag`
    ("gta") and "do not forget" in jenkins.io's own HTML. With `\bgta|vehicle|\bmods?\b|newswire|\bforge\b|\bboom\b|
    rockstar|\badder\b|truffade|plebmasters` it returns nothing in `src/` (migrations excepted) or `tests/`, fixtures
    included.
  - README's SQL examples (manual testing steps 1–5) inserted GTA rows that the foreign keys would now reject; they use the
    Jenkins sites in this commit (the README rule). The rest of the README rewrite is step 7.
  - The migrator logs one `libgssapi_krb5.so.2` line: Npgsql probing for optional Kerberos support. The connection and
    migration proceed normally.
  - Verified: full suite 426 passed, 0 skipped (fewer than step 4: the GTA extractor tests are gone); format and Release build clean.
- **2026-11-29: step 6, the live demo found a URL-normalization bug.**
  - **First run: jenkins.io crawled 1 page and stored 0 documents** (the forum part passed). `NormalizedUrl` stripped
    trailing slashes since P3; jenkins.io answers `/doc/book/pipeline` with a 301 to `/doc/book/pipeline/`, which
    normalized back to the URL just fetched, so the redirect target was a duplicate and the crawl ended. Relative links
    were also resolved against the slash-less URL, one directory too high. This is the risk the P3 plan listed ("URL
    normalization can merge distinct URLs (trailing slash)").
  - **Fix:** the trailing slash is kept (`/a` ≠ `/a/`), with a test for distinctness and for relative-link resolution;
    two older tests that encoded the stripping were updated; the jenkins.io blog-post pattern accepts the slash; migration
    `KeepTrailingSlashInSeeds` stores the jenkins.io seeds as `/doc/` and `/blog/`. Not in the plan.
  - **Second run, PASS in 300 s (live, 2026-11-29):** jenkins.io 150 requests → **57 documents** (tables and code blocks
    present), 1 rejection; the forum 76 pages → **60 topics**, 60 metrics snapshots with replies, 0 rejections; 0 `/u/`
    pages; 0 image URLs in blocks. Top concepts: agent 53, github 43, docker 35, git 28, credentials 26, maven 22,
    jenkinsfile 20, kubernetes 20.
  - **Why 150 requests gave 57 documents:** 92 were 301s, because jenkins.io's own relative links usually omit the trailing
    slash (`../getting-started`) and each costs a redirect before the real page. Of the 58 real (200) pages, 57 became
    documents; `/doc/developer/` uses another layout (no `div.col-lg-9`) and was rejected with a clear reason, the alarm
    working as designed. Not changed in P8 (the budget did its job); P12's crawl can raise it.
  - `demo-versioning.sh` still PASSes after the hash format change (19 checks).
  - Verified: full suite 427 passed, 0 skipped; format and Release build clean.
- **2026-11-29: step 7, docs and the final grep.**
  - ADR 0014 written; dated "Updated" notes added to ADRs 0005, 0009, 0010 and 0013 (their text is kept); ADR 0008,
    `.env.example` and `CrawlEndpoints` name P10 for auth. The plan index notes the renumbering (P8 inserted, later plans
    +1) and that P7 was built against the GTA sites with its generic parts kept.
  - **The grep found one more hit in `tests/`:** `ThemeSwitchMigrationTests` named the old site ids and URLs. It
    had been missed because `git grep` searches only tracked files and the test wasn't staged when that grep ran. The test
    now takes the old site id from the migration's `SwitchThemeToJenkins.OldSiteIds` (migrations are the allowed
    exception) and uses neutral URLs; the final grep uses `--untracked`.
  - **Final grep** (`git grep --untracked -i -P '\bgta|vehicle|\bmods?\b|newswire|\bforge\b|\bboom\b|rockstar|\badder\b|truffade|plebmasters|gtacars'`):
    **no hits in `src/` (migrations excepted) or `tests/`.** Remaining hits, each with its reason:
    - migrations (180, across the `AddDomainModel` … `SwitchThemeToJenkins` files and their designers): applied
      history; the old seeds and the purge must stay as written;
    - P3–P7 plans (167) and the CHANGELOG (43): written history, kept as is;
    - this plan (58): it describes the switch;
    - `docs/compliance/sites.md` (11): the "Theme history" section (report material);
    - ADR 0014 (9): its context; ADRs 0005, 0009, 0010, 0013 (17): original text plus the dated notes;
    - CLAUDE.md (3), README (1), `docs/plans/README.md` (1): one-line notes that the theme was GTA and that P4/P7 were
      built against it.
  - Verified: full suite 427 passed, 0 skipped; format and Release build clean.
- **2026-11-29: closed out.** PR #6 was merged by rebase on 2026-11-29 (`d1390ae`; same tree as the branch). The
  CHANGELOG's `Unreleased` items moved to `[P8 · M3] Theme switch to Jenkins & CI/CD automation: 2026-11-29 (PR #6)`;
  CLAUDE.md ticks P8 and the plan index marks it done.
