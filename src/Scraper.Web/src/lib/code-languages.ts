/** The languages we highlight, and the names extractors and authors use for them. */
export type Language = "groovy" | "yaml" | "json" | "bash" | "xml" | "dockerfile";

const ALIASES: Record<string, Language> = {
  groovy: "groovy",
  jenkinsfile: "groovy",
  pipeline: "groovy",
  yaml: "yaml",
  yml: "yaml",
  json: "json",
  bash: "bash",
  sh: "bash",
  shell: "bash",
  shellscript: "bash",
  console: "bash",
  zsh: "bash",
  xml: "xml",
  html: "xml",
  dockerfile: "dockerfile",
  docker: "dockerfile",
};

export function languageFor(name: string | null | undefined): Language | null {
  return name ? (ALIASES[name.trim().toLowerCase()] ?? null) : null;
}

/** The label above a code block: the extractor's own name when it gave one. */
export function languageLabel(name: string | null | undefined): string {
  const lang = languageFor(name);
  if (name?.toLowerCase() === "jenkinsfile") return "Jenkinsfile";
  return lang ? { groovy: "Groovy", yaml: "YAML", json: "JSON", bash: "Shell", xml: "XML", dockerfile: "Dockerfile" }[lang] : (name ?? "Code");
}

/**
 * Most code blocks arrive without a language (the sites' HTML doesn't say). For those, a conservative guess from the
 * code itself, so Jenkinsfiles and YAML still get highlighted; anything unclear stays plain. Shown as "(detected)".
 */
export function detectLanguage(code: string): Language | null {
  const text = code.trim();
  if (text === "") return null;
  if (
    /^\s*(pipeline|node)\s*(\([^)]*\))?\s*\{/m.test(text) ||
    /\bstage\s*\(\s*['"]/.test(text) ||
    /^\s*(steps|agent|stages|options|post|when|environment|parameters|triggers|tools|matrix|axes|axis|script)\s*\{/m.test(text) ||
    // A pipeline step with named arguments, e.g. git url: '…', branch: 'main' (a shell command has no "key:" after its name).
    /^\s*[a-z]\w*\s+[a-z]\w*:\s*['"\w[]/m.test(text)
  ) return "groovy";
  if (/^FROM\s+\S+/m.test(text) && /^(RUN|COPY|ADD|CMD|ENTRYPOINT|WORKDIR|ENV)\s/m.test(text)) return "dockerfile";
  if (/^<\?xml\b/.test(text) || (/^<[A-Za-z][\w:-]*[\s>]/.test(text) && text.endsWith(">"))) return "xml";
  if (/^[[{]/.test(text)) {
    try {
      JSON.parse(text);
      return "json";
    } catch {
      /* not JSON */
    }
  }
  const lines = text.split("\n").filter((l) => l.trim() !== "" && !l.trim().startsWith("#"));
  const keyLines = lines.filter((l) => /^\s*(-\s+)?[A-Za-z_][\w.-]*:(\s|$)/.test(l)).length;
  if (/^(apiVersion|kind|metadata|spec|jobs|steps|services|version|on|name):/m.test(text) && keyLines >= 2 && keyLines >= Math.ceil(lines.length * 0.6)) return "yaml";
  if (/^\$ /m.test(text) || /^(sudo |docker |kubectl |helm |mvn |gradle |curl |wget |git |npm |java |apt(-get)? |brew |export )/m.test(text)) return "bash";
  return null;
}
