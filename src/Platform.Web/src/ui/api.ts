import { ProblemError, readProblem } from "./problem.ts";

type Listener = () => void;

const unauthorized = new Set<Listener>();

export function onUnauthorized(listener: Listener): () => void {
  unauthorized.add(listener);
  return () => unauthorized.delete(listener);
}

export function signalUnauthorized(): void {
  for (const listener of unauthorized) listener();
}

export interface Call {
  method: "GET" | "POST" | "PUT" | "DELETE";
  path: string;
  body?: unknown;
}

export async function call<T>(request: Call, signal?: AbortSignal): Promise<T> {
  const init: RequestInit = {
    method: request.method,
    credentials: "same-origin",
    headers: request.body === undefined ? { Accept: "application/json" } : { Accept: "application/json", "Content-Type": "application/json" },
  };
  if (request.body !== undefined) init.body = JSON.stringify(request.body);
  if (signal !== undefined) init.signal = signal;
  const response = await fetch(request.path, init);
  if (response.status === 401 && request.path !== "/api/session") signalUnauthorized();
  if (!response.ok) throw new ProblemError(response.status, await readProblem(response));
  if (response.status === 204) return undefined as T;
  const text = await response.text();
  return (text === "" ? undefined : JSON.parse(text)) as T;
}

export const get = <T>(path: string, signal?: AbortSignal) => call<T>({ method: "GET", path }, signal);
