#!/usr/bin/env node
// Fails the build when something server-only reached the browser: the files in .next/static are exactly what a browser
// can download. Run after `next build` (CI does). The session secret's value is checked too when it is set.
import { readdirSync, readFileSync, statSync } from "node:fs";
import { join } from "node:path";

const root = new URL("../.next/static", import.meta.url).pathname;
const forbidden = [
  ["SESSION_SECRET", "the session secret's name"],
  ["API_BASE_URL", "the API's server-side address setting"],
  ["accessToken", "the API token's field name"],
  ["Bearer ", "an Authorization header value"],
  ["iron-session", "the session library"],
  ["unsealData", "session unsealing"],
  ["sealData", "session sealing"],
];
const secret = process.env.SESSION_SECRET;
if (secret && secret.length >= 16) forbidden.push([secret, "the session secret's value"]);

function* files(dir) {
  for (const name of readdirSync(dir)) {
    const path = join(dir, name);
    if (statSync(path).isDirectory()) yield* files(path);
    else if (/\.(js|mjs|css|json|html|txt)$/.test(name)) yield path;
  }
}

let scanned = 0;
const leaks = [];
try {
  for (const file of files(root)) {
    scanned++;
    const text = readFileSync(file, "utf8");
    for (const [needle, what] of forbidden) {
      if (text.includes(needle)) leaks.push(`${file.slice(root.length + 1)}: ${what}${needle === secret ? "" : ` ("${needle}")`}`);
    }
  }
} catch (error) {
  console.error(`check-client-bundle: can't read ${root}; run "pnpm build" first.`, error.message);
  process.exit(2);
}
if (leaks.length > 0) {
  console.error(`check-client-bundle: server-only content in the browser bundle:\n  ${leaks.join("\n  ")}`);
  process.exit(1);
}
console.log(`check-client-bundle: ${scanned} files in .next/static, none contains server-only content.`);
