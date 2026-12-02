import type { components } from "./schema";

/** Short names for the API's DTOs (generated from openapi.json). Types only: safe in client components. */
type Schemas = components["schemas"];
export type HealthResponse = Schemas["HealthResponse"];
export type CrawlSummary = Schemas["CrawlSummary"];
export type CrawlProgress = Schemas["CrawlProgressResponse"];
export type CrawlTaskError = Schemas["CrawlTaskError"];
export type TaskStatusCounts = Schemas["TaskStatusCounts"];
export type SiteSummary = Schemas["SiteSummary"];
export type DeadLetter = Schemas["DeadLetterResponse"];
