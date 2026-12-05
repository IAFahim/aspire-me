import { describe, expect, test } from "vitest";
import { addDays, dayCount, leaveWiring, mondayOf, peopleWiring } from "./api.ts";

describe("days", () => {
  test("Monday of a week, across a month end", () => {
    expect(mondayOf("2026-12-05")).toBe("2026-11-30");
    expect(mondayOf("2026-11-30")).toBe("2026-11-30");
    expect(mondayOf("2026-12-06")).toBe("2026-11-30");
    expect(addDays("2026-11-30", 7)).toBe("2026-12-07");
  });

  test("both days count", () => {
    expect(dayCount("2026-12-07", "2026-12-07")).toBe(1);
    expect(dayCount("2026-12-07", "2026-12-11")).toBe(5);
  });
});

describe("wiring", () => {
  test("the leave page shows the real plat verbs and flags", () => {
    const w = leaveWiring("pending", "2026-12-07", { account: "alice", from: "2026-12-07", to: "2026-12-09", kind: "holiday", note: "Ski trip" }, "0193a-id");
    expect(w.calls.map((c) => c.plat)).toEqual([
      "plat office leave list --status pending",
      "plat office leave request alice --from 2026-12-07 --to 2026-12-09 --kind holiday --note 'Ski trip'",
      "plat office leave approve 0193a-id",
      "plat office leave decline 0193a-id",
      "plat office leave out --week 2026-12-07",
      "plat mcp  (tool office_out_this_week)",
    ]);
    expect(w.calls[0]?.http.path).toBe("/api/office/leave?status=pending");
    expect(w.calls[4]?.http.path).toBe("/api/office/out-this-week?week=2026-12-07");
    expect(w.tables.map((t) => `${t.database}.${t.table}`)).toEqual(["office.leaves", "office.people"]);
  });

  test("changing a person sends only what changed", () => {
    const w = peopleWiring(null, { account: "", displayName: "", team: "", email: "" }, { account: "bob", body: { displayName: null, team: "Ops", email: null } });
    expect(w.calls[1]?.plat).toBe("plat office people add <account> --name <name> --team <team> --email <email>");
    expect(w.calls[2]?.plat).toBe("plat office people change bob --team Ops");
    expect(w.calls[2]?.http).toEqual({ method: "PUT", path: "/api/office/people/bob", body: { displayName: null, team: "Ops", email: null } });
  });
});
