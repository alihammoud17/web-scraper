# P15b: pgvector and model plumbing

- **Date:** 2026-12-07
- **Milestone:** M7 RAG core
- **Branch:** `p15b-pgvector-model-plumbing` (from `main` at `b968e1f`), then `p15b-model-clients` (from it): two PRs,
  split during implementation (see Changes); planned as one PR of ~1,100 changed lines (generated migration files not
  counted)
- **Goal:** Put in place what every later Phase 2 plan needs: pgvector in PostgreSQL, a worker-only
  `Scraper.Infrastructure.Ai` project with the chat and embedding clients, Ollama in Compose, and the `model_calls`
  cost ledger, which records every call. No chunks, no jobs and no endpoints yet (P16a–P18a).
- **Status:** done (PR #20 part 1; part 2 in PR #21, which merged into part 1's branch, then PR #22 to `main`; merged 2026-12-09)
- **Approval:** approved in plan mode (2026-12-07)
- **ADRs:** 0020 (models, model jobs, ledger), 0021 (pgvector)

## Context
ADR 0020 picks the models, the `Microsoft.Extensions.AI` ports and a ledger. ADR 0021 picks pgvector. Neither exists
in code yet. ai-labs (read-only reference) already has working factories (`ChatClientFactory`,
`EmbeddingGeneratorFactory`) and `ModelPrices`; P15b takes their *shape* for Anthropic and Ollama only (no Bedrock,
emulator or Polly classifier).

**Step 0 (close out P15a) is already done**, in commit `b968e1f`:
- the plan's status says done (PR #19);
- the index shows ✅ (PR #19);
- the CHANGELOG has the `[P15a · M7]` heading;
- `CLAUDE.md` ticks P15a.

Only a check during implementation, no edits.

## Steps

- [x] **1. pgvector**
  - Change `postgres:17-alpine` to `pgvector/pgvector:pg17` in `docker-compose.yml` and in `.github/workflows/ci.yml`
    (the services block). The healthcheck, the volume path and the port stay the same.
  - **Migration `AddModelCallsAndPgvector`:**
    - `modelBuilder.HasPostgresExtension("vector")` in `ScraperDbContext`, so the migration runs
      `CREATE EXTENSION IF NOT EXISTS vector`;
    - the `model_calls` table (step 4) in the same migration.
    - No vector column yet (P16b adds it, together with the `Pgvector.EntityFrameworkCore` package).
  - **The dev database is empty.** The alpine (musl) data directory isn't reused by the Debian-based image: run
    `docker compose down -v` once. This goes in the plan's Changes, the CHANGELOG (Database) and the manual-testing
    step. Note: `-v` also deletes the new `ollama` volume, so the next start pulls the model again.
  - `docs/benchmark/environment.txt` records P12's environment as it was, so it isn't changed.
- [x] **2. `src/Scraper.Infrastructure.Ai`** (new project, added to `Scraper.slnx`; referenced by the Worker only;
  the Worker's Dockerfile gets its two COPY lines)
  - **Packages:** `Anthropic` and `OllamaSharp`, at the versions ai-labs builds with (12.58.0, 5.5.0), raised to the
    latest patch when implementing, in `Directory.Packages.props` under a new `AI` label. The project references
    Application.
  - **`AiOptions`** (bound from `Ai:*`):
    - `Chat { Provider, Model }`
    - `Embedding { Model, Dimensions }`
    - `Ollama { Url }`
    - `Anthropic { ApiKey }`
  - **`AiOptionsValidator : IValidateOptions<AiOptions>`**, registered with `ValidateOnStart`. Each error names the
    environment variable:
    - `Ai__Chat__Provider` must be `anthropic` or `ollama`;
    - `Ai__Chat__Model` and `Ai__Embedding__Model` must not be empty;
    - `Ai__Embedding__Dimensions` must be > 0;
    - `Ai__Ollama__Url` must be an absolute http(s) URL;
    - `Ai__Anthropic__ApiKey` must not be empty when the provider is `anthropic`.
    - Embeddings are always Ollama (Anthropic has no embeddings API), so there is no embedding provider setting.
  - **`AddModels(this IServiceCollection, IConfiguration)`:**
    - **Chat:** `IChatClient` = `new AnthropicClient { ApiKey }.AsIChatClient(model)` or
      `new OllamaApiClient(url, model)`, wrapped in the ledger decorator (step 4).
    - **Embeddings:** `IEmbeddingGenerator<string, Embedding<float>>` = `new OllamaApiClient(url, model)`, wrapped the
      same way.
    - **Startup log line:** a hosted `ModelsStartupLog` writes one line at start, for example
      `Models: chat anthropic/claude-haiku-5-5; embeddings ollama/nomic-embed-text (768) at http://ollama:11434`. It
      never contains the key.
  - **Worker `Program.cs`:** one line, `builder.Services.AddModels(builder.Configuration);`. Nothing calls a model yet;
    the jobs come with P16b and P17.
- [x] **3. Ollama in Compose**
  - **`ollama` service:**
    - `ollama/ollama:<pinned current tag>`;
    - a volume `ollama:/root/.ollama`;
    - host port `11435:11434`, to avoid a host Ollama on 11434 (the same style as 5434/6381/5673; used by the smoke
      test and the manual check);
    - healthcheck `ollama list`.
  - **`ollama-pull` one-shot service**, the same image, like the migrator:
    - `OLLAMA_HOST=ollama:11434`;
    - runs `ollama pull ${AI_EMBEDDING_MODEL}`, then `ollama pull ${AI_CHAT_MODEL}` only when
      `AI_CHAT_PROVIDER=ollama`;
    - depends on `ollama` being healthy;
    - a no-op once the volume has the models.
  - **Worker:** `depends_on: ollama: service_healthy`, but not on the pull. Startup never calls a model, and the CI
    e2e job shouldn't wait for a download it doesn't use.
  - **Memory (README Quick start and the manual-testing step):** Ollama runs on the CPU under Colima, with no GPU.
    - `nomic-embed-text` (137M parameters, ~0.3 GB) needs about +1 GB.
    - `llama3.2` (3B, ~2 GB) needs about +4 GB, so use an 8 GB VM when it's chosen:
      `colima stop && colima start --cpu 4 --memory 8`.
- [x] **4. Ledger: `model_calls`, decorator, prices**
  - **Domain `ModelCall`** (a record):
    - `Id` (uuid v7, made by the decorator);
    - `CalledAt`;
    - `Kind` (`embed` | `chat`; this is ADR 0020's "purpose": `ask` is a chat call);
    - `Model`;
    - `InputTokens?`, `OutputTokens?`;
    - `CostUsd?` (`numeric(12,8)`);
    - `DurationMs`;
    - `CacheHit` (false in P15b; P16b's cache writes the hits);
    - `Succeeded` (ADR 0020's status).
  - **EF configuration:** `ModelCallConfiguration`, snake_case, no foreign keys.
  - **Application `Ai/`:**
    - **`IModelCallLedger.RecordAsync(ModelCall, ct)`;**
    - **`ModelPrices.Cost(model, input?, output?)`**, after ai-labs:
      - the entries are `claude-haiku-5-5` (0.10/0.50), `claude-sonnet-5-5` (2/10), `nomic-embed-text` and
        `llama3.2` (0/0), with the ADR 0020 check date in a comment;
      - **an unknown model gives `null`,** so a missing price never shows up as $0;
      - free models give 0 even when the token counts are missing;
      - Haiku's >100K-token tier is ignored: prompts stay far below it, and a comment says so;
    - **`LedgerChatClient : DelegatingChatClient`** and **`LedgerEmbeddingGenerator : DelegatingEmbeddingGenerator`**
      (both in `Microsoft.Extensions.AI.Abstractions`, which Application now references):
      - **What they do:** time the call, read `Usage`, price it, record one row, and return the result;
      - **On failure:** record a row with `Succeeded=false` and rethrow.
      - **Streaming:** `GetStreamingResponseAsync` throws `NotSupportedException`. `/ask` is request-reply, so there is
        no unrecorded path.
      - **They live in Application,** not Infrastructure.Ai, because they are provider-free and use only the
        abstractions: they can be unit-tested with a fake inner client.
  - **Infrastructure `PostgresModelCallLedger`:**
    - `INSERT … ON CONFLICT (id) DO NOTHING` (ADR 0010; the id is made per call, so a repeated write adds one row);
    - its own short write, outside any job transaction: a paid call stays in the ledger even if the job rolls back;
    - registered in `AddInfrastructure` (the API reads the table for the daily cap in P18a).
- [x] **5. Settings**
  - **`.env.example`**, with comments:
    - `AI_CHAT_PROVIDER=anthropic`, `AI_CHAT_MODEL=claude-haiku-5-5`;
    - `AI_EMBEDDING_MODEL=nomic-embed-text`, `AI_EMBEDDING_DIMENSIONS=768`;
    - `ANTHROPIC_API_KEY=change-me`;
    - `MODEL_REPLY_TIMEOUT_SECONDS=30`.
  - **Compose, worker:**
    - `Ai__Chat__Provider`, `Ai__Chat__Model`, `Ai__Embedding__Model`, `Ai__Embedding__Dimensions`, with defaults;
    - `Ai__Ollama__Url: http://ollama:11434`;
    - `Ai__Anthropic__ApiKey: ${ANTHROPIC_API_KEY:?missing}`. That is the secrets rule; someone on the `ollama`
      fallback leaves the placeholder.
  - **Compose, API:** `ModelJobs__ReplyTimeoutSeconds: ${MODEL_REPLY_TIMEOUT_SECONDS:-30}`. The API is the side that
    waits for replies. A small `ModelJobOptions` (in Application, > 0, `ValidateOnStart`) is bound now, so a bad value
    fails at startup. P17 and P18a use it.
  - **The key reaches the worker only:** not the API, the migrator or the autoscaler.
  - **`CLAUDE.md`'s "Current settings" line** gets the new names.
- [x] **6. Tests**
  - **`ArchitectureTests.cs`:**
    - `Anthropic` and `OllamaSharp` are added to the forbidden namespaces for Domain and Application.
    - A new test: Application's referenced assemblies hold no `Microsoft.Extensions.AI` (the full package),
      `Anthropic` or `OllamaSharp`; only the abstractions.
    - A new test: Domain references no `Microsoft.Extensions.AI*`.
    - A new test: the Worker references `Scraper.Infrastructure.Ai`, and the Api, Autoscaler, Infrastructure and
      Infrastructure.Browser assemblies don't (the same assembly-reference check as the autoscaler test).
  - **Application.Tests:**
    - `ModelPricesTests`: Haiku's price, a free model with no tokens gives 0, an unknown model gives null;
    - `LedgerChatClientTests` / `LedgerEmbeddingGeneratorTests`, with a fake inner client and an in-memory ledger:
      a success row (tokens, cost, kind, model, duration ≥ 0), a failure row and the exception rethrown, and
      streaming refused.
  - **New `tests/Scraper.Infrastructure.Ai.Tests`:**
    - **`AiOptionsValidatorTests`:** a theory, one bad value each, asserting that the message names the variable.
      The anthropic key is required only for anthropic.
    - **`AddModelsTests`:** valid settings resolve both clients, wrapped in the ledger decorators.
    - **`[OllamaFact]` (`SCRAPER_TEST_OLLAMA=1`, Ollama at `http://localhost:11435`):** embeds one string and gets 768
      floats; the fake ledger records one `embed` row with cost 0.
    - **`[AnthropicFact]` (`SCRAPER_TEST_ANTHROPIC=1`, with the key from `ANTHROPIC_API_KEY`):** one tiny Haiku call,
      `MaxOutputTokens=16` (under $0.0001). It asserts a non-empty answer and a ledger row with cost > 0.
    - Both are skipped otherwise, like `BrowserFactAttribute`, and not run in CI (no key, no model download).
  - **Infrastructure.Tests (`[PostgresFact]`):**
    - the `vector` extension is installed after migrating;
    - `PostgresModelCallLedger` writes a row, a second write with the same id is a no-op, and a null cost is stored as
      null.
- [x] **7. Docs**
  - **README:**
    - **Architecture**, "Current as of **P15b**":
      - an `ollama` node (CPU, `nomic-embed-text`) and an external "Claude API" node, joined to the worker by dashed
        lines labelled "models (jobs from P16b)";
      - PostgreSQL's label gets `model_calls · pgvector`;
      - the projects diagram gets `Scraper.Infrastructure.Ai`, with Worker → Ai → Application.
    - **Services table:** Ollama on `:11435`.
    - **Tests table:** `SCRAPER_TEST_OLLAMA`, `SCRAPER_TEST_ANTHROPIC`.
    - **Quick start:** the Colima memory note.
  - **`docs/manual-testing.md`:**
    - a "current as of P15b" line;
    - `model_calls` in the step 2 ER diagram (standalone);
    - **new step 17 "Models and the cost ledger"**, added to the step index:
      1. `docker compose down -v && docker compose up -d --build`;
      2. `docker compose logs ollama-pull` shows the pull, and `curl -s localhost:11435/api/tags` lists
         `nomic-embed-text`;
      3. `docker compose logs worker | grep Models:` shows the one line, without the key;
      4. psql: `\dx vector` and `\d model_calls`;
      5. a bad setting: `docker compose run --rm -e Ai__Chat__Provider=openai worker` exits and names
         `Ai__Chat__Provider`;
      6. the opt-in smoke tests: `SCRAPER_TEST_OLLAMA=1 dotnet test --filter Smoke`.
  - **`CLAUDE.md`:** the layout gets `Scraper.Infrastructure.Ai`, the dependency rule gets "only the Worker references
    `Scraper.Infrastructure.Ai`", and the settings list and test variables get the new names.
  - **`docs/CHANGELOG.md`, under Unreleased:** Added (the Ai project, the ledger, Ollama, tests, the plan), Database
    (the vector extension, `model_calls`, `down -v`), Configuration (the settings, the images).
  - **`docs/plans/README.md`:** P15b 🔄, then ✅.

## Size check (estimate, changed lines)
| Part | Lines |
|---|---|
| Infrastructure.Ai (csproj, options, validator, `AddModels`, startup log) | ~170 |
| Application (port, prices, two decorators, `ModelJobOptions`) + Domain record | ~170 |
| Infrastructure (EF configuration, ledger, registration) | ~70 |
| Compose, CI, `.env.example`, packages, Dockerfile, slnx, Worker | ~90 |
| Tests (architecture, Application, Ai.Tests, Infrastructure) | ~350 |
| Docs (README, manual testing, CLAUDE.md, CHANGELOG, index) | ~150 |
| This plan file | ~170 |
| **Total** | **~1,170** (migration Designer/snapshot not counted) |

That is within ~1,000 ± 200. **If it runs over 1,200 during implementation,** I'll stop and split it:
- **P15b1:** pgvector, `model_calls`, prices, decorators, ledger;
- **P15b2:** the Ai project, Ollama in Compose, settings, smoke tests.

## Tests
Taken from steps 6 and the verification below.
- **Unit (Application.Tests, `dotnet test`):**
  - `ArchitectureTests`: no `Anthropic` / `OllamaSharp` in Domain or Application; Application references only
    `Microsoft.Extensions.AI.Abstractions`; Domain references no `Microsoft.Extensions.AI*`; only the Worker references
    `Scraper.Infrastructure.Ai` (not the Api, Autoscaler, Infrastructure or Infrastructure.Browser).
  - `ModelPricesTests`: Haiku's price; a free model with no tokens gives 0; an unknown model gives null.
  - `LedgerChatClientTests` / `LedgerEmbeddingGeneratorTests` (fake inner client, in-memory ledger): a success row, a
    failure row with the exception rethrown, streaming refused.
- **Unit (new Infrastructure.Ai.Tests, `dotnet test`):**
  - `AiOptionsValidatorTests`: one bad value per case; the message names the variable; the Anthropic key is required
    only for `anthropic`.
  - `AddModelsTests`: valid settings resolve both clients, wrapped in the ledger decorators.
- **Integration (`[PostgresFact]`, `SCRAPER_TEST_POSTGRES`, pgvector image):** the `vector` extension exists after
  migrating; `PostgresModelCallLedger` writes a row, the same id twice is a no-op, a null cost stays null.
- **Opt-in smoke (not in CI):**
  - `[OllamaFact]`, `SCRAPER_TEST_OLLAMA=1` (Ollama at `http://localhost:11435`): one embedding of 768 floats and one
    `embed` ledger row with cost 0.
  - `[AnthropicFact]`, `SCRAPER_TEST_ANTHROPIC=1` (key from `ANTHROPIC_API_KEY`): one Haiku call with
    `MaxOutputTokens=16`, a non-empty answer and a ledger row with cost > 0; run once only after asking the user.
- **Manual / end to end:** manual-testing step 17 after `docker compose down -v && docker compose up -d --build`;
  steps 7 and 12 still pass; `docker compose config --quiet`; CI green.

## Verification
- `dotnet build`, `dotnet format --verify-no-changes`, `dotnet test` with
  `SCRAPER_TEST_POSTGRES`/`REDIS`/`RABBITMQ` against the new pgvector image (the extension test and the ledger test
  run).
- `SCRAPER_TEST_OLLAMA=1` smoke test against the compose Ollama. `SCRAPER_TEST_ANTHROPIC=1` runs once only if a key
  is available, and I'll ask before spending.
- `docker compose down -v && docker compose up -d --build`, then manual-testing step 17 end to end. Steps 7 and 12
  still pass (crawl, API), so the image switch broke nothing.
- `docker compose config --quiet` with `.env.example`; CI is green (the e2e job starts Ollama but doesn't wait for
  the pull).
- `git diff --stat main`, minus generated files, is under ~1,200 lines. The Mermaid diagrams render on GitHub.

## Decisions & trade-offs
- **The decorators live in Application:** they are provider-free and use only the abstractions, so they can be
  unit-tested without a provider. Infrastructure.Ai only builds clients.
- **Ledger rows are written outside job transactions,** with `ON CONFLICT (id) DO NOTHING`. A paid call is never lost
  to a rollback, and a repeated write adds no duplicate.
- **Unknown price → `null`,** never $0. Free (Ollama) models → 0.
- **Streaming is refused** in the chat decorator instead of being recorded. Nothing streams (request-reply), and
  there is no unrecorded path.
- **The worker doesn't wait for the model pull:** startup makes no model call, and CI isn't slowed down.
- **`ANTHROPIC_API_KEY` uses `:?missing`** (the secrets rule). Ollama-only users keep the placeholder.
- **The reply timeout is bound and validated in the API now,** as the prompt asks, but it is used only from P17.

## Alternatives considered
- **Decorators in `Scraper.Infrastructure.Ai`:** they would need a provider project to test; in Application they need
  only the abstractions.
- **Ledger rows inside the job's transaction:** a rollback would erase a call that was already paid for.
- **Recording streaming calls:** more code for a path nothing uses (`/ask` is request-reply).
- **The worker waiting for `ollama-pull`:** slows every first start and the CI e2e job, for no call made at startup.
- **`${ANTHROPIC_API_KEY:-}` with a startup check only:** breaks the repo's secrets rule (`:?missing`).

## Out of scope
Chunks, the vector column, the embedding cache, model jobs and request-reply, `/search/hybrid`, `/ask`, the rate
limit and cost cap (P16a–P18a), retries or a resilience pipeline for providers (P16b decides on the job's retries),
and the live re-crawl (P15c).

## Changes
- **2026-12-08: Split into two PRs (part 1: pgvector and the ledger).**
  - **Why:** the whole plan, implemented and verified, measured ~1,430 changed lines without the generated migration
    files (the plan file alone is 267). That is over the ~1,000 ± 200 limit, so it is split as this plan's size check
    proposed, with the user's approval.
    - **PR 1** (`p15b-pgvector-model-plumbing`): steps 1 and 4, their tests, and the docs for them.
    - **PR 2** (`p15b-model-clients`, branched from PR 1): steps 2, 3 and 5, the remaining tests (settings, `AddModels`,
      smoke tests, the worker-only rule) and the rest of the docs.
  - **Step 0 checked:** P15a was already closed out in `b968e1f`.
  - **Done differently from the plan, or added:**
    - **`ModelCall.Kind`** is an enum stored by name (`Embed` / `Chat`), like the task statuses. The token counts are
      `bigint`, because `Microsoft.Extensions.AI`'s `UsageDetails` uses `long`.
    - **`PostgresModelCallLedger` is a singleton** that opens its own scope and `DbContext` per row. That gives the row
      its own transaction (never a job's) and lets the singleton model clients hold it.
    - **Embeddings record 0 output tokens,** because they have none, so a paid embedding model could still be priced.
    - **`ModelPrices` is keyed by the configured model name.** Ollama reports `nomic-embed-text:latest`, but the
      ledger stores the configured name, so the price lookup matches.
    - **The Ollama image (0.40.21) is pinned** in PR 2.
    - **Packages:** `Microsoft.Extensions.AI.Abstractions` 10.11.1 (the latest 10.x; 11.x targets .NET 11) and, in
      PR 2, `Anthropic` 12.58.0 (ai-labs' version; 13.x is a new major) and `OllamaSharp` 5.5.2.
  - **Environment:**
    - The Colima disk was full (102 GB of images), so `docker compose up --build` failed. With the user's approval,
      `docker image prune -f` removed 186 dangling images (22.5 GB).
    - The local `.env` (git-ignored) got the new model lines, with `ANTHROPIC_API_KEY=change-me`. Without them,
      compose stops on `:?missing`.
  - **Verified (on the full implementation, before the split):**
    - `docker compose down -v && docker compose up -d --build`: `\dx vector` shows 0.8.7, and `\d model_calls` has
      the planned columns.
    - All .NET suites pass with `SCRAPER_TEST_POSTGRES`/`REDIS`/`RABBITMQ`, including the ledger and extension tests.
      `dotnet format --verify-no-changes` is clean.
    - A TestSite crawl through `POST /crawls` completes: 4 tasks, depths 0–3, all succeeded on the first attempt, so
      the image switch broke nothing.
    - PR 1 alone builds and passes its tests again after the split.
- **2026-12-08: Part 2: the model clients, Ollama and the settings.**
  - **What it adds:** steps 2, 3 and 5 as planned, plus step 6's remaining tests (settings validation, `AddModels`,
    the worker-only architecture rule, the two smoke tests). Step 7's docs are updated for the models: the README
    diagrams, the Services and Tests tables and the Quick start memory note; manual-testing step 17, now "Models and
    the cost ledger"; and `CLAUDE.md`.
  - **Done differently from the plan, or added:**
    - **Test packages:** `tests/Scraper.Infrastructure.Ai.Tests` references `Microsoft.Extensions.Hosting`, to build
      `AddModels` with a real `ServiceCollection`, in-memory configuration and logging.
    - **The Application test project** now also references Api and Worker, only so the worker-only rule can load
      their assemblies.
    - **Two more packages** in the AI project, `Microsoft.Extensions.Hosting.Abstractions` and
      `Microsoft.Extensions.Options.ConfigurationExtensions` (10.0.15): the startup log line is a hosted service, and
      the settings are bound with `ValidateOnStart`.
    - **The Ollama image is pinned** to `ollama/ollama:0.40.21`, the latest release on 2026-12-07.
  - **Found, not changed:** after any unhandled startup exception, the worker container stays up instead of exiting.
    It happens with a new bad `Ai__*` setting and also with the existing empty `ConnectionStrings__Redis`, so it was
    there before P15b (probably .NET running as PID 1). The message is printed correctly. Manual-testing step 17 says
    to press Ctrl+C.
  - **Not run:** the `SCRAPER_TEST_ANTHROPIC=1` smoke test. No API key was available (`.env` has the placeholder),
    and it is a paid call.
  - **Verified (on the full implementation):**
    - The first start pulled `nomic-embed-text` (`ollama-pull` exited 0; `/api/tags` lists `nomic-embed-text:latest`).
    - Both workers log `Models: chat anthropic/claude-haiku-5-5; embeddings ollama/nomic-embed-text (768) at
      http://ollama:11434`, and the key appears in no log.
    - `docker compose run --rm --no-deps -e Ai__Chat__Provider=openai worker` prints
      `Ai__Chat__Provider must be "anthropic" or "ollama", but is "openai".`
    - `SCRAPER_TEST_OLLAMA=1`: the Ollama smoke test passes (768 floats, one free `Embed` row).
    - `docker compose config --quiet` passes with `.env.example`.
    - All suites and `dotnet format` pass again on this branch.
- **2026-12-09: Closed out.**
  - **Part 1** merged as PR #20.
  - **Part 2:** PR #21 merged into its base, part 1's branch, after #20 had been squash-merged, so it never reached
    `main`. It was cherry-picked onto `main` unchanged and merged as PR #22.
  - **A CI flake on PR #22:** `RabbitMqConsumerTests.A_graceful_stop_finishes_and_acks_the_in_flight_message` failed
    once, then passed on a re-run. It had failed on `main` once before (2026-12-04). The cause is a race in
    `RabbitMqConsumer`: the in-flight task is recorded only after the handler starts. That is a separate fix, not
    part of P15b.
  - **Docs:** the plan index says ✅ done, `CLAUDE.md` ticks P15b, `docs/STATUS.md` lists the work, and the CHANGELOG
    entries moved under `[P15b · M7]`. The three branches were deleted.
