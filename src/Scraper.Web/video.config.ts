import { defineConfig } from "@playwright/test";

/**
 * The videos' browser shots (video/*.video.ts), one test per shot, run by scripts/video/video.py against the running
 * stack (alone: `pnpm video -g <shot>`). They record; they are not tests, so nothing retries and a shot has no overall
 * time limit.
 */
export default defineConfig({
  testDir: "./video",
  testMatch: "*.video.ts",
  workers: 1,
  retries: 0,
  timeout: 0,
  reporter: [["list"]],
  // A missing element fails the shot after 30 s instead of hanging it; long waits set their own timeouts.
  use: { browserName: "chromium", actionTimeout: 30_000, navigationTimeout: 60_000 },
});
