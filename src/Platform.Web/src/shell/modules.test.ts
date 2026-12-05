import { describe, expect, test } from "vitest";
import { compiledModules, discover } from "./modules.ts";

const page = () => null;
const manifest = (name: string, title = name) => ({ default: { name, title, summary: "", routes: [{ path: "", title, Page: page }] } });

describe("module manifests are found at build time", () => {
  test("PingPong's web folder is compiled in", () => {
    const pingpong = compiledModules.find((m) => m.name === "pingpong");
    expect(pingpong?.title).toBe("Ping pong");
    expect(pingpong?.routes.map((r) => r.path)).toEqual(["", "players/:player"]);
    expect(pingpong?.lamp?.path).toBe("/api/pingpong/players?top=1000");
  });

  test("the lamp counts hits on the board", () => {
    const lamp = compiledModules.find((m) => m.name === "pingpong")?.lamp;
    expect(lamp?.count({ players: [{ rank: 1, player: "a", count: 5 }, { rank: 2, player: "b", count: 2 }] })).toBe(7);
  });

  test("manifests are sorted by title", () => {
    const found = discover({
      "../../../../modules/Zeta/web/src/manifest.tsx": manifest("zeta", "Zeta"),
      "../../../../modules/Alpha/web/src/manifest.tsx": manifest("alpha", "Alpha"),
    });
    expect(found.map((m) => m.name)).toEqual(["alpha", "zeta"]);
  });

  test("a manifest must name its own folder", () => {
    expect(() => discover({ "../../../../modules/Office/web/src/manifest.tsx": manifest("pingpong") })).toThrow(/folder is 'Office'/);
  });

  test("a folder without a manifest export is an error", () => {
    expect(() => discover({ "../../../../modules/Office/web/src/manifest.tsx": {} })).toThrow(/must default-export/);
  });

  test("two manifests cannot claim one module", () => {
    expect(() =>
      discover({
        "a/modules/Office/web/src/manifest.tsx": manifest("office"),
        "b/modules/office/web/src/manifest.tsx": manifest("office"),
      }),
    ).toThrow(/Two web manifests/);
  });
});
