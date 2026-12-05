import type { ReactNode } from "react";
import { afterEach, describe, expect, test, vi } from "vitest";
import { fireEvent, render, screen, within } from "@testing-library/react";
import { AnnouncerProvider } from "../../../../src/Platform.Web/src/ui/announce.tsx";
import { WiringProvider, useCurrentWiring } from "../../../../src/Platform.Web/src/ui/wiring.tsx";
import { compiledModules } from "../../../../src/Platform.Web/src/shell/modules.ts";
import { clock, deskWiring, isDay, localToIso, query, wholeSeconds, type LeadCard, type Panel } from "./api.ts";
import { readRecent } from "./Audit.tsx";
import { Desk } from "./Desk.tsx";
import { Leads } from "./Leads.tsx";
import { niceMax, shiftDay } from "./Panel.tsx";

const json = (status: number, body: unknown, type = "application/json") =>
  new Response(JSON.stringify(body), { status, headers: { "content-type": type } });
const problem = (status: number, field: string, message: string, code: string) =>
  json(status, { title: message, status, errors: { [field]: [message] }, codes: { [field]: [code] } }, "application/problem+json");

function serve(routes: Record<string, (init: RequestInit | undefined) => Response>) {
  const calls: { method: string; url: string; body: unknown }[] = [];
  vi.stubGlobal(
    "fetch",
    vi.fn((url: string, init?: RequestInit) => {
      const method = init?.method ?? "GET";
      calls.push({ method, url, body: init?.body === undefined ? undefined : JSON.parse(String(init.body)) });
      const handler = routes[`${method} ${url}`];
      return Promise.resolve(handler === undefined ? json(404, { title: "No such API route" }, "application/problem+json") : handler(init));
    }),
  );
  return calls;
}

function Plat({ children }: { children: ReactNode }) {
  return (
    <AnnouncerProvider>
      <WiringProvider>{children}</WiringProvider>
    </AnnouncerProvider>
  );
}

const campaigns = { campaigns: [{ id: "c1", name: "Spring renewals", active: true, createdAt: "2026-12-05T09:00:00Z" }] };

const holding: LeadCard = {
  agent: "alice",
  holding: true,
  headline: "Ada Byron",
  campaign: "Spring renewals",
  company: "Analytical Ltd",
  phone: "+44 20 7946 0001",
  status: "new",
  leaseUntil: new Date(Date.now() + 9 * 60_000).toISOString(),
  lead: "l1",
  history: [{ at: "2026-12-05T09:10:00Z", agent: "bob", outcome: "no-answer", seconds: 25, notes: null }],
  telephony: "No telephony: dial is a timer and an outcome form. Call the number yourself, then log the outcome.",
};

afterEach(() => {
  vi.unstubAllGlobals();
  window.history.replaceState(null, "", "/");
});

describe("the telesales lamp", () => {
  const lamp = compiledModules.find((m) => m.name === "telesales")?.lamp;

  test("is compiled in and reads today's panel", () => {
    expect(lamp?.path).toBe("/api/telesales/panel");
    expect(lamp?.topics).toEqual(["calls"]);
    expect(lamp?.unseen).toBeUndefined();
  });

  test("counts callbacks due and says so", () => {
    const panel: Panel = { day: "2026-12-05", calls: 9, connects: 6, wins: 2, conversion: 0.3333, callbacksDue: 3, talkSeconds: 900, agents: [], perHour: Array(24).fill(0) };
    expect(lamp?.count(panel)).toBe(3);
    expect(lamp?.label(3)).toBe("3 callbacks due today");
    expect(lamp?.label(1)).toBe("1 callback due today");
  });

  test("has a page for every telesales screen", () => {
    expect(compiledModules.find((m) => m.name === "telesales")?.routes.map((r) => r.path)).toEqual(["", "leads", "campaigns", "panel", "audit"]);
  });
});

describe("leads page", () => {
  test("a 400 from the API shows beside the phone field", async () => {
    const calls = serve({
      "GET /api/telesales/leads?limit=25": () => json(200, { leads: [], next: null }),
      "GET /api/telesales/campaigns": () => json(200, campaigns),
      "POST /api/telesales/leads": () =>
        problem(400, "phone", "A phone number is 3 to 32 characters: digits, spaces, '+', '-', '(' or ')', with at least 3 digits.", "phone"),
    });
    render(
      <Plat>
        <Leads />
      </Plat>,
    );
    expect(await screen.findByText("No leads yet")).toBeTruthy();
    fireEvent.change(screen.getByLabelText("Name"), { target: { value: "Nobody" } });
    fireEvent.change(screen.getByLabelText("Phone"), { target: { value: "call me" } });
    fireEvent.click(screen.getByRole("button", { name: "Add lead" }));

    const error = await screen.findByText(/A phone number is 3 to 32 characters/);
    const phone = screen.getByLabelText("Phone");
    expect(phone.getAttribute("aria-invalid")).toBe("true");
    expect(phone.getAttribute("aria-describedby")).toContain(error.id);
    expect(screen.getByLabelText("Name").getAttribute("aria-invalid")).toBeNull();
    expect(calls.find((c) => c.method === "POST")?.body).toEqual({ campaign: "c1", name: "Nobody", company: null, phone: "call me" });
  });

  test("filters and the page live in the URL", async () => {
    window.history.replaceState(null, "", "/telesales/leads?status=callback&after=l9");
    const calls = serve({
      "GET /api/telesales/leads?status=callback&after=l9&limit=25": () => json(200, { leads: [], next: null }),
      "GET /api/telesales/campaigns": () => json(200, campaigns),
    });
    render(
      <Plat>
        <Leads />
      </Plat>,
    );
    expect(await screen.findByText("No leads match")).toBeTruthy();
    expect((screen.getByLabelText("Status") as HTMLSelectElement).value).toBe("callback");
    expect(screen.getByRole("button", { name: "First page" })).toBeTruthy();
    expect(calls.map((c) => c.url)).toContain("/api/telesales/leads?status=callback&after=l9&limit=25");
  });
});

describe("agent desk", () => {
  const desk = () =>
    render(
      <Plat>
        <Desk />
      </Plat>,
    );

  test("a 409 on logging a call shows inline: the lease is gone", async () => {
    const message = "You do not hold this lead: its lease ran out or another agent has it. Take the next lead.";
    const calls = serve({
      "GET /api/telesales/agent/card": () => json(200, holding),
      "GET /api/telesales/campaigns": () => json(200, campaigns),
      "POST /api/telesales/calls": () => problem(409, "lead", message, "not_held"),
    });
    desk();
    expect(await screen.findByText("Ada Byron")).toBeTruthy();
    expect(screen.getByText("+44 20 7946 0001")).toBeTruthy();
    fireEvent.change(screen.getByLabelText("Seconds"), { target: { value: "95" } });
    fireEvent.click(screen.getByRole("button", { name: "Log call" }));

    const alert = await screen.findByRole("alert");
    expect(alert.textContent).toContain(message);
    expect(calls.find((c) => c.method === "POST")?.body).toEqual({ lead: "l1", outcome: "connected", seconds: 95, notes: null, callbackAt: null });
  });

  test("a callback without a time gets its error beside the time field", async () => {
    serve({
      "GET /api/telesales/agent/card?agent=alice": () => json(200, holding),
      "GET /api/telesales/campaigns": () => json(200, campaigns),
      "POST /api/telesales/calls?agent=alice": () => problem(400, "callbackAt", "A callback needs a time to call back.", "required"),
    });
    window.history.replaceState(null, "", "/telesales?agent=alice");
    desk();
    expect(await screen.findByText("Ada Byron")).toBeTruthy();
    fireEvent.click(screen.getByLabelText("Call back"));
    fireEvent.click(screen.getByRole("button", { name: "Log call" }));
    const error = await screen.findByText("A callback needs a time to call back.");
    expect(screen.getByLabelText("Call back at").getAttribute("aria-describedby")).toContain(error.id);
  });

  test("next lead says when nothing is waiting", async () => {
    serve({
      "GET /api/telesales/agent/card": () => json(200, { ...holding, holding: false, headline: "No lead held. Take the next one.", lead: null, history: [] }),
      "GET /api/telesales/campaigns": () => json(200, campaigns),
      "POST /api/telesales/agent/next": () => problem(404, "lead", "No lead is waiting.", "not_found"),
    });
    desk();
    expect(await screen.findByText("No lead held")).toBeTruthy();
    fireEvent.click(screen.getByRole("button", { name: "Next lead" }));
    const alert = await screen.findByRole("alert");
    expect(alert.textContent).toContain("No lead is waiting.");
  });

  test("the wiring strip names the real plat commands", async () => {
    let seen: ReturnType<typeof useCurrentWiring>;
    function Spy() {
      seen = useCurrentWiring();
      return null;
    }
    serve({
      "GET /api/telesales/agent/card?agent=bob": () => json(200, holding),
      "GET /api/telesales/campaigns": () => json(200, campaigns),
    });
    window.history.replaceState(null, "", "/telesales?agent=bob&campaign=c1");
    render(
      <Plat>
        <Desk />
        <Spy />
      </Plat>,
    );
    expect(await screen.findByText("Ada Byron")).toBeTruthy();
    await vi.waitFor(() => expect(seen?.calls.map((c) => c.plat)).toContain("plat telesales calls log l1 --outcome connected --seconds 0 --agent bob"));
    const plats = seen?.calls.map((c) => c.plat) ?? [];
    expect(plats).toContain("plat telesales leads card --agent bob");
    expect(plats).toContain("plat telesales leads next --campaign c1 --agent bob");
    expect(plats).toContain("plat telesales calls log l1 --outcome connected --seconds 0 --agent bob");
    expect(seen?.tables.map((t) => t.table)).toContain("acting_audit");
    const history = screen.getByRole("table", { name: /Last calls/ });
    expect(within(history).getByText("No answer")).toBeTruthy();
  });
});

describe("helpers", () => {
  test("clock, seconds and days", () => {
    expect(clock(0)).toBe("0:00");
    expect(clock(95)).toBe("1:35");
    expect(clock(3725)).toBe("1:02:05");
    expect(wholeSeconds(" 42 ")).toBe(42);
    expect(wholeSeconds("1.5")).toBeUndefined();
    expect(wholeSeconds("")).toBe(0);
    expect(isDay("2026-12-05")).toBe(true);
    expect(isDay("2026-02-30")).toBe(false);
    expect(shiftDay("2026-12-31", 1)).toBe("2027-01-01");
    expect(niceMax(7)).toBe(10);
    expect(niceMax(3)).toBe(4);
    expect(niceMax(21)).toBe(25);
    expect(localToIso("")).toBeNull();
    expect(query({ agent: null, campaign: "c 1" })).toBe("?campaign=c+1");
    expect(deskWiring(null, null, null, {}).tables.map((t) => t.table)).not.toContain("acting_audit");
  });

  test("the audit page walks every page and keeps the newest rows first", async () => {
    const row = (n: number) => ({ id: `a${n}`, actor: "operator", asAgent: "alice", action: "next", subject: null, at: new Date(n * 1000).toISOString() });
    serve({
      "GET /api/telesales/audit?limit=500": () => json(200, { entries: [row(1), row(2)], next: "a2" }),
      "GET /api/telesales/audit?after=a2&limit=500": () => json(200, { entries: [row(3)], next: null }),
    });
    const found = await readRecent(new AbortController().signal);
    expect(found.rows?.map((r) => r.id)).toEqual(["a3", "a2", "a1"]);
    expect(found.total).toBe(3);
    expect(found.complete).toBe(true);
  });
});
