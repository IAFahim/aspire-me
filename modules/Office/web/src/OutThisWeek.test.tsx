import { describe, expect, test } from "vitest";
import { render, screen, within } from "@testing-library/react";
import { validatePayload } from "@a2ui/agent";
import { basicCatalog } from "@a2ui/web_core/catalogs/basic/v1";
import template from "../../Office.Mcp/out-this-week.a2ui.json";
import { A2uiView, type A2uiMessages } from "../../../../src/Platform.Web/src/a2ui/A2uiView.tsx";

const payload = (people: { account: string; displayName: string; initials: string; from: string; to: string; kind: string }[]): A2uiMessages => [
  ...(template as A2uiMessages),
  { version: "1.0", updateDataModel: { surfaceId: "out-this-week", path: "/", value: { week: "2026-11-30", until: "2026-12-06", people } } },
];

const week = payload([
  { account: "alice", displayName: "Alice Ng", initials: "AN", from: "2026-12-01", to: "2026-12-03", kind: "holiday" },
  { account: "carol", displayName: "Carol Haugen", initials: "CH", from: "2026-12-04", to: "2026-12-04", kind: "sick" },
]);

describe("the a2ui://office/out-this-week surface", () => {
  test("is a valid A2UI v1.0 payload for the basic catalog, full or empty", () => {
    expect(() => validatePayload([basicCatalog as never], week)).not.toThrow();
    expect(() => validatePayload([basicCatalog as never], payload([]))).not.toThrow();
  });

  test("renders with @a2ui/react: the title, the week and one row per person", async () => {
    const { container } = render(<A2uiView messages={week} />);
    expect(await screen.findByText("Out this week")).toBeTruthy();
    expect(screen.queryByText(/could not be drawn/)).toBeNull();
    expect(screen.getByText("2026-11-30")).toBeTruthy();
    const items = container.querySelectorAll('[role="listitem"]');
    expect(items).toHaveLength(2);
    expect(within(items[0] as HTMLElement).getByText("Alice Ng")).toBeTruthy();
    expect(within(items[0] as HTMLElement).getByText("AN")).toBeTruthy();
    expect(within(items[1] as HTMLElement).getByText("sick")).toBeTruthy();
  });
});
