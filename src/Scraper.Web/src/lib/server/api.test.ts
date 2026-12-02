import { describe, expect, it } from "vitest";
import { ApiError, SessionExpiredError } from "./api-errors";
import { createApiClient, ok } from "./api";

const json = (status: number, body: unknown, type = "application/json") =>
  new Response(JSON.stringify(body), { status, headers: { "content-type": type } });

/** A fake fetch that records the request it was given and answers with a fixed response. */
function fakeFetch(response: Response) {
  const calls: Request[] = [];
  const fetchFn = async (input: RequestInfo | URL, init?: RequestInit) => {
    calls.push(input instanceof Request ? input : new Request(input, init));
    return response.clone();
  };
  return { calls, fetch: fetchFn as typeof fetch };
}

describe("createApiClient", () => {
  it("sends the user's token as a bearer header to the API's base URL", async () => {
    const fake = fakeFetch(json(200, []));
    const api = createApiClient({ baseUrl: "http://api:8080", accessToken: "token-123", fetch: fake.fetch });

    await api.GET("/sites");

    expect(fake.calls[0]?.url).toBe("http://api:8080/sites");
    expect(fake.calls[0]?.headers.get("authorization")).toBe("Bearer token-123");
  });

  it("sends no authorization header for anonymous calls", async () => {
    const fake = fakeFetch(json(200, { status: "healthy" }));
    const api = createApiClient({ baseUrl: "http://api:8080", fetch: fake.fetch });

    await api.GET("/health");

    expect(fake.calls[0]?.headers.has("authorization")).toBe(false);
  });

  it("returns typed data on success", async () => {
    const site = { id: "jenkins-io", name: "jenkins.io", baseUrl: "https://www.jenkins.io/", fetchMode: "Http", requestsPerSecond: 1, maxDepth: 2, maxPages: 300 };
    const api = createApiClient({ baseUrl: "http://api:8080", accessToken: "t", fetch: fakeFetch(json(200, [site])).fetch });

    const sites = ok(await api.GET("/sites"));

    expect(sites[0]?.requestsPerSecond).toBe(1);
  });

  it("turns a 401 into SessionExpiredError", async () => {
    const api = createApiClient({
      baseUrl: "http://api:8080",
      accessToken: "expired",
      fetch: fakeFetch(json(401, { title: "Unauthorized", status: 401 }, "application/problem+json")).fetch,
    });

    await expect(api.GET("/sites")).rejects.toBeInstanceOf(SessionExpiredError);
  });

  it("turns a ValidationProblem into ApiError with its field errors", async () => {
    const problem = { title: "One or more validation errors occurred.", status: 400, errors: { pageSize: ["Must be between 1 and 100."] } };
    const api = createApiClient({ baseUrl: "http://api:8080", accessToken: "t", fetch: fakeFetch(json(400, problem, "application/problem+json")).fetch });

    const error = await api.GET("/documents", { params: { query: { pageSize: 101 } } }).catch((e: unknown) => e);

    expect(error).toBeInstanceOf(ApiError);
    expect((error as ApiError).status).toBe(400);
    expect((error as ApiError).fieldErrors).toEqual({ pageSize: ["Must be between 1 and 100."] });
  });

  it("keeps the ProblemDetails detail of other errors", async () => {
    const problem = { title: "Conflict", status: 409, detail: "Crawl 42 is already Cancelled." };
    const api = createApiClient({ baseUrl: "http://api:8080", accessToken: "t", fetch: fakeFetch(json(409, problem, "application/problem+json")).fetch });

    const error = (await api
      .POST("/crawls/{id}/cancel", { params: { path: { id: "42" } } })
      .catch((e: unknown) => e)) as ApiError;

    expect([error.status, error.title, error.message]).toEqual([409, "Conflict", "Crawl 42 is already Cancelled."]);
  });

  it("still fails clearly when an error has no JSON body", async () => {
    const api = createApiClient({
      baseUrl: "http://api:8080",
      fetch: fakeFetch(new Response("<html>Bad gateway</html>", { status: 502, headers: { "content-type": "text/html" } })).fetch,
    });

    const error = (await api.GET("/health").catch((e: unknown) => e)) as ApiError;

    expect([error.status, error.message, error.fieldErrors]).toEqual([502, "The API answered 502.", {}]);
  });
});
