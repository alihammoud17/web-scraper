# P20: Phase 2 report, database dump, video script

- **Date:** 2026-12-13
- **Milestone:** M9 Phase 2 delivery
- **Branch:** `p20-report-dump`; `main` takes PRs only (ADR 0022)
- **Goal:** the Phase 2 part of the report (with responsible AI and governance), a publishable database dump, and the
  Phase 2 video script. Plain RAG only, no Part C (ADR 0019).
- **Status:** done
- **Approval:** approved in plan mode, saved with /save-plan

## Context
M7 (RAG core) and M8 (evaluation) are done. The brief's Phase 2 delivery still needs three things. First, the report must
cover the RAG part: architecture, chunking, models and cost, evaluation, scope, and responsible AI. Second, the data
must be shared as a database dump without text we may not publish. Third, a narrated video is needed. Decided in
planning:
- **Two videos, one per phase:** the P13 script stays the Phase 1 video, and a new script is written for Phase 2.
- **The dump goes in a GitHub Release, not in git:** the repository holds the script, a README and the dump's SHA-256.
- **The dump has no embeddings:** `worker --reindex` rebuilds them after a restore.
- **"Phase 1 gaps fixed" uses the existing record:** there is no outside feedback list. The section goes through the
  Phase 1 report's "Limitations and next steps" and the Phase 2 fixes in the CHANGELOG.

## Delivery: one PR (~1,000 lines)
| Part | Lines (est.) |
|---|---|
| report.md Phase 2 sections + Appendix A rows + summary | ~350 |
| `architecture.mmd` synced with README (+50 net), new `ask-sequence.mmd` (~40) | ~90 |
| `scripts/dump-db.sh` + `scripts/dump-db.sql` | ~150 |
| `data/dump/README.md`, `.gitignore` line | ~45 |
| `docs/report/video-script-phase-2.md` + pointer edits in `video-script.md` | ~80 |
| `docs/report/evidence/model-costs.txt`, `dump-db.txt` | ~50 (evidence, generated) |
| README, STATUS, CHANGELOG, plans index, manual-testing step 25, CLAUDE.md layout | ~100 |
| this plan | ~150 |

`report.pdf` and the diagram PNGs are generated and don't count toward the limit. **If the diff passes ~1,200 lines,**
the work splits into "part 1 of 2" (the dump script, its README, its evidence and manual-testing step) and "part 2 of
2" (the report, the diagrams, the video script, the PDF). Both stay under P20.

## Steps

### 1. Report: the Phase 2 part (`docs/report/report.md`)
The PDF stays one document. The title becomes "Distributed Web Scraper: report (Phases 1 and 2)" with today's date.
The Phase 1 chapters stay as they are. New chapters:
- [x] **§0 Summary:** one paragraph on Phase 2, and the links to both videos (filled in after recording) and the dump
  release.
- [x] **§8 Phase 2 scope:** plain RAG over the three crawled sites, behind the compliance gate. **No Part C** (ADR 0019),
  for three reasons: it is optional, plain RAG answers every question in the evaluation set, and a second track would
  split the time the evaluation needed.
- [x] **§9 Architecture:**
  - **What runs:** `diagrams/architecture.mmd` is replaced with the README's current diagram (current as of P18a, which
    adds Ollama, the `index` and `query` queues and `/ask`). §2.1's caption is updated to match.
  - **New `diagrams/ask-sequence.mmd`, from a URL to a cited answer:** crawl task → worker fetches, extracts and stores
    the version and its chunks (one transaction) → index job → embeddings (Ollama, cache by hash, `model_calls`) →
    `POST /ask` → API rate limit and cost cap → `query.tasks` request-reply → worker embeds the question → hybrid
    retrieval (licensed only) → distance gate 0.33 (refuse with no chat call) → one Haiku call over untrusted excerpts →
    citation check (grounded, unverified or refused) → API adds the URL and licence. Taken from `AnswerQuestion`,
    `RabbitMqQueryClient`, `IndexVersion` and `AskEndpoints`.
- [x] **§10 Phase 1 gaps fixed:** a table with each Phase 1 limitation, its status (fixed in Phase 2 or still open) and
  the evidence. Fixed in Phase 2:
  - CI security gates and branch rules (ADR 0022, `evidence/ci-gates.txt`);
  - the NU1903 restore failure;
  - Artifact Hub's new robots.txt rule (its view counter), blocked in the browser (P15c);
  - a licence on every document (the `document_licences` view);
  - the live re-crawl on the Phase 2 stack (P15c).

  Still open, said plainly: one queue for all sites, one RabbitMQ node, fixed retry delays.
- [x] **§11 Chunking comparison:**
  - **The two chunkers:** heading path (`StructureChunker`) and sentence windows (`SentenceWindowChunker`); why the
    first is the default.
  - **Data:** chunk counts and mean tokens per chunker, from one read-only query (saved in the evidence file), and the
    Recall@5 table per category from `eval/results/comparison.md`.
  - **Result:** sentence windows score lower in every category, most on multi-source questions (0.58 against 1.00).
- [x] **§12 Models and cost:**
  - **Embeddings:** `nomic-embed-text` against the alternative `bge-m3` (ADR 0020, not measured: switching to it is a
    migration).
  - **Chat:** Claude Haiku 5.5 against `qwen3.5:4b-q4_K_M`, measured in P19. Correct answers 22 against 21,
    unsupported claims 0 against 5, p50 1.25 s against 4.27 s, cost $0.0166 against $0.
  - **Total cost:** from `model_calls`, saved as `evidence/model-costs.txt`. Today the ledger shows 58 Haiku calls for
    $0.0320, 38 qwen calls for $0, and 1,842 embedding calls for $0. The figures are re-read when the report is built.
- [x] **§13 Evaluation:**
  - **Per category:** the table per category (Recall@5, correct, unsupported, refused), safety 8 of 8, and latency.
  - **Distance gate:** the gate ranges and why 0.33 stays.
  - **How grading was done:** Claude drafted the grades and the author checked each one by hand, as the P19 plan
    records.
  - **Three failures examined:** each with the question, what went wrong, the cause (retrieval or generation, using
    `retrieval.csv`) and what would fix it:
    - **S9:** the forum thread's answer was on the stored page but went unused, by both models;
    - **H6:** a multi-hop question that needs two pages, where the second hop was missed;
    - **qwen's M4:** an unsupported claim (and why Haiku made none).
- [x] **§14 Responsible AI and governance:**
  - **One table.** Columns: item, what the system does, evidence, Microsoft principle (Fairness, Reliability and safety,
    Privacy and security, Inclusiveness, Transparency, Accountability), and OWASP LLM risk.
  - **Rows:**
    - **Prompt injection defences:** delimited untrusted excerpts, no tools, and the P19 safety checks I1–I3 and D1–D3
      (LLM01).
    - **Hallucination controls:** the citation check, refusals (the gate and the model), the `grounded` status and the
      unsupported-claim count (LLM09).
    - **Output handling:** the answer is rendered as text, never as HTML; citation URLs come from the database, never
      from the model; snippets are sanitised (LLM05).
    - **Excessive agency:** one chat call with no tools and no thinking, and the model has no write path (LLM06).
    - **Abuse and cost limits:** 5 requests a minute, the question length limit, the daily cost cap, the
      request-reply timeout and the output token cap (LLM10).
    - **Explainability:** citations, snippets, scores, the model name in `model_calls`, and the versioned prompt
      `prompts/ask-v1.md`.
    - **Privacy:**
      - emails masked;
      - author handles kept in metadata, never in chunk text;
      - what is sent to Anthropic (the question and the excerpts only, no user data);
      - no training (the provider's terms, checked in P15a);
      - retention (`model_calls` holds no text) (LLM02).
    - **Accountability:** the cost ledger, ADRs 0019–0022, and the evaluation.
    - **Licences:** licensed excerpts only, and every citation carries its licence.
    - **Fairness and limits:** the system ranks documents, not people; English only; the sources are mostly Jenkins.
  - **After the table, one line:** LLM03, LLM04, LLM07 and LLM08 are not applicable, with half a sentence each.
- [x] **Limitations:** the Phase 2 items:
  - one run per question;
  - grades drafted by a model and checked by hand;
  - `unverified` statuses on "the sources don't say" sentences;
  - multi-hop recall at 0.69;
  - the gate can't separate on-topic unanswerable questions.
- [x] **How the project was planned:** M7–M9 added.
- [x] **Appendix A:** Phase 2 rows: RAG pipeline, chunking comparison, models with alternatives, cost, evaluation,
  safety, responsible AI, scope, dump, the Phase 2 video (and the Phase 1 video row pointing to its own link).
- [x] **Rebuild:** `scripts/build-report.sh` turns this into `report.pdf` and new PNGs.

### 2. Database dump (`scripts/dump-db.sh` + `scripts/dump-db.sql`)
Read-only on the live database. The script works on a copy inside the postgres container and uses `lib.sh`
(`say`, `info`, PASS/FAIL).
- [x] 1. Create `scraper_public` and copy into it with `pg_dump -Fc --exclude-table-data=embeddings | pg_restore`. The
  schema, the view and the pgvector extension all come along.
- [x] 2. Run `dump-db.sql` in the copy. It uses the same rule as the P12 export, through the existing
  `document_licences` view, for documents of `jenkins-community` or with a null licence (today 552 forum documents and 9
  Artifact Hub packages):
  - `content_blocks.text`, `caption`, `header` and `rows` are set to null;
  - `chunks.text` and `embed_text` are set to `''`;
  - `document_versions.search_vector` is set to null.

  For every document, titles, URLs, links, metrics, site fields and the author handles in chunk metadata stay, as in
  the P12 export. Removed everywhere: `page_fetches.raw_html` is set to null and `headers` to `'{}'` (raw pages of
  every site, and any cookies); `users.password_hash` is set to `''`. Kept: `model_calls` (the cost ledger, with no
  text in it).
- [x] 3. `pg_dump -Fc scraper_public > data/dump/scraper-phase-2.dump`. The file is git-ignored.
- [x] 4. **Checks**, each printing PASS or FAIL:
  - no block text or chunk text left for the redacted documents;
  - no `raw_html`;
  - no password hash;
  - 0 embeddings;
  - document counts per site equal to the live database's;
  - block text unchanged for the licensed documents;
  - the dump restores into a scratch database `scraper_restore_check` with the same row counts, and is then dropped.
- [x] 5. Drop `scraper_public`. Print the file size and its SHA-256.
- [x] `data/dump/README.md` covers:
  - what is in the dump and what was left out, and why;
  - the licence notice per site (the same wording as `data/sample/README.md`);
  - the crawl date (2026-12-09), the row counts and the SHA-256;
  - how to restore it into the compose postgres (`pg_restore`, then the migrator to seed the users, then
    `worker --reindex` for the embeddings);
  - the release link.

  The users' hashes are blanked, so the migrator seeds the users again. Whether `UserSeeder` updates existing rows is
  checked during implementation. If it doesn't, the dump leaves the `users` rows out instead (FKs permitting) and says
  so.
- [x] **Release:** after the PR is merged, `gh release create p20-data-dump data/dump/scraper-phase-2.dump` with the
  notes from the README. This is outward-facing, so **I ask you first**, or you upload the file yourself. The release
  link and the SHA-256 then go into the README, §0 and Appendix A in a small follow-up commit.

### 3. Video script, Phase 2 (`docs/report/video-script-phase-2.md`, ≤ 10:00)
It has the same form as the P13 script: before recording, segments with Time, Real, On screen and Narration columns,
fallbacks, and after recording. Segments:
- [x] **0:00–0:30 Intro and Phase 1 recap:** the three sites, the crawler, and a link to the Phase 1 video.
- [x] **0:30–1:30 Pipeline:** the architecture and sequence diagrams; one psql look at `chunks` and `model_calls`;
  `/search/hybrid`.
- [x] **1:30–2:30 Single fact on the Ask page:** a question graded `yes` in P19 (e.g. S6), with its `[n]` citations,
  snippet and licence.
- [x] **2:30–3:30 Multi-source:** for example M1, cited from both jenkins.io and the forum.
- [x] **3:30–4:30 Multi-hop:** for example H2, which combines two pages.
- [x] **4:30–5:15 Refusals:**
  - unanswerable (U1): the model declines;
  - off-topic (O1): the gate refuses, and `model_calls` shows no new chat row.
- [x] **5:15–7:00 A changed page updates the answer (`testsite-versions`):**
  1. Plant a fact on `/editable` and crawl it.
  2. Ask: the answer cites version 1.
  3. Edit the fact and re-crawl: version 2 and an index job.
  4. Ask again: the new fact, citing version 2.

  The commands are written out in the script and in manual-testing step 25. No new script.
- [x] **7:00–8:45 Evaluation:**
  - `comparison.md`: Recall@5 per chunker, and Haiku against qwen;
  - safety 8 of 8;
  - one failure from §13;
  - the total cost.
- [x] **8:45–9:30 Responsible AI:** the §14 table; a sixth question within a minute gets 429.
- [x] **9:30–10:00 Wrap-up:** the report, the dump release and the evaluation files.
- [x] `video-script.md` gets a line at the top ("the Phase 1 video; Phase 2: video-script-phase-2.md"), and its
  "After recording" now names both links.

### 4. Docs (same commit)
- [x] **README:** the one-line status, rows in the requirements map (report Phase 2, dump, Phase 2 video), the dump
  command in "Reproducing the results", and the documentation links. The architecture is unchanged, so no "current as
  of" edit.
- [x] **`docs/manual-testing.md`:** step 25, "Database dump (P20)", covering the dump script, its expected PASS lines, a
  restore check, and the changed-page commands from the video. The "current as of" line becomes P20.
- [x] **STATUS:** the date, M9 progress, the report, the dump and the video script.
- [x] **CHANGELOG:** entries under Unreleased (Added: the report's Phase 2 part, the dump script, the Phase 2 video
  script, the evidence; Configuration: `.gitignore`).
- [x] **Plans index and CLAUDE.md:** P20 set to in progress (and to done once the links are in); `scripts/dump-db.sh`
  and `data/dump/` added to CLAUDE.md's layout.
- [x] **Plan `## Part 3 of 3: the in-app guide (approved and built 2026-12-14)

**Why.** The videos are silent now (the instructor confirmed narration isn't required), so the UI has to explain
itself on screen. A guide like the ones most websites show ("click here to start a crawl") does that in the video, and
helps any reviewer who opens the app. It is part of P20, not a new plan: the plan list is fixed (rule 10), and the
guide serves the videos.

**Shape: built in, no new package.** Each main page gets a **"How to use this page"** card under its header:
numbered steps, one sentence each. Selecting a step scrolls to the element it names and outlines it ("click
**Start crawl** here"). The card opens by itself on a page's first visit, closes with **Got it**, and the choice is
kept in the browser (`localStorage`, one key per page). A **?** button in the page header opens it again.
- **No tour library** (driver.js, react-joyride): no new dependency, nothing to check against the nonce-based CSP in
  `proxy.ts`. The highlight is a Tailwind class set through a `data-` attribute, never an inline style.
- **No overlay:** the card sits in the page flow, so it never blocks a click, an existing E2E test or a screenshot
  of the page under it.
- **Roles:** a step whose target isn't on the page (admin controls, for a viewer) isn't listed.

**Pages (8):** dashboard, crawls, a crawl's detail, dead letters (admin); search, documents, a document, Ask (both
roles). Login, compare and raw fetch get none: they are one action each, or reached from a document.

**Steps**
- [x] `src/components/guide/page-guide.tsx` (client component): the card, the steps, the outline, the stored choice;
  keyboard reachable, `aria-controls` on the **?** button, no scroll animation under `prefers-reduced-motion`.
- [x] `src/lib/guides.ts`: the steps per page as data (title, text, target id). The texts follow the video captions'
  wording.
- [x] `PageHeader` takes an optional `guide` prop (the page's key) and renders the **?** button and the card. Pages
  pass it; the targets get `data-guide="…"` attributes (about 25, in the existing components).
- [x] **Vitest** `page-guide.test.tsx`: opens on first visit, **Got it** is remembered, **?** reopens, selecting a step
  outlines its target, a missing target's step isn't listed.
- [x] **E2E** `e2e/guide.spec.ts`: for admin and viewer, every page's guide opens and each listed step finds its
  target; the dismissal survives a reload. The other specs and `screenshots.spec.ts` set the guides as seen
  (`addInitScript`), so the existing screenshots don't change; one new screenshot shows the dashboard's guide.
- [x] **Docs:** manual-testing step 26 ("The in-app guide"), the README's Web UI row, CHANGELOG, CLAUDE.md's layout
  (`components/guide/`), `docs/screenshots/`. Both video scripts open a guide once (dashboard in Phase 1, Ask in
  Phase 2) and the captions say so.

**Size:** about 650 changed lines (component ~130, guide texts ~120, attributes ~30, tests ~180, docs ~190), one PR.

**Out of scope:** a guided tour across pages, a help centre or search, server-side storage of "seen" (per browser is
enough), translations.

## Changes`:** one dated entry for each change.

## Part 4 of 4: the videos, recorded by scripts (approved 2026-12-15)

**Why.** The videos are silent and the instructor accepts one recorded by an AI agent, so they can be recorded by
scripts instead of by hand: every take the same, no typing mistakes, captions timed to the real clips, one segment
redone without the rest, and the length checked against 10:00. The scripts are in the repository, so the video can be
rebuilt and reviewed like the rest. The video says so on its first card, and the report's responsible-AI chapter
covers it.

**Shape: shots, then one build.**
- **Browser shots** (`src/Scraper.Web/video/`, a Playwright config of its own, `pnpm video <shot>`): each shot drives
  the UI as the script says and records it at 1920×1080. A drawn pointer moves to each target before a click
  (Playwright's video shows no mouse). `caption("…", seconds)` logs each caption's time in the clip.
- **Terminal shots** (`scripts/video/tapes/*.tape`, VHS): the commands are typed at reading speed; waits for a
  demo to finish are hidden (`Hide`, `Wait`, `Show`) and announced by a "SKIPPED" caption. Captions are `# caption:`
  comments, timed from the tape's own typing and sleeps.
- **Stills** (the benchmark chart, report pages) and **title cards**, held for a set time.
- **`scripts/video/record.sh <video>`** records the shots in order, starting a shot beside another when the script
  shows two things at once. **`scripts/video/build.py <video>`** (uv, Pillow) draws the captions, lays them on the
  clips with ffmpeg, joins them, writes the `.mp4` and the `.srt` the captions came from, and fails above 10:00.
  The `.srt` files in `docs/report/` become its output: the captions' words live in the shots.
- **Tools:** VHS (Homebrew) and the ffmpeg already installed; no libass needed, since the captions are images.
  Nothing new in the app's dependencies.

**What stays as it was.** The live sites are crawled for real, with the same compliance checks (Artifact Hub's
banner first); the fresh-clone segment stops the main stack and brings it back (`stop`, never `down -v`); the
recordings go to `video-out/` (git-ignored) and are uploaded by the author.

**Size:** about 900 changed lines (the browser shots ~350, the tapes ~200, record and build ~250, docs ~100), one PR.

**Out of scope:** a voice-over, music, editing beyond joining clips and speeding up waits, recording the Phase 2
video before the Phase 1 one has been reviewed.

## Tests
No code changes, so no new xUnit, Vitest or Playwright tests. The approved plan's checks:
- **Dump script (integration, on the running stack):** `scripts/dump-db.sh` prints every check (step 2.4) as PASS and
  the restore check matches. Its output is saved to `docs/report/evidence/dump-db.txt`.
- **Live database unchanged:** row counts before and after the dump script.
- **Report build:** `scripts/build-report.sh` builds the PDF; both new diagrams render, and the README's Mermaid still
  renders on GitHub.
- **Changed-page demo (by hand):** the commands are run once before they go into the video script and step 25 (about
  $0.001 each in Haiku calls).
- **Regression:** `dotnet build` and `dotnet test` are unaffected; CI passes on the PR.
- **PR size:** the changed-line count is checked before opening the PR (generated files excluded).

## Decisions & trade-offs
- **Two videos, one per phase:** the P13 script already fills 10:00 with Phase 1. A combined video would cut the
  failure demos and the benchmark to seconds each.
- **Dump in a GitHub Release, script and checksum in git:** a binary dump of 10–20 MB can't be reviewed in a PR. Each
  regeneration would add to git history for good. The Release is one click for a reviewer, tied to a tag, and verified
  by the committed SHA-256.
- **No embeddings in the dump:** they are 185 MB in the database and can be rebuilt for free with `worker --reindex`
  (cached by hash). Leaving them out also avoids publishing vectors of text we may not publish.
- **Redaction through the existing `document_licences` view:** the same rule as the P12 export and `/ask`, with no
  second licence list.
- **"Phase 1 gaps fixed" from the existing record:** there is no outside feedback list. The Phase 1 limitations and
  the Phase 2 fixes in the CHANGELOG are the source.
- **One report PDF for both phases:** the Phase 1 chapters stay unchanged, and the Phase 2 chapters follow them.

## Alternatives considered
- **One combined 10-minute video:** rejected; Phase 1 would get about 4 minutes.
- **Committing the dump to `data/dump/`:** rejected because of the binary in history and no diff. It is acceptable only
  if the brief requires the dump in the repository, or if the real file is under about 5 MB.
- **Git LFS:** rejected because of bandwidth quotas, and because a clone without LFS gets a pointer file.
- **An external host (Google Drive and similar):** rejected; the link can break, and the file sits outside the
  repository.
- **Embeddings of licensed chunks in the dump:** rejected; at least about 50 MB more, for data that can be rebuilt.

## Out of scope
- Re-exporting `data/sample/`: it stays the P12 crawl, and the dump holds the 2026-12-09 crawl.
- Recording the videos: the author records them. P20 closes once both links are in.
- New code or endpoints, and an extra script for the changed-page demo.
- Re-ranking (P21).
- Embeddings in the dump.

## Changes

- **2026-12-13: implementation (one PR).**
  - **Dump, extra redaction:** `content_blocks.list_items` also holds text (list items), so `dump-db.sql` clears it
    with `text`, `caption`, `header` and `rows`; the plan missed it. Forum chunks' `heading_path` holds only the post
    number and date, so it stays. `chunks.search_vector` is generated from `embed_text`, so it empties by itself.
  - **Users stay in the dump:** `UserSeeder` upserts on the username and overwrites the hash, so the blanked rows are
    seeded again by the migrator after a restore (the plan's open question; no need to leave the rows out).
  - **Dump checks added beyond the plan:** chunk text of the licensed documents unchanged (md5, like the blocks), every
    other table's row count equal to the live database's, `model_calls` kept, the live database's row counts
    unchanged, and no scratch database left. Run: PASS in 7 s, 7,815,338 bytes, SHA-256 `659558b3…a846`
    (`evidence/dump-db.txt`). A text search of the restored SQL found no forum reply, `<!DOCTYPE` or PBKDF2 hash.
  - **Dump size 7.5 MB:** over the plan's "about 5 MB", so the file stays a Release, not a commit.
  - **Restore caveat, written in `data/dump/README.md` and the report's limitations:** `worker --reindex` embeds the
    redacted chunks' empty text, so their vectors carry no meaning; a restored database can't reproduce the forum
    answers. Changing the redaction (deleting those chunks) would make `ChunkBackfill` re-chunk them from the emptied
    blocks, which wasn't tested, so the rule stays as approved.
  - **Extra evidence file `evidence/chunk-stats.txt`:** the chunk counts per chunker and site (the plan put them "in
    the evidence file" without a name); `model-costs.txt` holds only the ledger.
  - **Failures examined, finding:** S9 and H6 are page-level hits but chunk-level misses (the answer is in a chunk of
    the right page that was most likely not among the six excerpts; checked with `current_chunks`). §13 says so, and
    the limitations note that Recall@5 counts pages.
  - **Video script:** M1 cites jenkins.io and Artifact Hub, not the forum (the plan's example); H2 is graded correct
    but its status is `unverified`, which the segment uses. The changed-page commands were run twice on 2026-12-13 (15 →
    45 minutes, versions 1 → 2, both `grounded`, two Haiku calls each) and their pages removed again (410), since
    they sit close to question S6; `eval-ask.py check` still 30 of 30.
  - **§14 table layout:** code paths shortened and column widths set so the PDF table fits the page (checked by
    rendering the pages).
  - **Diagrams:** `architecture.mmd` = the README's (current as of P18a, unchanged); new `ask-sequence.mmd`; both
    rendered by `build-report.sh` (PASS, 37 pages). No README or manual-testing diagram changed (no component,
    queue or table added), so the README's "current as of" line stays P18a.
  - **Verified:** `scripts/dump-db.sh` PASS; `scripts/build-report.sh` PASS; manual-testing step 25's SQL run against
    the database. No code changed, so `dotnet build`/`dotnet test` are left to CI.
  - **Added after review: `docs/report/video-commands.md`** (asked for by the author): the copy-paste commands for
    every segment of both videos. Its off-camera helpers, S6 (grounded, CC BY-SA 4.0), O1 (gate refusal) and the
    429 loop were run in zsh; the Phase 1 commands are the existing scripts and requests.
  - **Open:** the Release (`gh release create p20-data-dump`) after the merge, with the author's approval, then the
    links in the README, §0 and Appendix A; the two videos.
- **2026-12-14: delivered as two PRs.**
  - The change came to about 1,380 lines without the PDF, images and evidence, over the 1,200-line split point, so
    it is delivered as the plan says: **part 1 of 2** (`p20-dump`) holds the dump script and SQL, `data/dump/README.md`,
    its evidence, the `.gitignore` line, manual-testing step 25 and this plan; **part 2 of 2** (`p20-report-dump`) holds
    the report, the diagrams, the video scripts and commands, and the PDF. The README, STATUS, CHANGELOG and CLAUDE.md
    lines go with the part they describe.
- **2026-12-14: Phase 1 gaps moved out of the report (asked for by the author).**
  - The §10 table now lives in `docs/phase-1-gaps.md`, linked from `docs/STATUS.md` ("What is not done yet") and from
    Appendix A's "Phase 1 gaps fixed" row, which names the file instead of a section, so a reader of the brief's
    checklist still finds it. The report itself says nothing more about the gaps: "Limitations and next steps" keeps
    the Phase 1 list as written on 2026-12-03, without its pointer to §10.
  - The file adds a "Why it stays open" column for the six open gaps. The reasons come from ADRs 0009, 0012, 0018 and
    0019, the benchmark README and the P15c re-crawl. The browser benchmark's reason (the shared 0.2 navigations/s
    limit caps the live site whatever the worker count) was not written anywhere before.
  - §11–§14 became §10–§13, with every reference updated in the report, `video-script-phase-2.md` and
    `video-commands.md`; STATUS and the CHANGELOG say §8–§13.
  - **Verified:** `scripts/build-report.sh` PASS; no `§14` left in the report or video files; the rendered pages checked.
- **2026-12-14: silent videos with captions (asked for by the author).**
  - The instructor confirmed narration isn't required, so both videos are silent. New `docs/report/video-captions.srt`
    (76 captions) and `video-captions-phase-2.srt` (64) carry each script's narration column as on-screen text, with a
    title caption per segment and the skipped waits announced (`SKIPPED:` and `SPED UP:`, not an emoji a subtitle
    font may lack).
  - The captions are timed to the planned segment times, at most 2 lines of 42 characters and 14 characters a second
    at the fastest (the usual limit is 15–17). They are retimed to the **Real** column after the edit.
  - Both scripts say the video is silent, and every "say it in the narration" now says "in a caption".
    `video-commands.md` has a "Captions" section with the ffmpeg burn-in command.
  - **Not verified:** the burn-in itself. The Mac's ffmpeg has no libass (no `subtitles` filter), and pulling an
    ffmpeg image was not allowed, so the command is checked once a libass build is at hand.
  - **Part 3 planned:** the in-app guide, above. It waits for approval before any code.
- **2026-12-14: part 3, the in-app guide (approved by the author), on branch `p20-guide`.**
  - Built as planned: `components/guide/page-guide.tsx`, `lib/guides.ts` (8 pages, 25 steps), `PageHeader`'s `guide`
    prop, `data-guide` targets in the pages and in `DashboardLive`, `CrawlLive` and `AskForm`, and one CSS rule
    (`[data-guide-active]`) in `globals.css`.
  - **Differences from the plan:**
    - **"Guide" instead of "?":** an icon alone says less in a silent video; the button has the icon and the word.
    - **The document page** has no `PageHeader`, so its guide sits at the end of its own header, the button on the
      right.
    - **Compact on phones** (asked for by the author after the first screenshots): at 390 px the full card filled more
      than a screen. Under 640 px it lists only the step titles; tapping one opens its sentence and outlines its
      element. Wider screens are unchanged.
    - **Targets are followed live:** a `MutationObserver` through `useSyncExternalStore` (no setState in an effect),
      so a step appears when its element does (an answer, a dashboard refresh).
    - **"5 s" kept on one line** (a no-break space), seen wrapping in the phone screenshot.
  - Both video scripts show a guide once (the viewer's dashboard in Phase 1, the Ask page in Phase 2), with one
    caption each; `video-commands.md` says when. Captions: 77 and 65.
  - **Verified:** `pnpm typecheck`, `pnpm lint`, `pnpm test` (135, 6 of them the guide's), `pnpm e2e` (25 passed;
    `guide.spec.ts`: admin on all 8 pages, viewer, phone), `SCREENSHOTS=1 pnpm e2e screenshots` (every view
    rewritten, as the header now has the Guide button; 4 new `guide-*`), each checked at 390 and 1440 px. The web
    container was rebuilt for the E2E run.
- **2026-12-15: the crawl progress bar fills from the left (found by the author while reviewing #62).**
  - `TaskBar` drew its segments in `TASK_STATUSES` order (queued, in progress, succeeded …), the order of the stage
    cells. The queued part is faint, so the blue fill seemed to grow from the right. The bar now has its own order:
    succeeded, skipped, failed, dead-lettered, in progress, queued. The stage cells and the screen-reader sentence
    are unchanged.
  - Part of this PR, not a new plan (the list is fixed, rule 10): a few lines in the web UI that part 3 already changes.
  - **Verified:** `task-bar.test.tsx` (a new test for the segment order; the share test's expected order updated),
    `pnpm typecheck`, `pnpm lint`, `pnpm e2e` (25 passed). The screenshots are not regenerated: every crawl in them is
    complete, so their bars are solid blue either way.
- **2026-12-15: what the workers are on (asked for by the author after testing the autoscaler).**
  - **The question:** the Autoscaling panel didn't say which crawl a scaling step was for, or how many workers a
    crawl used. Workers aren't assigned to crawls (one shared queue; the autoscaler reads only the total waiting
    tasks), but each worker holds one crawl task at a time (prefetch 1), so a running crawl's in-progress tasks are
    the workers on it now.
  - **Built (3 of the 5 options offered):** the panel's **Now** line, "N of M workers on it now" on the running crawl
    (dashboard and crawl page) with a **Workers** column in the crawls table (from `md` up), and a subtitle that says
    the workers are shared by all running crawls; the guide's "Watch the autoscaler" step says the same.
    **Not built:** naming the crawls that ran at each scaling step, and a chart of the worker count over time.
  - **Data:** `loadDashboard` also asks `GET /crawls?status=Running` (up to 50), since a running crawl can be older
    than the 8 recent ones; `getCrawl` reads `/health` for the active workers (null when it fails, and the line then
    gives the count alone). "Idle or other jobs" covers workers on index or query jobs, which aren't crawl tasks.
  - **Verified:** `lib/workers.test.ts` (4), `autoscaler-panel.test.tsx` (+2), `dashboard.test.ts` (the running
    crawls asked for), 142 unit tests; `pnpm e2e` (25, the autoscaler test checks the Now line); typecheck and lint.
    Seen during a TestSite crawl: "Now: testsite 3 · idle or other jobs 0" and "3 of 3 workers on it now".
    Manual-testing step 16 says what to look for.
- **2026-12-15: select boxes that overlapped their neighbours (found by the author).**
  - **Dashboard, Start a crawl:** with "Scraper Test Site (versioning demo)" chosen, the Site box ran up to about
    190 px under Mode. A grid item doesn't shrink below its content unless told to, and the shadcn trigger sets its
    value to both `line-clamp-1` and `flex` (the display wins, so nothing clamps). Fixed with `min-w-0` on both
    columns and a `block truncate` value (an ellipsis). `components/ui/select.tsx` is left as generated.
  - **Search page:** the native Site select, sized by its longest option, ran 16 px under the Search button; it now
    fills its 14rem column (`w-full min-w-0`), as the Ask form's already did. The other native selects sit in
    wrapping flex rows and can't overlap.
  - **Verified:** measured at 1440, 1280, 1024 and 768 px (the Site box now ends 12 px before Mode); a new E2E test
    (`dashboard.spec.ts`) chooses the longest site and checks both forms; `pnpm e2e` 26 passed, 142 unit tests,
    typecheck and lint; screenshots regenerated.
  - The E2E run waited about 15 minutes for a Full crawl of `jenkins-community` that was running on the stack (not
    started by this work; left to finish).
- **2026-12-15: part 4, the videos recorded by scripts (asked for by the author; the instructor accepts it).**
  - **Dry check first** (Phase 1 script against today's database): every segment works except the re-crawl segment's
    numbers. The 2026-12-02/03 crawls are no longer in the database, so "550 of 600 answered 304" and fallback 4's
    topics were stale. The 304 and version numbers are now read from the database while recording, the fallbacks point
    at the 2026-12-09/14 crawls, and the rate-limit caption names each site.
  - **One Python file instead of `record.sh` + `build.py`:** `scripts/video/video.py record | build`, so the shot list is
    read in one place. `"with"` takes a whole shot (the autoscaler's panel is recorded beside its demo).
  - **No libass:** captions are drawn as images (Pillow, San Francisco for the → and · glyphs) and laid on with the
    ffmpeg already installed. Terminals are recorded 880 px high and padded with their own background, so long demo
    output never runs under a caption.
  - **Sign-out seen once:** in the first take, signing out showed "Your session expired". It didn't happen again from
    any page tried (dashboard, search, documents, a document, Raw fetch), so it isn't fixed; the admin part became a
    shot of its own (`p1-stop`) with a fresh browser.
  - **Full-size browser shots:** Playwright records a page at its CSS size, so a 1280×720 window at 1.5× filled only
    two thirds of the frame. The page is now 1920×1080 with a 150 % zoom (the same layout, drawn sharp); the drawn
    pointer undoes the zoom. Every shot has a 30 s limit per action, so a missing element fails instead of hanging.
  - **The autoscaler shot ends at part 1's own scale-in** (the newest decision reads "→ 2 … lower for"), not at part 2's
    forced one ("above the maximum of 2"), which happens with tasks still waiting and would contradict the caption.
  - **Verified on the local shots** (all but the fresh clone and the live crawls, which wait for the author's go-ahead):
    a 7:14 build, 26 clips and 75 captions, checked frame by frame; typecheck and lint pass.
  - **The full recording (approved by the author):** Artifact Hub's banner announced no maintenance (an "info" event
    notice). Two takes failed early and were fixed: VHS trims the prompt's trailing space (the tape now waits for
    `^\$ ?$`), and GitHub's first CI-run link was hidden (the shot points at a visible one; `point()` waits for
    visibility). The third take ran end to end: the fresh clone (removed afterwards, `-p ws-video` only), the live
    crawls (2 → 4 workers; this crawl's forum numbers: 551 of 600 answered 304, a topic became version 3), the demos,
    the UI and the autoscaler. The forum topic shot was redone because it pointed before the page had rendered (shots
    now wait for the panel they point at). Build: **9:27.3**, 29 clips, 98 captions; captions under 0.5 s (a wait
    that ended at once) are dropped, and two fresh-clone captions were shortened to be readable.
  - **Published** as the GitHub Release `phase-1-video` (the `.mp4` and its `.srt`), kept out of git so the history
    doesn't carry a 21 MB file; linked from the README, report §0 and Appendix A, and STATUS (PR #63).
- **2026-12-15: the Phase 2 video recorded by scripts.**
  - **Shots:** 7 browser shots, 4 tapes, 6 stills (the report's diagrams, and cropped PDF pages for S9, the cost and
    §13: `video.py` renders `"page"` + `"clip"` with pymupdf), 9 title cards. `changed-page.sh` waits until the new
    version's chunks are all embedded instead of a fixed sleep. Off-camera waits of 61 s keep the 5-a-minute limit
    clear before the changed page and the burst.
  - **What the day's live crawl changed:** `eval-ask.py check` gave 28 of 30. U1 became answerable (the
    system-properties page was stored; the answer cited it, grounded), so the refusal shot asks U2 instead; M1's
    jenkins.io page is at version 2 and its answer is weaker (it still cites both sites). The evaluation itself is
    unchanged: it ran on 2026-12-12's data.
  - **Fixes while recording:** a source's site shows as its name ("Artifact Hub"), not its domain; `record --from`
    resumes a run (a variable shadowed the function at first); the H2 caption now says what the status checks; the
    changed page's captions got 3–4 s of hold.
  - **Verified:** 7:10, 28 clips, 66 captions, no short caption; 16 frames checked; lint and typecheck pass. About 12
    Haiku calls in all.
- **2026-12-15: the dump's Release; P20 done.**
  - **Released** `p20-data-dump` with the author's go-ahead, targeting `main`: `scraper-phase-2.dump` (7,815,338
    bytes); the downloaded file's SHA-256 equals the README's.
  - **Checked before publishing,** on a text restore of the file: both `users.password_hash` empty, `embeddings` and
    `page_fetches.raw_html` empty, no value from `.env`. The only private-key text is an elided example quoted from a
    public docs page (first and last line).
  - **Links:** `data/dump/README.md`, report §0 and Appendix A (PDF rebuilt), README (status and requirements map),
    STATUS; plan, plans index and CLAUDE.md set to done. The changelog's Unreleased becomes the P20 · M9 section.
  - **Delivered across PRs #60–#67:** the report, the dump, the in-app guide, both videos and their recording scripts.
    P21 (re-ranking) is the remaining, optional bonus.

