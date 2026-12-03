# Sample data (P12)

These files hold cleaned documents from the three sites, exported from the scraper's database on **2026-12-03** by
`scripts/export-sample.sh`. They come from one live crawl on 2026-12-02 from 15:41 UTC (`scripts/demo-live-sites.sh`, 4
workers, each site at its own rate limit), an incremental forum re-crawl on 2026-12-03 from 09:18 UTC, and the TestSite
versioning demo (`scripts/demo-versioning.sh`). Each file
is one JSON object: the site, a licence `notice`, `exportedAt`, `documentCount` and `documents`.

| File | Site | Documents | Full documents* | Versions | Blocks | Tables | Links | Metrics snapshots | Size |
|---|---|---|---|---|---|---|---|---|---|
| [`jenkins-io.json`](jenkins-io.json) | jenkins.io (`/doc/`, `/blog/`) | 182 | 182 | 182 | 21,752 | 277 | 5,869 | 0 (no counters) | 6.8 MB |
| [`artifacthub.json`](artifacthub.json) | Artifact Hub (Tekton tasks and pipelines, Argo templates) | 136 | **127** | 136 | 2,753 | 68 | 3,468 | 136 (stars) | 1.5 MB |
| [`jenkins-community.json`](jenkins-community.json) | community.jenkins.io topics | 552 | **0** (metadata and links only) | **554** | 0 (10,284 in the database) | 0 (2 in the database) | 15,515 | 554 (likes, views, replies) | 4.1 MB |
| [`testsite-versions.json`](testsite-versions.json) | The project's local TestSite | 1 | 1 | **3** | 9 | 0 | 0 | 0 | 4 KB |

\* **Full** means the document's text (blocks) is included, which requires a licence (see below). Artifact Hub: 9
packages have none and are exported as metadata and link only. **Forum: since 2026-12-03 (P13) every topic is metadata
and links only**, because the forum states no licence for its posts. The crawl and the database keep the full blocks
(the scraper stores structured content for every site); only this public export leaves the text out.

## Documents with several versions
- **`testsite-versions.json`: `http://testsite-versions:8080/editable/<key>`, 3 versions.** From
  `scripts/demo-versioning.sh`:
  1. a full crawl gives version 1 ("Original content.");
  2. the page is edited and an incremental crawl gives version 2;
  3. a crawl with no change answers 304 and adds no version;
  4. the page is deleted (410), marked removed and kept;
  5. it's brought back with new text, which gives version 3 ("Restored content.").
  Versions are kept per distinct content hash; nothing is deleted.
- **`jenkins-community.json`: 2 topics with 2 versions, from real new replies.** The export lists both versions with
  their content hashes, dates and metrics but, like every forum topic, without the post text. The forum was re-crawled
  incrementally 17 h after the live crawl (2026-12-03, 09:18–09:38 UTC, 600 pages, all succeeded):
  - [`…/connection-issue-between-jenkins-server-and-windows-agent/18898`](https://community.jenkins.io/t/connection-issue-between-jenkins-server-and-windows-agent/18898):
    one new post (43 → 48 blocks; replies 8 → 9);
  - [`…/introduction-laraib-tariq-interested-in-contributing-gsoc-2027/37787`](https://community.jenkins.io/t/introduction-laraib-tariq-interested-in-contributing-gsoc-2027/37787):
    two new posts, the last dated 2026-12-03 (17 → 21 blocks; replies 4 → 6).

  Each new version has a new content hash and keeps version 1 unchanged. Each topic also got a second metrics
  snapshot: the counters are kept separately and never create a version themselves (ADR 0009).
- **Why only 2 topics, and only 2 new snapshots:** Discourse sends validators, so the incremental crawl asked
  conditionally. 550 of the 600 pages answered **`304 Not Modified`**, and only 50 came back with content (48 listing
  pages and these 2 topics). A 304 has no body, so nothing is extracted and no metrics snapshot is taken. Refreshing
  the counters of unchanged topics would need a full crawl.

## Document format
Each document has:
- **Current state:** `id`, `url`, `kind`, `title`, `status` (`active` or `removed`), `firstSeenAt`, `removedAt`,
  `currentVersion`, `concepts` (the shared join keys: plugin ids, tools), and `siteFields` (the site-specific fields
  of the current version).
- **`attribution`:** the credit, the licence, its URL, and the source page (below). `contentIncluded: false` marks a
  document exported as metadata and link only (its versions have no blocks).
- **`links`:** the page's outgoing links (`url`, `text`).
- **`versions`:** one entry per distinct content hash, oldest first. Each has `number`, `contentHash`, `capturedAt`,
  `title`, `publishedAt`, `siteFields` and the ordered **`blocks`**:
  - `heading` (`text`, `headingLevel`);
  - `paragraph` (`text`);
  - `list` (`items`, `ordered`);
  - `code` (`text`, `language`);
  - `table` (`caption`, `header`, `rows`).
  These are the field names of the API's `GET /documents/{id}/versions/{number}`, with null fields left out.
- **`metrics`:** every counter snapshot, oldest first. Forum: `likes`, `views`, `replies`. Artifact Hub: `stars`.
  Counters change all the time, so they're kept out of the content hash and don't create versions (ADR 0009).

## Licences and attribution
- **jenkins.io: CC BY-SA 4.0.** Content © Jenkins project,
  [CC BY-SA 4.0](https://creativecommons.org/licenses/by-sa/4.0/). Every document gives its source URL, and a blog
  post also names its authors. **ShareAlike: `jenkins-io.json` is released under CC BY-SA 4.0 as well.** The content
  was extracted and restructured (blocks, links, concepts).
- **Forum: no licence stated, so metadata and links only** (decided 2026-12-03, P13). Posts © their authors on
  community.jenkins.io. The forum names no content licence, and its "Terms of Service" link leads to the Jenkins Code
  of Conduct, which has none either. The [Linux Foundation Terms of Use](https://www.linuxfoundation.org/legal/terms)
  would license posts as CC BY 3.0, but the forum never links or names them, so we don't rely on them (evidence in
  `docs/compliance/sites.md`). Each topic keeps its title, category, tags, the topic author's handle, dates, links,
  versions (hashes and dates) and metrics, plus a link to the topic; `contentIncluded` is `false` and no post text or
  list of post authors is included. Same rule as the unlicensed Artifact Hub packages.
- **Artifact Hub: each package's own licence.** READMEs and metadata belong to their publishers. Every document
  names the publisher, the repository, the package page and a licence with its SPDX URL (`licenseUrls`):
  - **`licenseSource: "package"`** (8 packages): the publisher's Artifact Hub metadata names the licence.
  - **`licenseSource: "repository"`** (119 packages): the publisher's metadata names none, so the licence is taken
    from the `LICENSE` file of the package's **source repository** on GitHub, checked by hand on 2026-12-02. Each
    package page links its source manifest, which identifies the repository; for Red Hat's catalog, the manifest's
    `tekton.dev/source` repository was used. The document also carries `sourceRepository`, `licenseFile` and
    `licenseCheckedAt`. The checked list, with its evidence, is
    [`docs/compliance/artifacthub-repository-licences.csv`](../../docs/compliance/artifacthub-repository-licences.csv):
    Apache-2.0 for 117 packages and GPL-3.0 for 2 (`startxfr/tekton-catalog`). None of these repositories has a
    `NOTICE` file.
  - **No licence found** (9 packages): 8 Red Hat virtualization tasks whose source repository
    (`openshift-virtualization/openshift-virtualization-pipelines-tasks`) shows no licence, and `test-kaniko`, whose
    repository has none. These have `contentIncluded: false` and no blocks; only metadata and the link are kept.
- **`testsite-versions.json`:** generated by this project's local TestSite, with no third-party content.

The code that produced these files is the project's own; the licences above apply to the content.

## Known issues
- **3 Artifact Hub packages have a metrics snapshot without `stars`:** `test-kaniko/kaniko`,
  `shortbrain-tekton-tasks/go-crane-image` and `redhat-tekton-experimental-tasks/go-ko-image`. Their rendered pages
  have no "Star package" control, so no count could be read. The live run's stars check reported them (P12 plan,
  Changes).

## Reproducing
See the README, section "Reproducing the results". In short: `scripts/demo-live-sites.sh`,
`scripts/demo-versioning.sh`, the forum re-crawl at least 12 h later, then `scripts/export-sample.sh`, which re-checks
everything and prints PASS or FAIL.
