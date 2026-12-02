import { writeFileSync } from "node:fs";
import { API, STATE_FILE, TESTSITE, repoEnv, type E2eState } from "./env";

/**
 * Builds the tests' data through the API and TestSite (never live sites):
 * - a versioned page: crawled, changed, crawled again incrementally → a document with versions 1 and 2, findable by a
 *   unique word that only version 2 contains;
 * - a page whose text contains "<script>…</script>" and another unique word (the snippet must show it as text);
 * - a page posted as HTML with a table and a Jenkinsfile code block;
 * - a page that is crawled, then deleted and crawled again → a removed document;
 * - 21 pages sharing one word, crawled together → two pages of search results (20 per page).
 */
export default async function globalSetup() {
  const env = repoEnv();
  const token = (await post(`${API}/auth/token`, { username: "admin", password: env.SEED_ADMIN_PASSWORD }) as { accessToken: string }).accessToken;
  const run = Date.now().toString(36);
  const word = `zephyr${run}`;
  const scriptWord = `quokka${run}`;

  await editable(`e2e-v-${run}`, "The first version of the page.");
  await crawl(token, `e2e-v-${run}`, "Full");
  await editable(`e2e-v-${run}`, `The second version mentions ${word} for the end-to-end tests.`);
  await crawl(token, `e2e-v-${run}`, "Incremental");

  await editable(`e2e-s-${run}`, `Someone pasted <script>alert("e2e")</script> next to ${scriptWord}.`);
  await crawl(token, `e2e-s-${run}`, "Full");

  await editable(
    `e2e-r-${run}`,
    `<h2>Options</h2><table><caption>Pipeline options</caption><thead><tr><th>Option</th><th>Default</th></tr></thead>` +
      `<tbody><tr><td>timeout</td><td>none</td></tr><tr><td>retry</td><td>0</td></tr></tbody></table>` +
      `<pre><code class="language-groovy">pipeline {\n  agent any\n  stages {\n    stage('Build') { steps { sh 'mvn -B verify' } }\n  }\n}</code></pre>`,
    "text/html",
  );
  await crawl(token, `e2e-r-${run}`, "Full");

  await editable(`e2e-gone-${run}`, "A page that will be removed.");
  await crawl(token, `e2e-gone-${run}`, "Full");
  await fetch(`${TESTSITE}/editable/e2e-gone-${run}`, { method: "DELETE" });
  await crawl(token, `e2e-gone-${run}`, "Incremental");

  const pagerWord = `wombat${run}`;
  const pagerKeys = Array.from({ length: 21 }, (_, i) => `e2e-p-${run}-${i}`);
  for (const key of pagerKeys) await editable(key, `Page ${key} shares ${pagerWord}.`);
  await crawl(token, pagerKeys, "Full");

  const docs = (await get(token, `/documents?site=testsite-versions&pageSize=100`) as { items: { id: string; url: string }[] }).items;
  const idOf = (key: string) => {
    const doc = docs.find((d) => d.url.endsWith(`/editable/${key}`));
    if (!doc) throw new Error(`e2e setup: no document for ${key}`);
    return doc.id;
  };
  const state: E2eState = {
    word,
    scriptWord,
    pagerWord,
    versionedDocId: idOf(`e2e-v-${run}`),
    richDocId: idOf(`e2e-r-${run}`),
    removedDocId: idOf(`e2e-gone-${run}`),
  };
  writeFileSync(STATE_FILE, JSON.stringify(state, null, 2));
}

async function editable(key: string, body: string, type = "text/plain") {
  const r = await fetch(`${TESTSITE}/editable/${key}`, { method: "POST", body, headers: { "content-type": type } });
  if (!r.ok) throw new Error(`e2e setup: TestSite answered ${r.status}`);
}

async function crawl(token: string, keys: string | string[], mode: "Full" | "Incremental") {
  const seeds = [keys].flat().map((key) => `http://testsite-versions:8080/editable/${key}`);
  const { jobId } = await post(`${API}/crawls`, { siteId: "testsite-versions", mode, seeds }, token) as { jobId: string };
  for (let i = 0; i < 60; i++) {
    const { status } = await get(token, `/crawls/${jobId}`) as { status: string };
    if (status === "Completed") return;
    await new Promise((r) => setTimeout(r, 1000));
  }
  throw new Error(`e2e setup: crawl ${jobId} didn't complete (are the workers running?)`);
}

async function post(url: string, body: unknown, token?: string): Promise<unknown> {
  const r = await fetch(url, { method: "POST", body: JSON.stringify(body), headers: { "content-type": "application/json", ...(token ? { authorization: `Bearer ${token}` } : {}) } });
  if (!r.ok) throw new Error(`e2e setup: POST ${url} → ${r.status}`);
  return r.json();
}

async function get(token: string, path: string): Promise<unknown> {
  const r = await fetch(`${API}${path}`, { headers: { authorization: `Bearer ${token}` } });
  if (!r.ok) throw new Error(`e2e setup: GET ${path} → ${r.status}`);
  return r.json();
}
