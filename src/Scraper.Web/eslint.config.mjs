import { defineConfig, globalIgnores } from "eslint/config";
import nextVitals from "eslint-config-next/core-web-vitals";
import nextTs from "eslint-config-next/typescript";

export default defineConfig([
  ...nextVitals,
  ...nextTs,
  // Raw HTML only where it is sanitized: the search snippet (sanitize-html, <mark> only). Shiki's output is rendered as
  // React elements (hast-util-to-jsx-runtime), so code blocks need no exception.
  { rules: { "react/no-danger": "error" } },
  { files: ["src/components/search/snippet.tsx"], rules: { "react/no-danger": "off" } },
  // schema.d.ts is generated from the API's OpenAPI document (pnpm gen:api); it is checked for drift in CI, not linted.
  globalIgnores([".next/**", "out/**", "build/**", "next-env.d.ts", "coverage/**", "src/lib/api/schema.d.ts"]),
]);
