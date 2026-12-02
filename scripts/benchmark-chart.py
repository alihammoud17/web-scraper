# /// script
# requires-python = ">=3.12"
# dependencies = ["matplotlib==3.11.2"]
# ///
"""Summary and chart for the scaling benchmark (P12).

Usage: uv run scripts/benchmark-chart.py [docs/benchmark]
Without uv: pip install matplotlib==3.11.2, then python3 scripts/benchmark-chart.py [docs/benchmark]

Reads results.csv (one row per crawl, from benchmark-tree.sh) and stats.csv (docker stats, from benchmark-scaling.sh).
Writes summary.csv (per configuration: n, mean, sample SD, min and max of the time and pages/min, speedup and efficiency
against 1 worker, time per page per worker, mean CPU per container group) and scaling.png (time and pages/min against
the worker count, with the ideal linear line and the politeness run).
"""

import csv
import re
import statistics
import sys
from collections import defaultdict
from pathlib import Path

import matplotlib

matplotlib.use("Agg")
import matplotlib.pyplot as plt  # noqa: E402

folder = Path(sys.argv[1] if len(sys.argv) > 1 else "docs/benchmark")
POLITE_CAP = 5 * 60  # testsite: 5 req/s = 300 pages/min

rows = [r for r in csv.DictReader((folder / "results.csv").open()) if r["passed"] == "true"]
groups: dict[tuple[str, int], list[dict]] = defaultdict(list)
for r in rows:
    groups[(r["profile"], int(r["workers"]))].append(r)


def group_of(container: str) -> str:
    """docker stats names look like web-scraper-worker-3; group them by service."""
    match = re.search(r"-(worker|postgres|rabbitmq|redis|testsite|api|web|migrator)-\d+$", container)
    return match.group(1) if match else "other"


# Mean CPU per service group while each configuration ran (summed over a group's containers per sample).
cpu: dict[tuple[str, int], dict[str, list[float]]] = defaultdict(lambda: defaultdict(list))
stats_file = folder / "stats.csv"
if stats_file.exists():
    samples: dict[tuple[str, str], dict[str, float]] = defaultdict(lambda: defaultdict(float))
    for s in csv.DictReader(stats_file.open()):
        phase = s["phase"]
        if not phase.startswith(("bench-", "polite-")):
            continue
        samples[(s["utc"], phase)][group_of(s["container"])] += float(s["cpu_percent"].rstrip("%") or 0)
    for (_, phase), by_group in samples.items():
        kind, workers, _ = phase.split("-")
        key = ("bench" if kind == "bench" else "testsite", int(workers.lstrip("w")))
        for name, value in by_group.items():
            cpu[key][name].append(value)


def describe(values: list[float]) -> tuple[float, float, float, float]:
    return statistics.mean(values), statistics.stdev(values) if len(values) > 1 else 0.0, min(values), max(values)


summary = []
base_time = statistics.mean(float(r["span_s"]) for r in groups[("bench", 1)]) if ("bench", 1) in groups else None
for (profile, workers), items in sorted(groups.items()):
    times = [float(r["span_s"]) for r in items]
    rates = [float(r["pages_per_min"]) for r in items]
    cycles = [float(r["cycle_ms"]) for r in items]
    t_mean, t_sd, t_min, t_max = describe(times)
    r_mean, r_sd, r_min, r_max = describe(rates)
    speedup = base_time / t_mean if base_time and profile == "bench" else None
    load = cpu.get((profile, workers), {})
    summary.append({
        "profile": profile,
        "workers": workers,
        "n": len(items),
        "time_s_mean": f"{t_mean:.2f}", "time_s_sd": f"{t_sd:.2f}", "time_s_min": f"{t_min:.2f}", "time_s_max": f"{t_max:.2f}",
        "pages_per_min_mean": f"{r_mean:.0f}", "pages_per_min_sd": f"{r_sd:.0f}",
        "pages_per_min_min": f"{r_min:.0f}", "pages_per_min_max": f"{r_max:.0f}",
        "speedup": f"{speedup:.2f}" if speedup else "",
        "efficiency": f"{speedup / workers:.2f}" if speedup else "",
        "cycle_ms_mean": f"{statistics.mean(cycles):.1f}",
        **{f"cpu_{name}_mean_pct": f"{statistics.mean(load[name]):.0f}" if load.get(name) else ""
           for name in ("worker", "postgres", "rabbitmq", "redis", "testsite")},
    })

with (folder / "summary.csv").open("w", newline="") as f:
    writer = csv.DictWriter(f, fieldnames=list(summary[0]))
    writer.writeheader()
    writer.writerows(summary)
for line in summary:
    print(line)

# Chart: two panels against the worker count.
bench = [s for s in summary if s["profile"] == "bench"]
polite = [s for s in summary if s["profile"] == "testsite"]
workers = [s["workers"] for s in bench]
plt.rcParams.update({"font.size": 10, "axes.spines.top": False, "axes.spines.right": False})
fig, (left, right) = plt.subplots(1, 2, figsize=(11, 4.4), dpi=150)
blue, grey, orange = "#2a6fdb", "#8a8f98", "#d9822b"

means = [float(s["time_s_mean"]) for s in bench]
left.errorbar(workers, means,
              yerr=[[m - float(s["time_s_min"]) for m, s in zip(means, bench)],
                    [float(s["time_s_max"]) - m for m, s in zip(means, bench)]],
              color=blue, marker="o", capsize=4, label="testsite-bench (mean, min–max)")
if base_time:
    left.plot(workers, [base_time / w for w in workers], color=grey, linestyle="--", label="ideal (1 worker ÷ N)")
for s in polite:
    left.scatter([s["workers"]], [float(s["time_s_mean"])], color=orange, marker="s", zorder=3,
                 label="testsite, 5 req/s (politeness run)")
left.set(title="Time to crawl 585 pages", xlabel="workers", ylabel="seconds", xticks=[1, 2, 4], ylim=(0, None))
left.legend(frameon=False, fontsize=8)

rate_means = [float(s["pages_per_min_mean"]) for s in bench]
right.errorbar(workers, rate_means,
               yerr=[[m - float(s["pages_per_min_min"]) for m, s in zip(rate_means, bench)],
                     [float(s["pages_per_min_max"]) - m for m, s in zip(rate_means, bench)]],
               color=blue, marker="o", capsize=4, label="testsite-bench (mean, min–max)")
if bench:
    right.plot(workers, [rate_means[0] * w for w in workers], color=grey, linestyle="--", label="ideal (1 worker × N)")
for s in polite:
    right.scatter([s["workers"]], [float(s["pages_per_min_mean"])], color=orange, marker="s", zorder=3,
                  label="testsite, 5 req/s (politeness run)")
right.axhline(POLITE_CAP, color=orange, linestyle=":", linewidth=1)
right.annotate("testsite limit: 300 pages/min", (1, POLITE_CAP), textcoords="offset points", xytext=(0, 4),
               color=orange, fontsize=8)
right.set(title="Throughput", xlabel="workers", ylabel="pages per minute", xticks=[1, 2, 4], ylim=(0, None))
right.legend(frameon=False, fontsize=8, loc="upper left", bbox_to_anchor=(0, 0.92))

fig.suptitle("Scaling: 585-page tree, 50 ms simulated latency, timed from the database's fetch timestamps", fontsize=10)
fig.tight_layout()
fig.savefig(folder / "scaling.png")
print(f"wrote {folder / 'summary.csv'} and {folder / 'scaling.png'}")
