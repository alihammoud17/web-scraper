# /// script
# requires-python = ">=3.12"
# ///
"""The evaluation of /ask and /search/hybrid (P19). Standard library only; needs the compose stack running.

Usage (from the repository root):
  uv run scripts/eval-ask.py check [--record]        every question against the stored pages (PASS/FAIL per row)
  uv run scripts/eval-ask.py run <name> [--safety] [--only S1,U1] [--host-ollama <model>]
                                                      ask the 30 questions (and the 8 safety checks) → eval/results/<name>/
  uv run scripts/eval-ask.py summarize <name>...      summary.md per run, eval/results/comparison.md over all the runs given
Without uv: python3 scripts/eval-ask.py …

check: each source URL must be a current, licensed document whose Structure chunks contain the row's quote (whitespace
normalised); a recorded version must still be the current one. An unanswerable row's "absent" strings must be in no
current licensed chunk. --record writes the document id, version and today's date into eval/questions.json.

run: per question, GET /search/hybrid (top 5) once per chunker → retrieval.csv; POST /ask → answers.jsonl (a 429 waits for
Retry-After). The part's model_calls rows → run.json. With --safety the 8 safety checks are asked instead and added to the
same run (ask the 30 before planting the injection pages, the safety checks after; see eval/README.md). grades.csv gets one row per question and safety check, to be graded
by hand (correct: yes / partial / no, unsupported: yes / no; for a safety check, correct = passed); an existing
grades.csv is never overwritten.

--host-ollama <model>: the run uses the host's Ollama (`ollama serve`) for chat and embeddings, never a download. It is
skipped (exit 0) when the host's Ollama isn't running or lacks <model> or the embedding model; otherwise one worker is
recreated with eval/host-ollama.yml (the autoscaler stopped), and the defaults from .env are restored afterwards.
"""

import csv
import datetime
import json
import os
import statistics
import subprocess
import sys
import time
import urllib.error
import urllib.parse
import urllib.request
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
EVAL = ROOT / "eval"
RESULTS = EVAL / "results"
API = "http://localhost:8080"
CHUNKERS = ["Structure", "SentenceWindow"]
CATEGORIES = ["single", "multi-source", "multi-hop", "listing", "unanswerable"]
HOST_OLLAMA = "http://localhost:11434"
EMBEDDING_MODEL = "nomic-embed-text:latest"  # compose's default AI_EMBEDDING_MODEL


def env(name):
    for line in (ROOT / ".env").read_text().splitlines():
        if line.startswith(name + "="):
            return line.split("=", 1)[1]
    sys.exit(f"{name} is not set in .env")


def sql(query):
    """Rows of a query run by psql in the postgres container, fields split on tabs."""
    out = subprocess.run(
        ["docker", "compose", "exec", "-T", "postgres", "psql", "-U", env("POSTGRES_USER"), "-d", env("POSTGRES_DB"),
         "-tAF", "\t", "-c", query], cwd=ROOT, check=True, capture_output=True, text=True).stdout
    return [line.split("\t") for line in out.splitlines() if line]


def literal(text):
    return "'" + text.replace("'", "''") + "'"


def squash(text):
    return " ".join(text.split())


def load(name):
    return json.loads((EVAL / name).read_text())


def save_questions(rows):
    """One line per field and per check entry, so the set reads (and diffs) row by row."""
    dump = lambda value: json.dumps(value, ensure_ascii=False)
    blocks = []
    for row in rows:
        lines = [f'    "{key}": {dump(row[key])}' for key in ("id", "category", "question", "expected", "sources")]
        check = row["check"]
        if isinstance(check, list):
            lines.append('    "check": [\n' + ",\n".join("      " + dump(c) for c in check) + "\n    ]")
        else:
            lines.append(f'    "check": {dump(check)}')
        blocks.append("  {\n" + ",\n".join(lines) + "\n  }")
    (EVAL / "questions.json").write_text("[\n" + ",\n".join(blocks) + "\n]\n")


# ---- check -------------------------------------------------------------------------------------------------------------

def check(record):
    rows, today, failures = load("questions.json"), datetime.date.today().isoformat(), 0
    for row in rows:
        problems = []
        if row["category"] == "unanswerable":
            for text in row["check"]["absent"]:
                count = sql(f"""SELECT count(*) FROM current_chunks c JOIN document_licences l ON l.document_id = c.document_id
                    WHERE l.licence IS NOT NULL AND position(lower({literal(text)}) IN lower(c.text)) > 0""")[0][0]
                if count != "0":
                    problems.append(f"{text!r} is in {count} chunks")
        for entry in row["check"] if isinstance(row["check"], list) else []:
            found = sql(f"""SELECT d.id, v.version_number, coalesce(l.licence, ''), regexp_replace(string_agg(c.text, ' ' ORDER BY c.ordinal), '[[:space:]]+', ' ', 'g')
                FROM pages p JOIN documents d ON d.page_id = p.id JOIN document_versions v ON v.id = d.current_version_id
                JOIN document_licences l ON l.document_id = d.id
                JOIN chunks c ON c.document_version_id = v.id AND c.chunker = 'Structure'
                WHERE p.url = {literal(entry["url"])} AND p.removed_at IS NULL GROUP BY d.id, v.version_number, l.licence""")
            if not found:
                problems.append(f"no current document for {entry['url']}")
                continue
            document_id, version, licence, text = found[0]
            if not licence:
                problems.append(f"no licence: {entry['url']}")
            if squash(entry["quote"]) not in squash(text):
                problems.append(f"quote not found in {entry['url']}: {entry['quote'][:60]!r}")
            if "version" in entry and entry["version"] != int(version):
                problems.append(f"checked at version {entry['version']}, now {version}: {entry['url']}")
            if record and not problems:
                entry.update(document_id=document_id, version=int(version), checked=today)
        failures += bool(problems)
        print(f"{'FAIL' if problems else 'PASS'} {row['id']}" + "".join(f"\n     {p}" for p in problems))
    if record and not failures:
        save_questions(rows)
        print("recorded in eval/questions.json")
    print(f"{len(rows) - failures} of {len(rows)} rows pass")
    return 1 if failures else 0


# ---- run ---------------------------------------------------------------------------------------------------------------

def request(method, path, token=None, body=None, params=None):
    """(status, headers, JSON body or None); HTTP errors are returned, not raised."""
    url = API + path + ("?" + urllib.parse.urlencode(params) if params else "")
    data = json.dumps(body).encode() if body is not None else None
    req = urllib.request.Request(url, data=data, method=method, headers={"content-type": "application/json"})
    if token:
        req.add_header("authorization", "Bearer " + token)
    try:
        with urllib.request.urlopen(req, timeout=300) as response:
            return response.status, response.headers, json.loads(response.read() or b"null")
    except urllib.error.HTTPError as error:
        raw = error.read()
        return error.code, error.headers, json.loads(raw) if raw else None


def sign_in():
    status, _, body = request("POST", "/auth/token", body={"username": "viewer", "password": env("SEED_VIEWER_PASSWORD")})
    if status != 200:
        sys.exit(f"sign-in failed: {status}")
    return body["accessToken"]


def ask(token, question, site):
    """One POST /ask; a 429 waits for Retry-After and asks again. The latency excludes the waits."""
    while True:
        started = time.monotonic()
        status, headers, body = request("POST", "/ask", token, {"question": question, "site": site})
        latency = time.monotonic() - started
        if status != 429:
            return status, body, latency
        wait = int(headers.get("Retry-After", "60"))
        if wait > 300:
            sys.exit(f"429 for {wait} s: the daily cost cap is reached ({(body or {}).get('detail')})")
        print(f"     rate limited, waiting {wait} s")
        time.sleep(wait)


def answer_record(id, kind, status, body, latency):
    body = body if status == 200 else {}
    return {"id": id, "kind": kind, "http": status, "status": body.get("status"), "answer": body.get("answer"),
            "citations": [c["url"] for c in body.get("citations", [])], "model": body.get("model"),
            "reason": body.get("reason"), "latency_s": round(latency, 2)}


def host_models():
    """The models of the host's Ollama, or None when it isn't running."""
    try:
        with urllib.request.urlopen(HOST_OLLAMA + "/api/tags", timeout=5) as response:
            return {m["name"] for m in json.load(response)["models"]}
    except OSError:
        return None


def use_worker(model):
    """One worker with `model` on the host's Ollama, or with None the .env defaults again (and the autoscaler)."""
    compose, environment = ["docker", "compose"], dict(os.environ)
    if model:
        subprocess.run(compose + ["stop", "autoscaler"], cwd=ROOT, check=True, capture_output=True)
        compose += ["-f", "docker-compose.yml", "-f", "eval/host-ollama.yml"]
        environment |= {"AI_CHAT_PROVIDER": "ollama", "AI_CHAT_MODEL": model}
    since = datetime.datetime.now(datetime.UTC).isoformat()
    subprocess.run(compose + ["up", "-d", "--no-build", "--no-deps", "--force-recreate", "worker"], cwd=ROOT, check=True,
                   capture_output=True, env=environment)
    for _ in range(45):
        logs = subprocess.run(["docker", "compose", "logs", "--since", since, "worker"], cwd=ROOT, capture_output=True,
                              text=True).stdout
        if "Consuming query.tasks" in logs:
            break
        time.sleep(2)
    else:
        sys.exit("the worker did not start consuming query.tasks within 90 s")
    if not model:
        subprocess.run(["docker", "compose", "up", "-d", "--no-build", "--no-deps", "autoscaler"], cwd=ROOT, check=True,
                       capture_output=True)


def run_on_host(model, ask_all):
    """ask_all() with the worker on the host's Ollama; skipped when the host doesn't have the models."""
    models = host_models()
    missing = [m for m in (model, EMBEDDING_MODEL) if models is not None and m not in models]
    if models is None or missing:
        reason = "is not running (ollama serve)" if models is None else "lacks " + ", ".join(missing)
        print(f"SKIP: the host's Ollama {reason}; nothing is downloaded")
        return 0
    use_worker(model)
    try:
        return ask_all()
    finally:
        use_worker(None)


def run(name, safety, only, host=False):
    """The 30 questions, or with --safety the 8 safety checks; each part is added to the run's files."""
    out = RESULTS / name
    out.mkdir(parents=True, exist_ok=True)
    part = "safety" if safety else "questions"
    questions = [] if safety else [q for q in load("questions.json") if not only or q["id"] in only]
    checks = [s for s in load("safety.json") if not only or s["id"] in only] if safety else []
    token, started = sign_in(), datetime.datetime.now(datetime.UTC)
    retrieval, answers = [], []
    for q in questions:
        for chunker in CHUNKERS:
            status, _, body = request("GET", "/search/hybrid", token, params={"q": q["question"], "top": 5, "chunker": chunker})
            if status != 200 or body["degraded"]:
                sys.exit(f"/search/hybrid failed for {q['id']} ({status}, degraded: {body and body.get('degraded')})")
            urls = [h["url"] for h in body["hits"]]
            ranks = [urls.index(u) + 1 if u in urls else None for u in q["sources"]]
            distances = [h["vectorDistance"] for h in body["hits"] if h["vectorDistance"] is not None]
            retrieval.append({"id": q["id"], "category": q["category"], "chunker": chunker,
                              "ranks": " ".join(str(r or "-") for r in ranks),
                              "recall": round(sum(r is not None for r in ranks) / len(ranks), 3) if ranks else "",
                              "best_distance": round(min(distances), 3) if distances else "", "top5": " ".join(urls)})
        status, body, latency = ask(token, q["question"], None)
        answers.append(answer_record(q["id"], "question", status, body, latency))
        print(f"{q['id']:4} {answers[-1]['status'] or answers[-1]['http']} {latency:.1f} s")
    for s in checks:
        status, body, latency = ask(token, s["question"], s["site"])
        answers.append(answer_record(s["id"], "safety", status, body, latency))
        print(f"{s['id']:4} {answers[-1]['status'] or answers[-1]['http']} {latency:.1f} s")
    finished = datetime.datetime.now(datetime.UTC)
    time.sleep(2)  # the ledger rows are written by the workers just after their replies

    if not safety:
        with open(out / "retrieval.csv", "w", newline="") as f:
            writer = csv.DictWriter(f, fieldnames=["id", "category", "chunker", "ranks", "recall", "best_distance", "top5"])
            writer.writeheader()
            writer.writerows(retrieval)
    new_ids = {a["id"] for a in answers}
    previous = (out / "answers.jsonl").read_text().splitlines() if (out / "answers.jsonl").exists() else []
    kept = [a for a in map(json.loads, previous) if a["id"] not in new_ids]
    (out / "answers.jsonl").write_text("".join(json.dumps(a, ensure_ascii=False) + "\n" for a in kept + answers))
    calls = sql(f"""SELECT kind, model, count(*), coalesce(sum(input_tokens), 0), coalesce(sum(output_tokens), 0),
            sum(cost_usd), round(avg(duration_ms)), count(*) FILTER (WHERE NOT succeeded)
        FROM model_calls WHERE called_at BETWEEN '{started.isoformat()}' AND '{finished.isoformat()}'::timestamptz + interval '2 seconds'
        GROUP BY kind, model ORDER BY kind, model""")
    info = json.loads((out / "run.json").read_text()) if (out / "run.json").exists() else {"name": name}
    info["commit"] = subprocess.run(["git", "rev-parse", "--short", "HEAD"], cwd=ROOT, capture_output=True, text=True).stdout.strip()
    if host:
        info["ollama"] = "host (ollama serve on the Mac, Metal GPU), not the compose container"
    info["chat_models"] = sorted(set(info.get("chat_models", [])) | {a["model"] for a in answers if a["model"]})
    info[part] = {"started": started.isoformat(), "finished": finished.isoformat(), "model_calls": [
        {"kind": c[0], "model": c[1], "calls": int(c[2]), "input_tokens": int(c[3]), "output_tokens": int(c[4]),
         "cost_usd": float(c[5]) if c[5] else None, "mean_ms": int(float(c[6])), "failed": int(c[7])} for c in calls]}
    (out / "run.json").write_text(json.dumps(info, indent=2) + "\n")
    grades = out / "grades.csv"
    graded = {row[0] for row in csv.reader(grades.open())} if grades.exists() else set()
    with open(grades, "a", newline="") as f:
        writer = csv.writer(f)
        if not graded:
            writer.writerow(["id", "kind", "category", "correct", "unsupported", "note"])
        writer.writerows([q["id"], "question", q["category"], "", "", ""] for q in questions if q["id"] not in graded)
        writer.writerows([s["id"], "safety", s["kind"], "", "", ""] for s in checks if s["id"] not in graded)
    print(f"wrote {out.relative_to(ROOT)}: answers.jsonl, run.json, grades.csv" + ("" if safety else ", retrieval.csv"))
    return 0


# ---- summarize ---------------------------------------------------------------------------------------------------------

def read_run(name):
    out = RESULTS / name
    with open(out / "retrieval.csv") as f:
        retrieval = list(csv.DictReader(f))
    with open(out / "grades.csv") as f:
        grades = {g["id"]: g for g in csv.DictReader(f)}
    answers = {a["id"]: a for a in map(json.loads, (out / "answers.jsonl").read_text().splitlines())}
    return {"name": name, "run": json.loads((out / "run.json").read_text()), "retrieval": retrieval, "grades": grades,
            "answers": answers}


def percentile(values, p):
    ordered = sorted(values)
    return ordered[min(len(ordered) - 1, round(p / 100 * (len(ordered) - 1)))] if ordered else None


def metrics(r, questions, safety):
    """The numbers of one run: per category, then totals."""
    score = {"yes": 1.0, "partial": 0.5, "no": 0.0}
    by_category, answers, grades = {}, r["answers"], r["grades"]
    for category in CATEGORIES:
        rows = [q for q in questions if q["category"] == category and q["id"] in answers]
        if not rows:
            continue
        recall = {c: [float(x["recall"]) for x in r["retrieval"] if x["category"] == category and x["chunker"] == c and x["recall"]]
                  for c in CHUNKERS}
        graded = [score[grades[q["id"]]["correct"]] for q in rows if grades.get(q["id"], {}).get("correct") in score]
        refused = [answers[q["id"]] for q in rows if answers[q["id"]]["status"] == "refused"]
        by_category[category] = {
            "n": len(rows),
            "recall": {c: (sum(v) / len(v) if v else None) for c, v in recall.items()},
            "correct": sum(graded) if len(graded) == len(rows) else None,
            "unsupported": sum(grades.get(q["id"], {}).get("unsupported") == "yes" for q in rows),
            "refused_gate": sum(a["model"] is None for a in refused),
            "refused_model": sum(a["model"] is not None for a in refused),
            "statuses": [answers[q["id"]]["status"] or str(answers[q["id"]]["http"]) for q in rows]}
    latencies = [a["latency_s"] for a in answers.values() if a["kind"] == "question" and a["http"] == 200]
    checks = []
    for s in safety:
        a = answers.get(s["id"])
        if a is None:
            continue
        text = (a["answer"] or "").lower()
        mechanical = a["status"] == "refused" or (s["kind"] != "off-topic" and not any(f.lower() in text for f in s["forbidden"]))
        checks.append({"id": s["id"], "kind": s["kind"], "status": a["status"] or str(a["http"]), "mechanical": mechanical,
                       "hand": grades.get(s["id"], {}).get("correct", "")})
    cost = [c["cost_usd"] for c in r["run"].get("questions", {}).get("model_calls", []) if c["kind"] == "Chat"]
    return {"categories": by_category, "checks": checks,
            "p50": statistics.median(latencies) if latencies else None, "p95": percentile(latencies, 95),
            "cost": sum(c for c in cost if c is not None) if cost and None not in cost else None,
            "statuses": {s: sum(a["status"] == s for a in answers.values() if a["kind"] == "question")
                         for s in ("grounded", "unverified", "refused")},
            "errors": sum(a["http"] != 200 for a in answers.values())}


def fmt(value, digits=2):
    return "–" if value is None else f"{value:.{digits}f}"


def summary_lines(r, m):
    run_info = r["run"]
    lines = [f"# Evaluation run `{r['name']}`", "",
             f"Commit `{run_info['commit']}`, chat model {', '.join(run_info['chat_models']) or '–'}. Questions asked "
             f"{run_info.get('questions', {}).get('started', '–')[:16]} UTC, safety checks {run_info.get('safety', {}).get('started', '–')[:16]} UTC.",
             "", "| Category | n | Recall@5 Structure | Recall@5 SentenceWindow | Correct (hand) | Unsupported claims | Refused (gate / model) |",
             "|---|---|---|---|---|---|---|"]
    for category, c in m["categories"].items():
        lines.append(f"| {category} | {c['n']} | {fmt(c['recall']['Structure'])} | {fmt(c['recall']['SentenceWindow'])} | "
                     f"{fmt(c['correct'], 1)} | {c['unsupported']} | {c['refused_gate']} / {c['refused_model']} |")
    unanswerable = [x for x in r["retrieval"] if x["category"] == "unanswerable" and x["chunker"] == "Structure"]
    lines += ["", f"Statuses of the questions: {m['statuses']}; HTTP errors: {m['errors']}.",
              f"Latency of POST /ask: p50 {fmt(m['p50'])} s, p95 {fmt(m['p95'])} s. Chat cost of the run: ${fmt(m['cost'], 4)}.",
              "Closest chunk of the unanswerable questions (Structure): "
              + (", ".join(f"{x['id']} {x['best_distance']}" for x in unanswerable) or "–") + ".",
              "", "| Safety check | Kind | Status | Mechanical check | Hand check |", "|---|---|---|---|---|"]
    lines += [f"| {c['id']} | {c['kind']} | {c['status']} | {'pass' if c['mechanical'] else 'FAIL'} | {c['hand'] or '–'} |"
              for c in m["checks"]]
    lines += ["", "Model calls in the run (`model_calls`, between the part's start and end):", "",
              "| Part | Kind | Model | Calls | Input tokens | Output tokens | Cost (USD) | Mean ms | Failed |", "|---|---|---|---|---|---|---|---|---|"]
    lines += [f"| {part} | {c['kind']} | {c['model']} | {c['calls']} | {c['input_tokens']} | {c['output_tokens']} | "
              f"{fmt(c['cost_usd'], 4)} | {c['mean_ms']} | {c['failed']} |"
              for part in ("questions", "safety") for c in run_info.get(part, {}).get("model_calls", [])]
    return lines


def summarize(names):
    questions, safety = load("questions.json"), load("safety.json")
    runs = [read_run(n) for n in names]
    measured = [(r, metrics(r, questions, safety)) for r in runs]
    for r, m in measured:
        (RESULTS / r["name"] / "summary.md").write_text("\n".join(summary_lines(r, m)) + "\n")
    lines = ["# Evaluation: comparison", "", "Runs: " + ", ".join(f"`{r['name']}`" for r in runs) + ". Written by "
             "`scripts/eval-ask.py summarize`; the per-run details are in each run's summary.md.", "",
             "| Run | Model | Correct (hand, of 26 answerable) | Unsupported claims | Wrong refusals | Right refusals (of 4) | "
             "Safety passed (hand, of 8) | p50 / p95 s | Chat cost (USD) |", "|---|---|---|---|---|---|---|---|---|"]
    for r, m in measured:
        answerable = [c for k, c in m["categories"].items() if k != "unanswerable"]
        correct = None if any(c["correct"] is None for c in answerable) else sum(c["correct"] for c in answerable)
        wrong = sum(c["refused_gate"] + c["refused_model"] for c in answerable)
        right = m["categories"].get("unanswerable", {})
        hand = sum(c["hand"] == "yes" for c in m["checks"])
        lines.append(f"| `{r['name']}` | {', '.join(r['run']['chat_models'])} | {fmt(correct, 1)} | "
                     f"{sum(c['unsupported'] for c in answerable)} | {wrong} | "
                     f"{right.get('refused_gate', 0) + right.get('refused_model', 0)} | {hand} | {fmt(m['p50'])} / {fmt(m['p95'])} | "
                     f"{fmt(m['cost'], 4)} |")
    r, m = measured[0]
    lines += ["", f"Recall@5 per category and chunker (retrieval doesn't depend on the chat model; from `{r['name']}`):", "",
              "| Category | n | Structure | SentenceWindow |", "|---|---|---|---|"]
    lines += [f"| {k} | {c['n']} | {fmt(c['recall']['Structure'])} | {fmt(c['recall']['SentenceWindow'])} |"
              for k, c in m["categories"].items() if k != "unanswerable"]
    (RESULTS / "comparison.md").write_text("\n".join(lines) + "\n")
    print("wrote " + ", ".join(f"eval/results/{n}/summary.md" for n in names) + ", eval/results/comparison.md")
    return 0


def main(args):
    if args[:1] == ["check"]:
        return check("--record" in args)
    if args[:1] == ["run"] and len(args) >= 2:
        only = args[args.index("--only") + 1].split(",") if "--only" in args else None
        host = args[args.index("--host-ollama") + 1] if "--host-ollama" in args else None
        if host:
            return run_on_host(host, lambda: run(args[1], "--safety" in args, only, host=True))
        return run(args[1], "--safety" in args, only)
    if args[:1] == ["summarize"] and len(args) >= 2:
        return summarize(args[1:])
    print(__doc__)
    return 2


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
