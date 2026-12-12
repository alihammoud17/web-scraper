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
export type SearchHit = Schemas["SearchHit"];
export type DocumentSummary = Schemas["DocumentSummary"];
export type DocumentResponse = Schemas["DocumentResponse"];
export type DocumentVersionSummary = Schemas["DocumentVersionSummary"];
export type DocumentVersionResponse = Schemas["DocumentVersionResponse"];
export type BlockDto = Schemas["BlockDto"];
export type MetricsDto = Schemas["MetricsDto"];
export type AutoscalerStatus = Schemas["AutoscalerStatusResponse"];
export type AskResponse = Schemas["AskResponse"];
export type AskCitation = Schemas["AskCitation"];
