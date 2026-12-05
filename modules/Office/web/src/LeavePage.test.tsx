import { afterEach, beforeEach, describe, expect, test, vi } from "vitest";
import { fireEvent, screen, within } from "@testing-library/react";
import { LeavePage } from "./LeavePage.tsx";
import { at, json, page, people, platform, problem, serve } from "./testing.tsx";

const pending = {
  id: "0193a000-0000-7000-8000-000000000001",
  account: "bob",
  from: "2026-12-07",
  to: "2026-12-09",
  kind: "holiday",
  note: "Ski trip",
  status: "pending",
  decidedBy: null,
  decidedAt: null,
  createdAt: at,
};

const week = { week: "2026-11-30", until: "2026-12-06", people: [{ account: "alice", displayName: "Alice Ng", initials: "AN", from: "2026-12-01", to: "2026-12-02", kind: "sick" }] };

beforeEach(() => window.history.replaceState(null, "", "/office/leave"));
afterEach(() => vi.unstubAllGlobals());

describe("leave page", () => {
  test("a second decision comes back 409 and is shown beside the request", async () => {
    const calls = serve({
      "GET /api/platform": platform("carol", ["office.approver"]),
      "GET /api/office/leave": () => json(200, { items: [pending] }),
      "GET /api/office/people": () => json(200, people),
      "GET /api/office/out-this-week": () => json(200, week),
      [`POST /api/office/leave/${pending.id}/approve`]: () =>
        problem(409, `Leave request ${pending.id} is already declined; a decision is final.`, { id: [`Leave request ${pending.id} is already declined; a decision is final.`] }, { id: ["decided"] }),
    });
    page(<LeavePage />);

    const approve = await screen.findByRole("button", { name: "Approve leave for Bob Lund" });
    fireEvent.click(approve);

    const alert = await screen.findByText(/is already declined; a decision is final\./, { selector: "p[role=alert]" });
    expect(alert.closest("tr")?.previousElementSibling?.textContent).toContain("Bob Lund");
    await vi.waitFor(() => expect(screen.getByRole("button", { name: "Approve leave for Bob Lund" }).getAttribute("aria-describedby")).toBe(alert.id));
    expect(calls.filter((c) => c.method === "POST").map((c) => c.url)).toEqual([`/api/office/leave/${pending.id}/approve`]);
    expect(screen.getByRole("status").textContent).toMatch(/a decision is final/);
  });

  test("the status filter lives in the URL and narrows the list", async () => {
    const calls = serve({
      "GET /api/platform": platform("carol", []),
      "GET /api/office/leave": () => json(200, { items: [pending] }),
      "GET /api/office/leave?status=approved": () => json(200, { items: [] }),
      "GET /api/office/people": () => json(200, people),
      "GET /api/office/out-this-week": () => json(200, week),
    });
    page(<LeavePage />);
    expect(await screen.findByText("Bob Lund")).toBeTruthy();
    expect(screen.queryByRole("button", { name: /Approve leave/ })).toBeNull();

    fireEvent.click(within(screen.getByRole("group", { name: "Show requests" })).getByRole("button", { name: "Approved" }));
    expect(window.location.search).toBe("?status=approved");
    expect(await screen.findByText("No approved requests")).toBeTruthy();
    expect(calls.some((c) => c.url === "/api/office/leave?status=approved")).toBe(true);
  });

  test("a request the API refuses shows its error under the field", async () => {
    const calls = serve({
      "GET /api/platform": platform("alice", []),
      "GET /api/office/leave": () => json(200, { items: [] }),
      "GET /api/office/people": () => json(200, people),
      "GET /api/office/out-this-week": () => json(200, week),
      "POST /api/office/leave": () => problem(400, "Leave ends on or after the day it starts.", { to: ["Leave ends on or after the day it starts."] }, { to: ["before_from"] }),
    });
    page(<LeavePage />);
    expect(await screen.findByText("alice")).toBeTruthy();
    expect(await screen.findByText("Alice Ng")).toBeTruthy();

    fireEvent.change(screen.getByLabelText("First day"), { target: { value: "2026-12-10" } });
    fireEvent.change(screen.getByLabelText("Last day"), { target: { value: "2026-12-08" } });
    fireEvent.click(screen.getByRole("button", { name: "Ask for leave" }));

    const error = await screen.findByText("Leave ends on or after the day it starts.");
    const last = screen.getByLabelText("Last day");
    expect(last.getAttribute("aria-invalid")).toBe("true");
    expect(last.getAttribute("aria-describedby")).toContain(error.id);
    expect(calls.find((c) => c.method === "POST")?.body).toEqual({ account: "alice", from: "2026-12-10", to: "2026-12-08", kind: "holiday", note: null });
  });
});
