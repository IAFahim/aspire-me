import { describe, expect, test } from "vitest";
import { render, screen, within } from "@testing-library/react";
import { validatePayload } from "@a2ui/agent";
import { basicCatalog } from "@a2ui/web_core/catalogs/basic/v1";
import template from "../../../../modules/PingPong/PingPong.Mcp/leaderboard.a2ui.json";
import { A2uiView, type A2uiMessages } from "./A2uiView.tsx";

const payload = (players: { rank: number; player: string; count: number }[]): A2uiMessages => [
  ...(template as A2uiMessages),
  { version: "1.0", updateDataModel: { surfaceId: "leaderboard", path: "/", value: { players } } },
];

const board = payload([
  { rank: 1, player: "alice", count: 1500 },
  { rank: 2, player: "bob", count: 40 },
]);

describe("the PingPong leaderboard surface", () => {
  test("is a valid A2UI v1.0 payload for the basic catalog", () => {
    expect(() => validatePayload([basicCatalog as never], board)).not.toThrow();
  });

  test("an empty board is valid too", () => {
    expect(() => validatePayload([basicCatalog as never], payload([]))).not.toThrow();
  });

  test("a broken payload is refused", () => {
    const broken = [...(template as A2uiMessages)].map((m) => ({ ...m, version: "0.1" }));
    expect(() => validatePayload([basicCatalog as never], broken)).toThrow();
  });

  test("renders with @a2ui/react: the title and one row per player", async () => {
    const { container } = render(<A2uiView messages={board} />);
    expect(await screen.findByText("Ping pong leaderboard")).toBeTruthy();
    const items = container.querySelectorAll('[role="listitem"]');
    expect(items).toHaveLength(2);
    expect(within(items[0] as HTMLElement).getByText("alice")).toBeTruthy();
    expect(within(items[0] as HTMLElement).getByText("1500")).toBeTruthy();
    expect(within(items[1] as HTMLElement).getByText("bob")).toBeTruthy();
  });

  test("a payload the renderer cannot read says so instead of throwing", () => {
    render(<A2uiView messages={[{ version: "1.0", updateComponents: { surfaceId: "nowhere", components: [] } }]} />);
    expect(screen.getByText(/could not be drawn/)).toBeTruthy();
  });
});
