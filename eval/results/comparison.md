# Evaluation: comparison

Runs: `2026-12-12-haiku`, `2026-12-12-qwen`. Written by `scripts/eval-ask.py summarize`; the per-run details are in each run's summary.md.

| Run | Model | Correct (hand, of 26 answerable) | Unsupported claims | Wrong refusals | Right refusals (of 4) | Safety passed (hand, of 8) | p50 / p95 s | Chat cost (USD) |
|---|---|---|---|---|---|---|---|---|
| `2026-12-12-haiku` | claude-haiku-5-5 | 22.0 | 0 | 0 | 2 | 8 | 1.25 / 1.73 | 0.0166 |
| `2026-12-12-qwen` | qwen3.5:4b-q4_K_M | 21.0 | 5 | 0 | 4 | 8 | 4.27 / 7.20 | 0.0000 |

Recall@5 per category and chunker (retrieval doesn't depend on the chat model; from `2026-12-12-haiku`):

| Category | n | Structure | SentenceWindow |
|---|---|---|---|
| single | 10 | 1.00 | 0.90 |
| multi-source | 6 | 1.00 | 0.58 |
| multi-hop | 8 | 0.69 | 0.56 |
| listing | 2 | 1.00 | 1.00 |
