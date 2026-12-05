import { afterEach, describe, expect, test, vi } from "vitest";
import { fireEvent, render, screen } from "@testing-library/react";
import { AnnouncerProvider } from "../../../../src/Platform.Web/src/ui/announce.tsx";
import { WiringProvider } from "../../../../src/Platform.Web/src/ui/wiring.tsx";
import { PlayerPage } from "./PlayerPage.tsx";
import { stableOrder } from "./stable.ts";

const json = (status: number, body: unknown, type = "application/json") =>
  new Response(JSON.stringify(body), { status, headers: { "content-type": type } });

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

const page = (player: string) =>
  render(
    <AnnouncerProvider>
      <WiringProvider>
        <PlayerPage params={{ player }} />
      </WiringProvider>
    </AnnouncerProvider>,
  );

afterEach(() => vi.unstubAllGlobals());

describe("player page", () => {
  test("shows the player's count, last message and a rally error from the API beside its field", async () => {
    const calls = serve({
      "GET /api/pingpong/players/alice": () => json(200, { name: "alice", count: 1234, lastMessage: "hello", lastPingAt: new Date().toISOString() }),
      "POST /api/pingpong/players/alice/rally": () =>
        json(
          400,
          { title: "Hits must be between 1 and 1000.", status: 400, errors: { hits: ["Hits must be between 1 and 1000."] }, codes: { hits: ["range"] } },
          "application/problem+json",
        ),
    });
    page("alice");
    expect(await screen.findByText("1,234")).toBeTruthy();
    expect(screen.getByText("hello")).toBeTruthy();

    fireEvent.change(screen.getByLabelText("Hits"), { target: { value: "5000" } });
    fireEvent.click(screen.getByRole("button", { name: "Play rally" }));

    const error = await screen.findByText("Hits must be between 1 and 1000.");
    const hits = screen.getByLabelText("Hits");
    expect(hits.getAttribute("aria-invalid")).toBe("true");
    expect(hits.getAttribute("aria-describedby")).toContain(error.id);
    expect(calls.find((c) => c.method === "POST")?.body).toEqual({ hits: 5000 });
  });

  test("a ping sends the message and announces the pong", async () => {
    serve({
      "GET /api/pingpong/players/bob": () => json(404, { title: "Not found", status: 404 }, "application/problem+json"),
      "POST /api/pingpong/players/bob/ping?message=hi%20there": () => json(200, { player: "bob", reply: "pong: hi there", count: 1, at: new Date().toISOString() }),
    });
    page("bob");
    expect(await screen.findByText(/bob has not played yet/)).toBeTruthy();
    fireEvent.change(screen.getByLabelText("Message"), { target: { value: " hi there " } });
    fireEvent.click(screen.getByRole("button", { name: "Send ping" }));
    const status = await screen.findByRole("status");
    await vi.waitFor(() => expect(status.textContent).toBe("pong: hi there. bob has 1 hit."));
  });
});

describe("rows under the pointer keep their place", () => {
  const rows = [
    { player: "bob", count: 9 },
    { player: "alice", count: 8 },
    { player: "carol", count: 1 },
  ];
  const key = (r: { player: string }) => r.player;

  test("the previous order wins and new rows go last", () => {
    expect(stableOrder(["alice", "bob"], rows, key).map(key)).toEqual(["alice", "bob", "carol"]);
  });

  test("rows that left are dropped", () => {
    expect(stableOrder(["dave", "alice"], rows, key).map(key)).toEqual(["alice", "bob", "carol"]);
  });
});
