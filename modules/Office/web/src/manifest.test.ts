import { describe, expect, test } from "vitest";
import { compiledModules } from "../../../../src/Platform.Web/src/shell/modules.ts";

describe("office manifest", () => {
  const office = compiledModules.find((m) => m.name === "office");

  test("is compiled into the web app with its four pages", () => {
    expect(office?.title).toBe("Office");
    expect(office?.routes.map((r) => r.path)).toEqual(["", "people/:account", "leave", "assets"]);
  });

  test("the lamp counts pending leave requests and watches the leave topic", () => {
    const lamp = office?.lamp;
    expect(lamp?.path).toBe("/api/office/leave?status=pending");
    expect(lamp?.topics).toEqual(["leave"]);
    expect(lamp?.unseen).toBeUndefined();
    const pending = (n: number) => ({ items: Array.from({ length: n }, (_, i) => ({ id: String(i), status: "pending" })) });
    expect(lamp?.count(pending(3))).toBe(3);
    expect(lamp?.count(pending(0))).toBe(0);
    expect(lamp?.label(3)).toBe("3 leave requests waiting");
    expect(lamp?.label(1)).toBe("1 leave request waiting");
  });
});
