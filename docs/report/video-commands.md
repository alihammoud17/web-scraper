# Video commands: copy-paste per segment

The commands for both videos, segment by segment, in the order of [`video-script.md`](video-script.md) (Phase 1) and
[`video-script-phase-2.md`](video-script-phase-2.md) (Phase 2). The scripts say what to show and what the captions say; this file is
what to type. Run everything from the repository root (`~/web-scraper`) unless a block says otherwise.

## Off camera, before each recording session

Paste this into the recording terminal **before** you start recording. It sets tokens and helpers and prints nothing
secret. Never `echo $T` on camera.

```bash
cd ~/web-scraper
T=$(bash -c 'source scripts/lib.sh; api_token admin')       # admin token (60 minutes; paste again after an hour)
V=$(bash -c 'source scripts/lib.sh; api_token viewer')      # viewer token
psql_() { docker compose exec postgres psql -U scraper -d scraper "$@"; }
# ask "question" [site]: POST /ask as the viewer, printed as status, answer and numbered citations.
ask() {
  python3 -c 'import json,sys; print(json.dumps({"question": sys.argv[1], "site": (sys.argv[2] or None)}))' "$1" "${2:-}" \
  | curl -s -X POST localhost:8080/ask -H "Authorization: Bearer $V" -H 'content-type: application/json' --data-binary @- -D /tmp/ask-headers \
  | python3 -c 'import json,sys
a = json.load(sys.stdin)
if "answer" not in a: print(json.dumps(a, indent=2)); sys.exit()
print("STATUS:", a["status"], "|", a.get("reason") or ""); print(); print(a["answer"] or "(no answer)"); print()
for c in a["citations"]: print("[%s] %s  (%s)" % (c["number"], c["url"], c["licence"]))'
  head -1 /tmp/ask-headers
}
clear
```

---

# Phase 1 video (the crawler)

## 0:00–0:30 Intro
Nothing to type: README "Target sites" in the browser, then the green CI run on `main`.

## 0:30–1:30 One-command start (fresh clone, scratch folder)

Off camera first: stop the main stack (**`stop`, never `down -v`**), so the ports are free.

```bash
docker compose stop
```

On camera:

```bash
cd ~ && rm -rf ws-video && git clone https://github.com/alihammoud17/web-scraper ws-video && cd ws-video
cp .env.example .env            # off camera: fill it in, e.g. cp ~/web-scraper/.env .env (never show it)
docker compose up --build -d    # the wait is cut and announced
docker compose ps -a            # migrator "Exited (0)", the rest "Up"
curl -s localhost:8080/health | python3 -m json.tool
```

Off camera after the segment: tear down **the scratch stack only**, then bring the main stack back.

```bash
cd ~/ws-video && docker compose down -v      # ws-video ONLY: its own project and volume
cd ~/web-scraper && docker compose start
```

Then paste the off-camera block at the top again (the tokens).

## 1:30–3:00 Crawls of all 3 sites and scaling up (main stack)

Before: look at Artifact Hub's banner (maintenance window → fallback 2 of the Phase 1 script). Start the crawls on
the dashboard as admin (`http://localhost:8081`). The same from the terminal, if the UI misbehaves:

```bash
for body in '{"siteId":"jenkins-io","mode":"Full"}' '{"siteId":"artifacthub","mode":"Full"}' '{"siteId":"jenkins-community","mode":"Incremental"}'; do
  curl -s -X POST localhost:8080/crawls -H "Authorization: Bearer $T" -H 'content-type: application/json' -d "$body"; echo
done
```

Right pane: `docker compose logs -f worker`. With the autoscaler stopped, scale by hand instead:

```bash
docker compose stop autoscaler && docker compose up -d --scale worker=4 worker
docker compose up -d --no-deps autoscaler    # afterwards: the autoscaler takes over again
```

## 3:00–6:00 The 4 failure scenarios (after the live crawls have finished)

```bash
scripts/demo-worker-kill.sh
scripts/demo-timeout.sh
scripts/demo-429.sh
scripts/demo-dlq.sh            # then Retry on the UI's Dead letters page
```

## 6:00–7:30 Incremental re-crawl and version history

The forum crawl's detail page on the dashboard. Forum topics with a version 2 (show briefly, URL visible). **This
database is the 2026-12-09 re-crawl, not P12's:** checked on 2026-12-13, no forum topic had a version 2 yet, so the
query only shows rows after segment 1:30's Incremental forum crawl (topics with new replies since 2026-12-09). If it
still shows none, use `demo-versioning.sh` alone and say so in a caption.

```bash
psql_ -c "select p.url, count(*) as versions from documents d join pages p on p.id = d.page_id
  join document_versions v on v.document_id = d.id where p.site_id = 'jenkins-community'
  group by p.url having count(*) > 1;"
scripts/demo-versioning.sh     # 304, 410, version 3; then Compare v2 → v3 on its document page
```

## 7:30–9:00 The UI
In the browser: a private window as **viewer** (the dashboard's guide opens: **Show me** on one step, **Got it**;
`/crawls` → 403), search `withCredentials` with the jenkins.io filter,
a document with a table and Jenkinsfile code, **Raw fetch**. As **admin**: start a crawl, then **Stop** it:

```bash
curl -s -X POST localhost:8080/crawls -H "Authorization: Bearer $T" -H 'content-type: application/json' \
  -d "{\"siteId\":\"testsite\",\"seeds\":[\"http://testsite:8080/tree/video-$(date +%s)\"]}"; echo
```

## 9:00–9:30 Autoscaling (bonus)

```bash
scripts/demo-autoscale.sh      # beside the dashboard's Autoscaling panel; waits sped up and announced
```

## 9:30–10:00 Benchmark and wrap-up

```bash
open docs/benchmark/scaling.png docs/report/report.pdf
```

---

# Phase 2 video (RAG)

Before: `uv run scripts/eval-ask.py check` → `30 of 30 rows pass`. `/ask` allows 5 questions a minute per user:
wait a minute between the Ask segments.

## 0:00–0:30 Intro and Phase 1 recap
Nothing to type: README "Target sites", the Phase 1 video's link.

## 0:30–1:30 The pipeline

```bash
open docs/report/report.pdf     # §2.1 and §9.2
psql_ -c "select chunker, count(*) from current_chunks group by 1;"
psql_ -c "select kind, model, count(*), sum(cost_usd) from model_calls group by 1, 2 order by 1, 2;"
curl -s "localhost:8080/search/hybrid?q=how%20do%20I%20use%20withCredentials%20in%20a%20pipeline&site=jenkins-io&top=5" \
  -H "Authorization: Bearer $V" | python3 -m json.tool | head -40
```

## 1:30–2:30 A single fact (S6)
On the Ask page (`http://localhost:8081/ask`): its guide first (**Show me** on "Ask a question", **Got it**). Then ask
there, or in the terminal:

```bash
ask "After how long without a ping reply does Jenkins consider an agent connection lost?"
```

## 2:30–3:30 Several sources (M1)

```bash
ask "How do I keep the Maven local repository between builds in a Jenkins Docker pipeline, and how does the Tekton maven task on Artifact Hub keep it?"
```

## 3:30–4:30 Two hops (H2)

```bash
ask "Can I install the Batch Control plugin on a controller that runs on Java 17?"
```

## 4:30–5:15 Refusals

```bash
ask "What is the default value of the hudson.model.DirectoryBrowserSupport.CSP system property?"   # refused by the model
psql_ -tAc "select count(*) from model_calls where kind = 'Chat';"                                   # note the number
ask "What is a good recipe for banana bread?"                                                        # refused by the gate
psql_ -tAc "select count(*) from model_calls where kind = 'Chat';"                                   # the same number
```

## 5:15–7:00 A changed page changes the answer

```bash
key=video-$(date +%s); url="http://testsite-versions:8080/editable/$key"
page() { printf '<h1>Idle agents on the demo controller</h1>\n<p>On the demo controller, an idle Jenkins agent is disconnected after %s minutes. The timeout is set in Manage Jenkins, Nodes.</p>\n' "$1"; }
crawl() { curl -s -X POST localhost:8080/crawls -H "Authorization: Bearer $T" -H 'content-type: application/json' \
  -d "{\"siteId\":\"testsite-versions\",\"mode\":\"$1\",\"seeds\":[\"$url\"]}"; echo; }
version() { psql_ -tAc "select v.version_number from documents d join pages p on p.id = d.page_id join document_versions v on v.id = d.current_version_id where p.url = '$url'"; }
q="After how many minutes is an idle agent disconnected on the demo controller?"
```

```bash
page 15 | curl -s -X POST localhost:8090/editable/$key -H 'content-type: text/html' --data-binary @-; echo   # 1. plant
crawl Full; sleep 10; version                                                                              #    → 1
ask "$q" testsite-versions                                                                                 # 2. 15 minutes [1]
```

```bash
page 45 | curl -s -X POST localhost:8090/editable/$key -H 'content-type: text/html' --data-binary @-; echo   # 3. change
crawl Incremental; sleep 10; version                                                                       #    → 2
ask "$q" testsite-versions                                                                                 # 4. 45 minutes [1]
```

Off camera afterwards (the page sits close to the evaluation's question S6):

```bash
curl -s -X DELETE localhost:8090/editable/$key; echo; crawl Incremental
```

## 7:00–8:45 Evaluation

```bash
cat eval/results/comparison.md
sed -n '/| Safety check/,/| O2/p' eval/results/2026-12-12-haiku/summary.md
cat docs/report/evidence/model-costs.txt
open docs/report/report.pdf     # §12, failure S9; §11, total cost
```

## 8:45–9:30 Responsible AI
The report's §13 table, then six questions in a row. The off-topic question is refused by the gate, so no paid call;
the sixth answers **429** with `Retry-After` (wait a minute after the previous segments first).

```bash
for i in 1 2 3 4 5 6; do echo "-- $i"; ask "What is a good recipe for banana bread?" | grep -E 'STATUS|HTTP|"status"'; done
```

## 9:30–10:00 Wrap-up

```bash
open docs/report/report.pdf data/dump/README.md
ls eval/results/2026-12-12-haiku/
```
Then the GitHub Release `p20-data-dump` in the browser.

# Recording with scripts (both videos)

The videos are recorded by scripts (P20 part 4): every take is the same, the captions are timed to the real clips, and
one segment can be redone alone. The commands in the sections above are what the shots type and click.

**Tools, once:** `brew install vhs` (it brings `ttyd`; the ffmpeg already installed is enough: the captions are drawn as
images, no libass needed), `uv`, and in `src/Scraper.Web` `pnpm install` and `pnpm exec playwright install chromium`.

**Before:** the stack running with its data, Artifact Hub's banner checked (no announced maintenance), nothing else
crawling, and a reviewed `scripts/video/<video>.json`.

```bash
uv run scripts/video/video.py record phase-1          # every shot in order, ~60 min (the live crawls wait off camera)
uv run scripts/video/video.py record phase-1 p1-ui    # redo one shot (or several, by name)
uv run scripts/video/video.py build phase-1           # → video-out/phase-1.mp4 and docs/report/video-captions.srt
```

- **Shots:** `scripts/video/phase-1.json` lists them in play order: title cards, browser shots
  (`src/Scraper.Web/video/phase-1.video.ts`, `pnpm video -g <shot>` alone), terminal shots
  (`scripts/video/tapes/<shot>.tape`, `vhs` alone) and stills. `{"run": …}` steps run off camera, in full recordings
  only: they stop the main stack for the fresh clone and start it again, and wait for the live crawls.
- **Captions** live in the shots: `shot.caption()` / `shot.say()` in the browser shots, `# caption:` comments in the
  tapes. A browser shot's long wait plays faster (`shot.speedUp`, captioned "SPED UP"); a tape hides it (`Hide`,
  `Wait`, `Show`) and a caption says "SKIPPED". `build` warns about a caption too short to read and fails above 10:00.
- **Never on screen:** passwords are typed into the masked field; `scripts/video/term.sh` gets the tokens off camera;
  the fresh clone's `.env` is copied while the recording is hidden.
- **Output:** `video-out/` (git-ignored): the clips, `phase-1.mp4` to upload, and `build/` (the joined pieces). The
  `.srt` file is committed: upload it with the video where captions can be turned off and on.
