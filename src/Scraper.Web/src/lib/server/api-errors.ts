/** The API answered 401: the token expired or is no longer valid. The caller clears the session and goes to /login. */
export class SessionExpiredError extends Error {
  constructor() {
    super("The session has expired.");
    this.name = "SessionExpiredError";
  }
}

/** Any other non-2xx answer, with the fields of the API's ProblemDetails body (RFC 9457) when it sent one. */
export class ApiError extends Error {
  readonly status: number;
  readonly title: string | undefined;
  readonly detail: string | undefined;
  /** Field name → messages, from a ValidationProblem (400). Empty otherwise. */
  readonly fieldErrors: Readonly<Record<string, readonly string[]>>;

  constructor(status: number, problem: ProblemBody | undefined) {
    super(problem?.detail ?? problem?.title ?? `The API answered ${status}.`);
    this.name = "ApiError";
    this.status = status;
    this.title = problem?.title;
    this.detail = problem?.detail;
    this.fieldErrors = problem?.errors ?? {};
  }
}

export interface ProblemBody {
  readonly title?: string;
  readonly detail?: string;
  readonly errors?: Record<string, string[]>;
}

/** Reads a ProblemDetails body if there is one; anything else (no body, HTML from a proxy) gives undefined. */
export async function readProblem(response: Response): Promise<ProblemBody | undefined> {
  const type = response.headers.get("content-type") ?? "";
  if (!type.includes("json")) {
    return undefined;
  }
  try {
    const body: unknown = await response.json();
    if (body === null || typeof body !== "object") {
      return undefined;
    }
    const { title, detail, errors } = body as Record<string, unknown>;
    return {
      ...(typeof title === "string" ? { title } : {}),
      ...(typeof detail === "string" ? { detail } : {}),
      ...(isFieldErrors(errors) ? { errors } : {}),
    };
  } catch {
    return undefined;
  }
}

function isFieldErrors(value: unknown): value is Record<string, string[]> {
  return (
    value !== null &&
    typeof value === "object" &&
    Object.values(value).every((messages) => Array.isArray(messages) && messages.every((m) => typeof m === "string"))
  );
}
