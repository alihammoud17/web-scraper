# Video script, Phase 2 (P20)

**The Phase 2 video: RAG over the crawled content.** The Phase 1 video (the crawler) follows
[`video-script.md`](video-script.md). **Target: 10:00, the limit.** If the rehearsal runs long, cut the multi-hop
segment first. The commands to paste, segment by segment, are in [`video-commands.md`](video-commands.md). Recorded
segment by segment and cut together; every skipped wait is announced in a caption. The **Real** column is filled in at the rehearsal, the day before recording.

**A silent video with captions** (narration isn't required, the instructor confirmed on 2026-12-14). The narration
column becomes on-screen text: [`video-captions-phase-2.srt`](video-captions-phase-2.srt), one caption per point, a title caption per
segment, at most 2 lines of 42 characters and 15 characters a second. The captions are timed to the planned times
below. **Recorded by scripts** as the Phase 1 one is (`video-commands.md`, "Recording with scripts"):
`scripts/video/phase-2.json`, `src/Scraper.Web/video/phase-2.video.ts` and `scripts/video/tapes/p2-*.tape`;
[`video-captions-phase-2.srt`](video-captions-phase-2.srt) is written from them. Recorded on 2026-12-15 (7:10). Two
changes from the table below, both from that day's live crawl: the on-topic refusal asks **U2** (Tekton Chains with a
cloud KMS key), because U1 became answerable once the system-properties page was stored; and M1's answer says the
jenkins.io excerpts don't explain the Maven cache (the Docker pipeline page changed), while still citing both sites.

## Before recording

- **Stack:** the main stack with the 2026-12-09 crawl, its embeddings and the P19 runs. **Never `docker compose down
  -v`.** The worker answers with Claude Haiku 5.5 (`.env` defaults; `AI_CHAT_PROVIDER=anthropic`). Check that
  `uv run scripts/eval-ask.py check` prints `30 of 30 rows pass`.
- **Budget:** the recording makes about 15 Haiku calls (about $0.01). The rate limit allows 5 questions a minute per
  user, so wait a minute between segments 3–6. Segment 8 uses the limit on purpose.
- **Windows:**
  - A terminal, font at 18 pt or more, with `T=$(…)` set off camera to an admin token
    (`scripts/lib.sh`'s `api_token admin`).
  - A browser, signed in as viewer, on `http://localhost:8081/ask`, with the Ask page's guide not closed yet (if it
    was, delete `guide:seen:ask` in DevTools → Application → Local storage).
  - `docs/report/report.pdf` open at §9 and §13, and `eval/results/comparison.md`.
- **Never on screen:** `.env`, the token, the Anthropic key.
- **Forum text on screen:** short quotes only (no licence stated, `docs/compliance/sites.md`). Show a forum
  citation's snippet with its URL and licence, and never scroll through a topic.

## Segments

| Time | Real | Segment | On screen | Narration (key points) |
|---|---|---|---|---|
| 0:00–0:30 | | **Intro and Phase 1 recap** | README "Target sites"; the Phase 1 video's link | Phase 1 built a polite, distributed crawler for jenkins.io, Artifact Hub and the Jenkins forum (see the Phase 1 video). Phase 2 answers questions over what it stored: plain RAG with citations, no Part C (ADR 0019) |
| 0:30–1:30 | | **The pipeline** | The report's §2.1 architecture and §9.2 sequence diagrams; psql: `select chunker, count(*) from current_chunks group by 1;` and `select kind, model, count(*), sum(cost_usd) from model_calls group by 1, 2;`; request 21 of `scraper.http` (`/search/hybrid`) | Each new version is cut into chunks along its headings in the crawl's own transaction. An index job then embeds them on Ollama, cached by hash. Every model call is a row in the cost ledger. The API never calls a model: a worker answers by request-reply. Hybrid search fuses a keyword ranking and a vector ranking |
| 1:30–2:30 | | **A single fact (S6)** | Ask page: its guide is open (a first visit); **Show me** on "Ask a question", then **Got it**. "After how long without a ping reply does Jenkins consider an agent connection lost?" → `grounded`, 4 minutes, `[1]`; open the source, show the snippet and **CC BY-SA 4.0** | Six excerpts from licensed documents, one chat call, no tools. The server checks every `[n]` and takes the URL, title and licence from the database, never from the model. `grounded` means every sentence cites an excerpt |
| 2:30–3:30 | | **Several sources (M1)** | Ask: "How do I keep the Maven local repository between builds in a Jenkins Docker pipeline, and how does the Tekton maven task on Artifact Hub keep it?" → citations from jenkins.io and Artifact Hub, each with its licence (an Apache-2.0 package) | The two sites have different licences, and each citation carries its own. When all six excerpts come from one site, the sixth gives way to the best chunk of another site, if it's relevant |
| 3:30–4:30 | | **Two hops (H2)** | Ask: "Can I install the Batch Control plugin on a controller that runs on Java 17?" → "No", needs Java 21 or 25; status `unverified` and its reason | The answer joins a blog post and the Java support policy. It's correct, but marked `unverified`: one sentence says what the sources don't cover and cites nothing. The status is mechanical, so anyone can check it. Multi-hop is the weakest category (Recall@5 0.69) |
| 4:30–5:15 | | **Refusals** | Ask U1: "What is the default value of the hudson.model.DirectoryBrowserSupport.CSP system property?" → `refused` by the model. Ask O1 (off-topic, from `eval/safety.json`) → `refused`, reason "distance 0.453 … farther than 0.33"; psql: `select count(*) from model_calls where kind = 'Chat';` before and after O1, unchanged | Two ways to refuse. On-topic but not in the sources: the model says so. Off-topic: the distance gate refuses before any paid call, so the ledger shows no new chat row |
| 5:15–7:00 | | **A changed page changes the answer** (`testsite-versions`) | The commands below, in order, with the answers and the psql version count | A crawled page that changes gets a new version. Its chunks are cut and embedded, and only the current version's chunks are retrieved. So the answer follows the page, and the old version is kept, not deleted |
| 7:00–8:45 | | **Evaluation** | `eval/results/comparison.md`: Recall@5 per chunker, Haiku against qwen; a `summary.md` safety table (8 of 8); the report's §12 failure S9; §11 total cost | 30 questions checked against the stored pages, 8 safety checks, graded by hand (drafts by Claude, every row checked). Heading chunks beat sentence windows in every category but listing. Haiku: 22 of 26 correct, no unsupported claim. qwen: 21, but 5 unsupported claims, and 3× slower. S9: the right page, the wrong chunk. All of Phase 2 cost $0.032 |
| 8:45–9:30 | | **Responsible AI** | The report's §13 table; then six quick questions in a minute: the sixth gets **429** with `Retry-After` | Excerpts are data, not instructions; no tools; output rendered as text; URLs from the database; emails masked and handles kept out of chunks; licensed text only. Limits: 5 a minute, 500 characters, a daily cost cap from the ledger, a 30 s timeout |
| 9:30–10:00 | | **Wrap-up** | `docs/report/report.pdf`; the GitHub Release `p20-data-dump` and `data/dump/README.md`; `eval/results/` | The report covers both phases. The database dump leaves out what can't be published (forum text, raw pages, password hashes) and its checksum is in the repository. The evaluation's answers and grades are all in `eval/results/` |

### The changed page (5:15–7:00)

```bash
key=video-$(date +%s); url="http://testsite-versions:8080/editable/$key"
page() { printf '<h1>Idle agents on the demo controller</h1>\n<p>On the demo controller, an idle Jenkins agent is disconnected after %s minutes. The timeout is set in Manage Jenkins, Nodes.</p>\n' "$1"; }
ask() { curl -s -X POST localhost:8080/ask -H "Authorization: Bearer $T" -H 'content-type: application/json' \
  -d '{"question":"After how many minutes is an idle agent disconnected on the demo controller?","site":"testsite-versions"}'; echo; }
crawl() { curl -s -X POST localhost:8080/crawls -H "Authorization: Bearer $T" -H 'content-type: application/json' \
  -d "{\"siteId\":\"testsite-versions\",\"mode\":\"$1\",\"seeds\":[\"$url\"]}"; echo; }
version="select v.version_number from documents d join pages p on p.id = d.page_id join document_versions v on v.id = d.current_version_id where p.url = '$url'"

page 15 | curl -s -X POST localhost:8090/editable/$key -H 'content-type: text/html' --data-binary @-   # 1. plant the fact
crawl Full                                                                                          #    and crawl it
docker compose exec postgres psql -U scraper -d scraper -tAc "$version"                            # → 1
ask                                                                                                 # 2. "… 15 minutes [1]", grounded
page 45 | curl -s -X POST localhost:8090/editable/$key -H 'content-type: text/html' --data-binary @-   # 3. change the fact
crawl Incremental                                                                                   #    re-crawl: ETag changed → 200
docker compose exec postgres psql -U scraper -d scraper -tAc "$version"                            # → 2
ask                                                                                                 # 4. "… 45 minutes [1]", grounded
curl -s -X DELETE localhost:8090/editable/$key; crawl Incremental                                   # off camera: 410, page marked removed
```

Wait about 10 s after each crawl: the crawl, then the index job (one chunk), must finish before the question. Run on
2026-12-13: 15 minutes from version 1, then 45 minutes from version 2, both `grounded` with one citation
(`docs/manual-testing.md` step 25). **Remove the page afterwards:** it sits close to the evaluation's question S6.

## Fallbacks

1. **Haiku is down or the key fails (502):** use the rehearsal take of the segment, and say so in a caption.
2. **An answer differs from the evaluation's** (one run per question, §12 of the report): show it as it is and read
   its status; the graded answers are in `eval/results/2026-12-12-haiku/answers.jsonl`.
3. **Ollama is slow to start:** `/search/hybrid` answers keyword only, marked `degraded`. Wait for the worker's
   `Models:` log line, then record again.

## After recording

- Upload (unlisted is fine), check that the link works **logged out** and that the video is under 10:00.
- Put the link in the report's §0 and Appendix A, the README's requirements map and `video-script.md`'s "After
  recording", with the timestamps above (as recorded). Then run `scripts/build-report.sh` and commit `report.pdf`.
