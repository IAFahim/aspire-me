export interface ProblemDetails {
  type?: string;
  title?: string;
  status?: number;
  detail?: string;
  errors?: Record<string, string[]>;
  codes?: Record<string, string[]>;
}

export type FieldErrors = Readonly<Record<string, string>>;

export class ProblemError extends Error {
  readonly status: number;
  readonly problem: ProblemDetails;

  constructor(status: number, problem: ProblemDetails) {
    super(problem.title ?? `Request failed with status ${status}`);
    this.name = "ProblemError";
    this.status = status;
    this.problem = problem;
  }

  get fields(): FieldErrors {
    return fieldErrors(this.problem);
  }
}

export function fieldErrors(problem: ProblemDetails, known?: readonly string[]): FieldErrors {
  const result: Record<string, string> = {};
  for (const [field, messages] of Object.entries(problem.errors ?? {})) {
    const message = Array.isArray(messages) ? messages.filter((m) => typeof m === "string").join(" ") : "";
    if (message === "") continue;
    const key = known === undefined || known.includes(field) ? field : "";
    result[key] = result[key] === undefined ? message : `${result[key]} ${message}`;
  }
  return result;
}

export function formError(problem: ProblemDetails, known: readonly string[]): string | undefined {
  const fields = fieldErrors(problem, known);
  const unplaced = fields[""];
  if (unplaced !== undefined) return unplaced;
  if (Object.keys(fields).length > 0) return undefined;
  return problem.detail ?? problem.title;
}

export async function readProblem(response: Response): Promise<ProblemDetails> {
  const type = response.headers.get("content-type") ?? "";
  if (type.includes("json")) {
    try {
      const body: unknown = await response.json();
      if (body !== null && typeof body === "object") return body as ProblemDetails;
    } catch {
      return { status: response.status, title: response.statusText };
    }
  }
  return { status: response.status, title: response.statusText || `Status ${response.status}` };
}
