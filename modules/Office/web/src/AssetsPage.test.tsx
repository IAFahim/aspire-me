import { afterEach, beforeEach, describe, expect, test, vi } from "vitest";
import { fireEvent, screen } from "@testing-library/react";
import { AssetsPage } from "./AssetsPage.tsx";
import { at, json, page, people, platform, problem, serve } from "./testing.tsx";

const assets = {
  items: [
    { id: "a1", tag: "LT-001", kind: "laptop", holder: "alice", since: at, createdAt: at },
    { id: "a2", tag: "PH-001", kind: "phone", holder: null, since: null, createdAt: at },
  ],
};

beforeEach(() => window.history.replaceState(null, "", "/office/assets"));
afterEach(() => vi.unstubAllGlobals());

describe("assets page", () => {
  test("return asks first, then posts", async () => {
    const calls = serve({
      "GET /api/platform": platform("operator", [], true),
      "GET /api/office/assets": () => json(200, assets),
      "GET /api/office/people": () => json(200, people),
      "POST /api/office/assets/LT-001/return": () => json(200, { ...assets.items[0], holder: null, since: null }),
    });
    page(<AssetsPage />);
    fireEvent.click(await screen.findByRole("button", { name: "Return" }));
    expect(screen.getByText("Take LT-001 back from Alice Ng?")).toBeTruthy();
    expect(calls.some((c) => c.method === "POST")).toBe(false);
    fireEvent.click(screen.getByRole("button", { name: "Return LT-001" }));
    await vi.waitFor(() => expect(calls.some((c) => c.method === "POST" && c.url === "/api/office/assets/LT-001/return")).toBe(true));
  });

  test("assigning an asset someone took first shows the 409 in the form", async () => {
    window.history.replaceState(null, "", "/office/assets?assign=PH-001");
    serve({
      "GET /api/platform": platform("operator", [], true),
      "GET /api/office/assets": () => json(200, assets),
      "GET /api/office/people": () => json(200, people),
      "POST /api/office/assets/PH-001/assign?account=bob": () =>
        problem(409, "Asset PH-001 is already assigned to alice; return it first.", { tag: ["Asset PH-001 is already assigned to alice; return it first."] }, { tag: ["assigned"] }),
    });
    page(<AssetsPage />);
    await screen.findByText("Bob Lund (bob)");
    fireEvent.change(screen.getByLabelText("Give it to"), { target: { value: "bob" } });
    fireEvent.click(screen.getByRole("button", { name: "Assign" }));
    expect((await screen.findByRole("alert")).textContent).toBe("Asset PH-001 is already assigned to alice; return it first.");
  });
});
