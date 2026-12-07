# ADR 0014: Theme switch to Jenkins & CI/CD automation

**Status:** Accepted (2026-11-29, P8; replaces the GTA site choices of P1 and P7)

*Updated 2026-12-07 (P15a):*
- **Forum posts are treated as unlicensed.** The forum states no licence, and the LF Terms of Use don't cover it
  (`docs/compliance/sites.md`, the user's decision of 2026-12-03). The "posts CC BY 3.0 under the LF terms" in the
  table below is superseded.
- **What that means for the content:** the public export carries forum topics as metadata and links only, and Phase 2
  quotes posts briefly, with the topic's link.
- **Author handles:** the per-post heading `#N · handle · date` stays in the stored blocks, but Phase 2 keeps author
  handles out of chunk text (ADR 0019).

## Context
The brief needs three real sites: one mostly static, one JavaScript-rendered and one paginated with 500+ pages. Phase 2
runs RAG over the crawled content, so every site must allow crawling and must not forbid AI use. The original theme was
GTA V vehicles and updates. The JavaScript-rendered site was the problem:
- **Rockstar Newswire** (Site B) passed a headless check, but its Terms of Service §2.3 explicitly forbid using the
  content "to develop, train, enhance, or provide source material for … any Generative AI Tools" (read 2026-11-28).
- **Plebmasters Forge**, the replacement candidate, is JS-rendered, but the operator's own section of its robots.txt ends
  with `User-agent: *` / `Disallow: /` after allow-listing only named search engines (read 2026-11-29). RFC 9309's
  tie-break would technically allow us; the operator's intent is a disallow.
- No other compliant JS-rendered GTA site was found (Fandom forbids scrapers; GTALens is behind a challenge).

The full history, with dates and evidence, is in `docs/compliance/sites.md` ("Theme history").

## Decision
Switch the theme to **Jenkins & CI/CD automation**:

| Site | Kind | Why it qualifies |
|---|---|---|
| **A: jenkins.io** (`jenkins-io`) | Static (Asciidoctor HTML) | No robots.txt (404 = allow all); content CC BY-SA 4.0 per the site's source repository; LF Terms of Use with no scraping or AI clause. Docs, the Pipeline steps reference and blog posts, with real data tables and Jenkinsfile code |
| **B: Artifact Hub** (`artifacthub`) | JS-rendered single-page app | `/robots.txt` is the app's HTML (no rules); LF / CNCF project; Tekton tasks and pipelines and Argo templates are CI/CD content. Crawled with Playwright in P9 |
| **C: community.jenkins.io** (`jenkins-community`) | Discourse forum, paginated (listings `?page=N`) | Permissive Discourse robots.txt; posts CC BY 3.0 under the LF terms; Discourse serves plain HTML to crawler user agents, so no JavaScript and no JSON API are needed |

What stays and what changes:
- **Kept from P3–P7 (generic):** the crawl core, queue and fault tolerance, the HTML cleaner, the validator's common rules,
  versioning (numbers, newest fetch wins, reverts), rejections, metrics snapshots, incremental crawls, the TestSite and its
  aliases, and every demo that runs on TestSite.
- **Replaced (site-specific):** the field records (`JenkinsDocFields`, `ForumTopicFields`, `ArtifactHubPackageFields`), the
  `DocumentKind` values (`Documentation`, `BlogPost`, `ForumTopic`, `Package`, plus `Page` for TestSite), the extractors
  (`JenkinsIoExtractor`, `JenkinsCommunityExtractor`; Artifact Hub's in P9), the seeds, fixtures and the live demo.
- **The join key:** the single `vehicle_name` column is replaced by **concepts** (`document_versions.concepts`, a GIN-indexed
  `text[]`): plugin ids (`plugin:<id>`, from plugins.jenkins.io links) and CI/CD tools from a fixed dictionary (maven,
  docker, kubernetes, git, credentials, …), found by rules (`ConceptTagger`) and **not hashed**.
- **Scope rules in data:** `SiteConfig.ExcludedPathPatterns` (robots syntax) keeps the forum's user pages (`/u/`, personal
  data) and per-topic `.md`/`.rss` alternates out before any request, even where robots.txt allows them.
- **Counters:** `MetricsSnapshot` keeps `likes` and `views` and adds `replies` (forum) and `stars` (Artifact Hub);
  `downloads` is gone.
- **Hash format `v2`:** removing the join key from the canonical string changes every hash, so the format label moved
  from `v1` to `v2` (ADR 0009).
- **Existing data:** the migration `SwitchThemeToJenkins` purges the old sites' rows children first (every foreign key is
  RESTRICT), so a development database that crawled them migrates by itself; a fresh database migrates from scratch.

## Rejected alternatives
| Decision | Rejected alternative |
|---|---|
| Switch the theme | **Keep GTA, with a scraping sandbox (e.g. a quotes or books test site) as Site B:** not a real site, and it sidesteps the compliance work the brief grades. |
| The migration purges the old sites' rows | **README requires `docker compose down -v`:** a manual step everyone must remember, and forgetting it crashes the migrator on the RESTRICT keys. The purge is a one-off removal of a dropped theme; the crawler itself still never deletes (ADR 0010). |
| Concepts as a separate, unhashed `text[]` | **Concepts in the hash:** extending the tool dictionary would create a fake new version of every page. |
| Concepts by a fixed dictionary and plugin links | **An NLP or LLM tagger:** not reproducible, and against "no AI extraction". |
| Forum posts as blocks with a heading "#N · handle · date" | **Per-block author/date columns:** a schema change for one site; the heading keeps attribution in the text Phase 2 cites. |
| Excluded path patterns in `SiteConfig` | **Skipping `/u/` in the extractor:** the pages would still be fetched (budget, personal data); exclusion must happen before the request. |
| Discourse's crawler HTML | **The `.json` API:** easier to parse, but it isn't the web page the brief asks to scrape, and robots.txt and the static check are about the HTML. |

## Consequences
- The three sites pass the Phase 2 compliance gate (`sites.md`): crawling allowed, no AI or data-mining clause; Phase 2
  must cite the source page and licence, never train on the content, and keep personal data to forum handles.
- All GTA data, types and fixtures are gone from the code and the database; the history stays in the CHANGELOG, the P3–P7
  plans, `sites.md`'s Theme history and the migrations.
- Phase 2 links documents across sites by concepts (e.g. every document mentioning `plugin:git` or `kubernetes`) instead
  of a single vehicle name.
- The forum's topic pages carry no view count (only listings do), so topic views stay empty; likes and replies are
  recorded.
- One more JS-rendered site to build in P9 (Artifact Hub costs 14–32 browser requests per page, hence 0.2 req/s).
- Found while switching: `NormalizedUrl` now keeps trailing slashes (jenkins.io distinguishes `/a` from `/a/` and redirects
  between them); stripping them, since P3, had merged distinct URLs.
