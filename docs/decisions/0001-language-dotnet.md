# ADR 0001: C# / .NET 10 as the language and platform

**Status:** Accepted

## Context
The scraper has an API, distributed workers and a dashboard. The graded parts are the crawling
mechanics themselves: politeness and rate limiting, deduplication, retries and distribution.

## Decision
Use C# 14 on .NET 10 (the current LTS) for every component: an ASP.NET Core minimal API, a Worker
Service and a Blazor dashboard.

## Rejected alternatives
**Node.js (TypeScript).** The instructor suggested Node.js but allowed other languages. I chose .NET for two reasons:
- **I know it well.** This is an individual project that I must fully understand and defend; a less familiar stack adds risk.
- **It fits the design.** One platform covers hosted workers with graceful shutdown, JWT auth, OpenAPI, configuration and EF Core migrations. Node would need several separate libraries for these.

Node's strengths (native Playwright, a larger scraping ecosystem) are real but not decisive here. Speed wasn't a factor either, because the per-site rate limit sets the crawl pace, not the runtime.

**Python + Scrapy.** Its built-in throttling, deduplication and retries would hide exactly the parts that are graded.

## Consequences
- One typed language and one toolchain across API, worker and UI. DTOs are shared through `Scraper.Contracts`.
- Throttling, the seen set and retries must be written by hand. That's intended, and it's more code.
- Smaller scraping ecosystem than Python. AngleSharp (parsing) and Playwright (rendering) cover what we need.

## Notes
- **2026-12-02 (P11):** "one language across the stack" now means one *backend* language. The web UI is TypeScript
  (Next.js) by choice, see [ADR 0017](0017-ui-nextjs.md).
