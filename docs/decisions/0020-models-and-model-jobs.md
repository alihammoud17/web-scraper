# ADR 0020: Models, and model calls as queued jobs

**Status:** Accepted (2026-12-07, P15a). Refines ADR 0013. Built in P15b.

## Context
Phase 2 (ADR 0019) needs two kinds of model calls:
- **embeddings,** for every chunk when it is indexed, and for the question at query time;
- **a chat model,** that writes an answer from retrieved excerpts.

Model calls are unlike everything else the system does:
- **slow:** hundreds of milliseconds to seconds;
- **paid:** the chat model;
- **rate-limited:** by the provider;
- **liable to fail** for reasons that have nothing to do with our data.

Two existing rules apply:
- **ADR 0013** keeps processing inside the fetch transaction, by rules only.
- **The dependency rule** keeps heavy dependencies out of Domain and Application, and keeps Playwright in the Worker
  only.

## Decision

### Models
| Role | Choice | Alternative | Why |
|---|---|---|---|
| Embeddings | **`nomic-embed-text`** v1.5 on Ollama | `bge-m3` (MIT, 1024 dimensions, 8192 tokens) | Local and free, licensed Apache-2.0, 768 dimensions, made for retrieval. The alternative is larger, and switching to it is a migration (ADR 0021) |
| Chat (answers) | **Claude Haiku 5.5** `claude-haiku-5-5` | Claude Sonnet 5.5 `claude-sonnet-5-5` | It is cheap, and answering from given excerpts with citations doesn't need the larger model |
| Free development fallback | **`llama3.2`** (3B) on Ollama | none | Develop and run the evaluation without a key or cost; never the default in a demo |

**Prices**, checked 2026-12-07 on [the pricing page](https://platform.claude.com/docs/en/about-claude/pricing), in US
dollars per million tokens:

| Model | Input | Output | Cache read | Note |
|---|---|---|---|---|
| Claude Haiku 5.5 | 0.10 | 0.50 | 0.01 | For prompts up to 100,000 tokens. Above that: 0.50 input, 2.50 output |
| Claude Sonnet 5.5 | 2 | 10 | 0.10 | |
| Ollama models | 0 | 0 | none | Run locally |

**Notes on the local models:**
- **Task prefixes:** `nomic-embed-text` expects a task prefix: `search_document:` for chunks, `search_query:` for
  questions (model card).
- **Context window:** Ollama serves it with a 2K-token context window, so chunks stay well below that (P16a).
- **Hardware:** on the development machine Docker runs under Colima, with no GPU, so Ollama runs on the CPU.
  - That is fine for the embedding model, which is small (137M parameters).
  - `llama3.2` is slow there, which is acceptable for a fallback.

### Ports and providers
- **Ports in Application:**
  - **What:** `IChatClient` and `IEmbeddingGenerator<string, Embedding<float>>` from
    `Microsoft.Extensions.AI.Abstractions`.
  - **Why this package is allowed:** it holds only interfaces and types, the one abstractions package Application may
    reference.
  - **Enforcement:** P15b updates `ArchitectureTests.cs` to match.
- **Providers in a new project, `Scraper.Infrastructure.Ai`:**
  - **Claude:** the official Anthropic C# SDK, which supports `IChatClient`.
  - **Ollama:** an Ollama client.
  - **Who references it:** only the Worker, the same rule as `Scraper.Infrastructure.Browser`.
  - **Effect:** the API and the Autoscaler never contain a model client or the API key.

### Every model call runs on a worker as a queued job, query time included
- **Indexing:** embedding jobs on RabbitMQ (P16b), with the existing retries and dead-letter queue (ADR 0012).
- **Query time:** `GET /search/hybrid` (embeds the question) and `POST /ask` (embeds it, then calls the chat model) use
  **RabbitMQ request-reply**.
  - **The round trip:** the API publishes a job with a reply-to queue and a correlation id. A worker runs it and
    publishes the reply. The API waits up to a configured timeout.
  - **On a timeout:** `/ask` answers 504. `/search/hybrid` returns keyword-only results, marked as degraded.
- **Why:**
  - the API key exists in one place only;
  - every call passes the same rate limit and the same ledger;
  - scaling model capacity is the existing worker scaling (ADR 0018).

**This refines ADR 0013:**
- **What stays the same:**
  - Parsing stays inside the fetch transaction: it is fast, free and deterministic.
  - "No AI extraction" still holds: models only embed and answer, and never extract fields.
- **What is new:** model calls never run inside the fetch transaction. A slow or failing provider would hold a
  database transaction open and turn good fetches into retries. Instead, model calls run as their own jobs, after the
  version has committed.

### Cost ledger and cache
- **Ledger:** every model call is a row in **`model_calls`**: time, model, purpose (`embed`, `ask`), input and output
  tokens, cost in dollars (from the prices above), latency and status. The daily cost cap for `/ask` sums this table
  (P18a), and the report's cost figures come from it.
- **Cache:** embeddings are **cached by content hash**, keyed on the model plus the hash of the chunk text. The same
  text is never embedded twice: not across versions, not across re-crawls, not when two documents share it.

## Rejected alternatives
| Decision | Rejected alternative |
|---|---|
| Query-time calls on a worker, by request-reply | **The API calls the models directly:** the key and the provider SDKs would live in the API image. The API's calls would bypass the workers' shared rate limit, and there would be two places that write the ledger. |
| Request-reply with a timeout | **202 Accepted + polling:** a second endpoint, a stored job state and client-side polling, for a call that takes seconds. |
| Model calls as their own jobs | **Embedding inside the fetch transaction (ADR 0013's pipeline):** slow and paid calls inside a database transaction, and a provider outage would turn every fetch into a retry. |
| `Microsoft.Extensions.AI` ports | **Our own `IEmbedder` / `IAnswerer` interfaces:** the same shape, re-invented; the standard interfaces have ready providers for both Ollama and Claude. |
| Embeddings cached by content hash | **Embedding every new version:** a re-crawl that changes one paragraph would re-embed the whole document. |

## Consequences
- **Settings come with P15b** (in `.env.example` and compose): the Ollama URL, the model names, the Anthropic API key
  (Worker only, `${VAR:?missing}`), and the request-reply timeout. The `/ask` limits come with P18a.
- **Ollama joins Docker Compose.** The first start pulls the models.
- **Training:** the providers' terms are checked against compliance gate point 4 (no training) in
  `docs/compliance/sites.md`.
- **The vector store** is ADR 0021.
- *Updated 2026-12-11 (as built in P15b and P16b): the `model_calls` columns are `kind` (`Embed` | `Chat`, the
  "purpose" above), `succeeded` (the "status") and `cache_hit` (a job's cache hits as one free row), next to the time,
  model, tokens, cost and duration. There is no shared rate limit on model calls yet: the `/ask` rate limit comes with
  P18a. Query-time request-reply is built in P17 (only its timeout setting, `ModelJobs__ReplyTimeoutSeconds`, exists).*
- *Updated 2026-12-11 (P17 part 1, as built): the query-time job embeds the question only (`search_query:` prefix, one
  `model_calls` row; questions aren't cached) and replies with the model and the vector; the API runs the searches. The
  job carries its deadline (now + the reply timeout): a worker that takes it later drops it, so a slow queue never
  fills `/dlq` with timeouts. A failed job sends an error reply at once (the API stops waiting) and becomes a `/dlq`
  row of kind `Query`. Queue details in ADR 0012.*
- *Updated 2026-12-11 (P17 part 2, as built): `GET /search/hybrid` uses that job; without a usable reply (a timeout, an
  error reply, the broker down) it answers keyword-only hits with `degraded: true`. Measured on the local stack: about
  0.1 s with a warm model, about 0.1 s degraded when Ollama is down (the error reply comes at once), 30 s degraded with
  no worker (the default timeout).*
- *Updated 2026-12-11 (P18a part 2 of 3, as built): the **ask job** shares `query.tasks` (and `query.dead`) with the embed
  job; the AMQP `type` property tells them apart (`ask`; anything else embeds). A worker runs the whole answer: it embeds
  the question, retrieves with P17's SQL (behind the `IChunkRetriever` port since part 1, so both API and worker use it), drops
  chunks without a licence, refuses without a chat call when the closest chunk is farther than the distance gate (0.33),
  then makes one chat call (no tools, thinking off, `Ask__MaxOutputTokens`) and checks the citations itself. Thinking
  is off because Haiku 5.5 thinks by default and its thinking counts toward the output limit (a forum question used all
  1,000 tokens on thinking and returned no text); without it answers used 150–300 tokens. The reply is the checked
  answer; a failure is an error reply plus a `/dlq` row, as for embed jobs. Measured: about 2.5 s per answer with
  Haiku 5.5, about $0.0005 per answer (about 4,700 input tokens for 6 excerpts).*
- *Updated 2026-12-12 (P19, measured): the evaluation's local alternative is `qwen3.5:4b-q4_K_M` on Ollama (the host's,
  `eval/host-ollama.yml`), not `llama3.2`. On the 30 questions it matched Haiku 5.5 on correctness (21 against 22 of 26)
  and on the 8 safety checks, but 5 of its answers had an unsupported claim (Haiku none) and it took 4.3 s per answer
  (p50, on the Mac's GPU) against 1.25 s. Haiku stays the answers' model; `llama3.2` stays the development fallback.*
