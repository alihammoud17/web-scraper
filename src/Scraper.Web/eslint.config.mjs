import { defineConfig, globalIgnores } from "eslint/config";
import nextVitals from "eslint-config-next/core-web-vitals";
import nextTs from "eslint-config-next/typescript";

export default defineConfig([
  ...nextVitals,
  ...nextTs,
  // schema.d.ts is generated from the API's OpenAPI document (pnpm gen:api); it is checked for drift in CI, not linted.
  globalIgnores([".next/**", "out/**", "build/**", "next-env.d.ts", "coverage/**", "src/lib/api/schema.d.ts"]),
]);
