import { afterEach, beforeEach, describe, expect, test, vi } from "vitest";
import { fireEvent, screen } from "@testing-library/react";
import { PeoplePage } from "./PeoplePage.tsx";
import { json, page, people, platform, problem, serve } from "./testing.tsx";

beforeEach(() => window.history.replaceState(null, "", "/office"));
afterEach(() => vi.unstubAllGlobals());

describe("people page", () => {
  test("lists people with links to their pages", async () => {
    serve({ "GET /api/platform": platform("alice", []), "GET /api/office/people": () => json(200, people) });
    page(<PeoplePage />);
    const link = await screen.findByRole("link", { name: "Alice Ng" });
    expect(link.getAttribute("href")).toBe("/office/people/alice");
    expect(await screen.findByText(/needs the role/)).toBeTruthy();
    expect(screen.queryByRole("button", { name: "Add person" })).toBeNull();
  });

  test("a 400 from the API puts each message under its field", async () => {
    const calls = serve({
      "GET /api/platform": platform("operator", [], true),
      "GET /api/office/people": () => json(200, people),
      "POST /api/office/people": () =>
        problem(
          400,
          "An email address is one '@' between a name and a domain with a dot, at most 254 characters, no spaces.",
          { email: ["An email address is one '@' between a name and a domain with a dot, at most 254 characters, no spaces."], account: ["Account names are 1 to 64 characters: letters, digits, '-', '_' or '.'."] },
          { email: ["email"], account: ["name"] },
        ),
    });
    page(<PeoplePage />);
    await screen.findByRole("button", { name: "Add person" });
    fireEvent.change(screen.getByLabelText("Account"), { target: { value: "dave smith" } });
    fireEvent.change(screen.getByLabelText("Display name"), { target: { value: "Dave Smith" } });
    fireEvent.change(screen.getByLabelText("Team"), { target: { value: "Ops" } });
    fireEvent.change(screen.getByLabelText("Email"), { target: { value: "dave-at-example" } });
    fireEvent.click(screen.getByRole("button", { name: "Add person" }));

    const email = await screen.findByText(/An email address is one '@'/);
    expect(screen.getByLabelText("Email").getAttribute("aria-describedby")).toContain(email.id);
    expect(screen.getByLabelText("Account").getAttribute("aria-invalid")).toBe("true");
    expect(screen.getByLabelText("Display name").getAttribute("aria-invalid")).toBeNull();
    expect(screen.queryByRole("alert")).toBeNull();
    expect(calls.find((c) => c.method === "POST")?.body).toEqual({ account: "dave smith", displayName: "Dave Smith", team: "Ops", email: "dave-at-example" });
  });

  test("change sends only the fields that differ", async () => {
    window.history.replaceState(null, "", "/office?change=bob");
    const calls = serve({
      "GET /api/platform": platform("operator", [], true),
      "GET /api/office/people": () => json(200, people),
      "PUT /api/office/people/bob": () => json(200, { ...people.items[1], team: "Ops" }),
    });
    page(<PeoplePage />);
    await screen.findByRole("heading", { name: "Change Bob Lund" });
    fireEvent.change(screen.getByLabelText("Team"), { target: { value: "Ops" } });
    fireEvent.click(screen.getByRole("button", { name: "Save changes" }));
    await vi.waitFor(() => expect(screen.getByRole("status").textContent).toBe("Saved Bob Lund (bob)."));
    expect(calls.find((c) => c.method === "PUT")?.body).toEqual({ displayName: null, team: "Ops", email: null });
    expect(window.location.search).toBe("");
  });
});
