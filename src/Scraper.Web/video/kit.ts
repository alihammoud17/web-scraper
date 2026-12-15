import { mkdirSync, writeFileSync } from "node:fs";
import { resolve } from "node:path";
import type { Browser, BrowserContext, Locator, Page } from "@playwright/test";
import { repoEnv } from "../e2e/env";
import { GUIDES, guideSeenKey, type GuideKey } from "../src/lib/guides";

/**
 * Helpers for the videos' browser shots (scripts/video/build.py joins them). Each shot records one browser context
 * at 1920×1080 and writes <shot>.webm plus <shot>.json, the captions with their times in the clip.
 */
export const OUT = resolve(__dirname, "../../../video-out");
const env = repoEnv();

interface Caption {
  start: number;
  end: number | null; // null: until the next caption or the end of the clip
  text: string;
}

/** Draws a pointer that follows the mouse: Playwright's video shows none. Runs in the page (no imports). */
function pointer() {
  const add = () => {
    document.documentElement.style.zoom = "1.5";
    if (document.getElementById("video-pointer")) return;
    const dot = document.createElement("div");
    dot.id = "video-pointer";
    const s = dot.style;
    Object.assign(s, {
      zoom: String(1 / 1.5), // undoes the page's zoom: the mouse's coordinates are the window's
      position: "fixed", zIndex: "2147483647", pointerEvents: "none", width: "24px", height: "24px", borderRadius: "50%",
      background: "rgba(234,88,12,.35)", border: "2px solid rgb(234,88,12)", transform: "translate(-50%,-50%)",
      transition: "transform .12s", display: "none",
    });
    const saved = sessionStorage.getItem("video-pointer");
    if (saved) {
      const [x, y] = JSON.parse(saved) as [number, number];
      Object.assign(s, { left: `${x}px`, top: `${y}px`, display: "block" });
    }
    document.body.appendChild(dot);
    addEventListener("mousemove", (e) => {
      Object.assign(s, { left: `${e.clientX}px`, top: `${e.clientY}px`, display: "block" });
      sessionStorage.setItem("video-pointer", JSON.stringify([e.clientX, e.clientY]));
    }, true);
    addEventListener("mousedown", () => (s.transform = "translate(-50%,-50%) scale(.6)"), true);
    addEventListener("mouseup", () => (s.transform = "translate(-50%,-50%)"), true);
  };
  if (document.readyState === "loading") document.addEventListener("DOMContentLoaded", add);
  else add();
}

function markSeen(keys: string[]) {
  for (const key of keys) localStorage.setItem(key, "1");
}
const ALL_GUIDES = Object.keys(GUIDES).map((k) => guideSeenKey(k as GuideKey));

export class Shot {
  private readonly captions: Caption[] = [];
  private readonly fast: [number, number, number][] = []; // [start, end, factor]: played faster in the video
  private t0 = Date.now();

  private constructor(
    private readonly video: string,
    private readonly name: string,
    private readonly context: BrowserContext,
    readonly page: Page,
  ) {}

  /** Opens a recorded browser. `guides`: the pages whose guide opens by itself (a first visit); the others stay closed. */
  static async open(browser: Browser, video: string, name: string, guides: GuideKey[] = []) {
    const context = await browser.newContext({
      baseURL: process.env.E2E_BASE_URL ?? "http://localhost:8081",
      // Playwright records the page at its CSS size, so the page is 1920×1080 and zoomed to 150 %: the layout of a
      // 1280×720 window, drawn sharp at full size.
      viewport: { width: 1920, height: 1080 },
      colorScheme: "light",
      recordVideo: { dir: resolve(OUT, "tmp"), size: { width: 1920, height: 1080 } },
    });
    await context.addInitScript(pointer);
    await context.addInitScript(markSeen, ALL_GUIDES.filter((k) => !guides.some((g) => guideSeenKey(g) === k)));
    const page = await context.newPage();
    const shot = new Shot(video, name, context, page);
    shot.t0 = Date.now();
    return shot;
  }

  private now() {
    return (Date.now() - this.t0) / 1000;
  }

  /** Shows a caption until the next one (or `quiet()`), while the shot goes on. */
  say(text: string) {
    this.quiet();
    this.captions.push({ start: this.now(), end: null, text });
  }

  /** Ends the caption on screen, if any. */
  quiet() {
    const last = this.captions.at(-1);
    if (last && last.end === null) last.end = this.now();
  }

  /** Shows a caption and holds the picture for `seconds`. */
  async caption(text: string, seconds = 5) {
    this.say(text);
    await this.hold(seconds);
  }

  /** Plays what `body` shows `factor` times faster (a long wait), under a caption that says so. */
  async speedUp(factor: number, what: string, body: () => Promise<void>) {
    this.say(`SPED UP ×${factor}: ${what}`);
    const start = this.now();
    await body();
    this.fast.push([start, this.now(), factor]);
    this.quiet();
  }

  async hold(seconds: number) {
    await this.page.waitForTimeout(seconds * 1000);
  }

  /** Moves the pointer to the element's centre at a visible speed. */
  async point(target: Locator) {
    await target.waitFor({ state: "visible" });
    await target.scrollIntoViewIfNeeded();
    const box = await target.boundingBox();
    if (!box) throw new Error(`not on screen: ${target}`);
    await this.page.mouse.move(box.x + box.width / 2, box.y + box.height / 2, { steps: 30 });
    await this.hold(0.3);
  }

  async click(target: Locator) {
    await this.point(target);
    await target.click();
  }

  async type(target: Locator, text: string) {
    await this.click(target);
    await target.pressSequentially(text, { delay: 70 });
  }

  /** Scrolls the window smoothly by `pixels`, so a viewer can follow. */
  async scroll(pixels: number) {
    for (let i = 0; i < 20; i++) {
      await this.page.mouse.wheel(0, pixels / 20);
      await this.page.waitForTimeout(40);
    }
  }

  /** Signs in through the login form; the password field is masked on screen. */
  async signIn(user: "admin" | "viewer") {
    const page = this.page;
    await page.goto("/login");
    await this.type(page.getByLabel("Username"), user);
    await this.click(page.getByLabel("Password"));
    await page.getByLabel("Password").fill(user === "admin" ? env.SEED_ADMIN_PASSWORD! : env.SEED_VIEWER_PASSWORD!);
    await this.click(page.getByRole("button", { name: "Sign in" }));
    await page.getByRole("heading", { level: 1, name: "Dashboard" }).waitFor();
  }

  /** Saves the clip and its captions under video-out/<video>/. */
  async close() {
    this.quiet();
    const video = this.page.video()!;
    await this.context.close();
    const dir = resolve(OUT, this.video);
    mkdirSync(dir, { recursive: true });
    await video.saveAs(resolve(dir, `${this.name}.webm`));
    await video.delete();
    const captions = this.captions.map((c) => ({ ...c, end: c.end ?? this.now() }));
    writeFileSync(resolve(dir, `${this.name}.json`), JSON.stringify({ captions, fast: this.fast }, null, 2) + "\n");
  }
}
