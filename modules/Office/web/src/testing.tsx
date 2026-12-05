import { vi } from "vitest";
import { render } from "@testing-library/react";
import type { ReactNode } from "react";
import { AnnouncerProvider } from "../../../../src/Platform.Web/src/ui/announce.tsx";
import { WiringProvider } from "../../../../src/Platform.Web/src/ui/wiring.tsx";

export const json = (status: number, body: unknown, type = "application/json") =>
  new Response(JSON.stringify(body), { status, headers: { "content-type": type } });

export const problem = (status: number, title: string, errors: Record<string, string[]> = {}, codes: Record<string, string[]> = {}) =>
  json(status, { title, status, errors, codes }, "application/problem+json");

export interface Seen {
  method: string;
  url: string;
  body: unknown;
}

export function serve(routes: Record<string, (init: RequestInit | undefined) => Response>): Seen[] {
  const calls: Seen[] = [];
  vi.stubGlobal(
    "fetch",
    vi.fn((url: string, init?: RequestInit) => {
      const method = init?.method ?? "GET";
      calls.push({ method, url, body: init?.body === undefined ? undefined : JSON.parse(String(init.body)) });
      const handler = routes[`${method} ${url}`];
      return Promise.resolve(handler === undefined ? problem(404, "No such API route") : handler(init));
    }),
  );
  return calls;
}

export const platform = (account: string, roles: string[], operator = false) => () =>
  json(200, { me: { account, operator, kind: "user", roles }, modules: ["office"], hidden: [], directory: false, environment: "Development" });

export const at = "2026-12-01T09:30:00+00:00";

export const people = {
  items: [
    { id: "p1", account: "alice", displayName: "Alice Ng", team: "Ops", email: "alice@example.com", createdAt: at },
    { id: "p2", account: "bob", displayName: "Bob Lund", team: "Sales", email: "bob@example.com", createdAt: at },
  ],
};

export function page(node: ReactNode) {
  return render(
    <AnnouncerProvider>
      <WiringProvider>{node}</WiringProvider>
    </AnnouncerProvider>,
  );
}
