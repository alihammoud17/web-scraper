import sanitizeHtml from "sanitize-html";

/**
 * Search snippets come from PostgreSQL's ts_headline via the API, which HTML-encodes the text and wraps matches in
 * <mark>. That is already safe today; this allowlist keeps it safe if that ever changes (defence in depth): only <mark>
 * with no attributes survives, every other tag is escaped to visible text, and existing entities are kept as they are.
 */
export function sanitizeSnippet(html: string): string {
  return sanitizeHtml(html, {
    allowedTags: ["mark"],
    allowedAttributes: {},
    disallowedTagsMode: "escape",
    allowedSchemes: [],
  });
}
