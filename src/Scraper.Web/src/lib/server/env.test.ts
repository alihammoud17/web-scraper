import { describe, expect, it } from "vitest";
import { readServerEnv } from "./env";

const secret = "s".repeat(32);

describe("readServerEnv", () => {
  it("accepts a URL and a 32-character secret, without a trailing slash on the URL", () => {
    expect(readServerEnv({ API_BASE_URL: "http://api:8080/", SESSION_SECRET: secret })).toEqual({
      API_BASE_URL: "http://api:8080",
      SESSION_SECRET: secret,
    });
  });

  it("lists every problem in one error", () => {
    expect(() => readServerEnv({})).toThrow("Web UI configuration: API_BASE_URL is not set. SESSION_SECRET is not set.");
  });

  it("refuses a short secret and a value that isn't a URL", () => {
    expect(() => readServerEnv({ API_BASE_URL: "api:8080", SESSION_SECRET: "short" })).toThrow(
      /API_BASE_URL must be an http\(s\) URL.*SESSION_SECRET is 5 characters; use at least 32/,
    );
  });
});
