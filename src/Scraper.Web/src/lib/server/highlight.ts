import "server-only";
import { toJsxRuntime } from "hast-util-to-jsx-runtime";
import type { ReactNode } from "react";
import { Fragment, jsx, jsxs } from "react/jsx-runtime";
import { createHighlighterCore, type HighlighterCore } from "shiki/core";
import { createJavaScriptRegexEngine } from "shiki/engine/javascript";
import { languageFor, type Language } from "@/lib/code-languages";

/**
 * Code highlighting on the server (Shiki): a fixed grammar list and the JavaScript regex engine (no WebAssembly), so
 * the browser receives coloured markup and no highlighter. The result is React elements (hast-util-to-jsx-runtime),
 * never an HTML string, and Shiki escapes the code itself, so a "<script>" in a code block stays text.
 */
let highlighter: Promise<HighlighterCore> | undefined;

function getHighlighter(): Promise<HighlighterCore> {
  highlighter ??= createHighlighterCore({
    engine: createJavaScriptRegexEngine(),
    themes: [import("shiki/themes/github-light.mjs"), import("shiki/themes/github-dark.mjs")],
    langs: [
      import("shiki/langs/groovy.mjs"),
      import("shiki/langs/yaml.mjs"),
      import("shiki/langs/json.mjs"),
      import("shiki/langs/shellscript.mjs"),
      import("shiki/langs/xml.mjs"),
      import("shiki/langs/dockerfile.mjs"),
    ],
  });
  return highlighter;
}

const GRAMMAR: Record<Language, string> = {
  groovy: "groovy",
  yaml: "yaml",
  json: "json",
  bash: "shellscript",
  xml: "xml",
  dockerfile: "dockerfile",
};

/** The highlighted code as React elements, or null when the language isn't one we highlight (shown as plain text). */
export async function highlight(code: string, language: string | null | undefined): Promise<ReactNode | null> {
  const lang = languageFor(language);
  if (!lang) {
    return null;
  }
  const hast = (await getHighlighter()).codeToHast(code, {
    lang: GRAMMAR[lang],
    themes: { light: "github-light", dark: "github-dark" },
    defaultColor: false, // colours as CSS variables; globals.css picks the light or dark one
  });
  return toJsxRuntime(hast, { Fragment, jsx, jsxs });
}
