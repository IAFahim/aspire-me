import type { ReactNode } from "react";
import { afterEach, describe, expect, test, vi } from "vitest";
import { fireEvent, render, screen, within } from "@testing-library/react";
import { validatePayload } from "@a2ui/agent";
import { basicCatalog } from "@a2ui/web_core/catalogs/basic/v1";
import template from "../../Directory.Mcp/desk.a2ui.json";
import { AnnouncerProvider } from "../../../../src/Platform.Web/src/ui/announce.tsx";
import { WiringProvider } from "../../../../src/Platform.Web/src/ui/wiring.tsx";
import { A2uiView, type A2uiMessages } from "../../../../src/Platform.Web/src/a2ui/A2uiView.tsx";
import { lockedCount, ouTree, shellQuote, type Items, type User } from "./api.ts";
import manifest from "./manifest.tsx";
import { GroupPage } from "./GroupPages.tsx";
import { UserPage } from "./UserPage.tsx";
import { settingsOf } from "./PoliciesPage.tsx";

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

const wrap = (node: ReactNode) =>
  render(
    <AnnouncerProvider>
      <WiringProvider>{node}</WiringProvider>
    </AnnouncerProvider>,
  );

afterEach(() => vi.unstubAllGlobals());

const minute = 60_000;
const user = (account: string, extra: Partial<User> = {}): User => ({
  id: `00000000-0000-0000-0000-${account.padStart(12, "0")}`,
  account,
  displayName: account,
  mail: null,
  ou: "corp/sales",
  dn: `CN=${account},OU=sales,OU=corp,DC=plat,DC=local`,
  enabled: true,
  lockedUntil: null,
  createdAt: "2026-12-05T10:00:00Z",
  ...extra,
});

describe("the directory lamp", () => {
  const now = new Date("2026-12-05T12:00:00Z");
  const list: Items<User> = {
    items: [
      user("alice"),
      user("dave", { lockedUntil: new Date(now.getTime() + 10 * minute).toISOString() }),
      user("erin", { enabled: false, lockedUntil: new Date(now.getTime() + 5 * minute).toISOString() }),
      user("old", { lockedUntil: new Date(now.getTime() - minute).toISOString() }),
    ],
  };

  test("counts accounts whose lock has not run out, disabled ones too, and not expired locks", () => {
    expect(lockedCount(list, now)).toBe(2);
  });

  test("reads the users list and says how many accounts are locked", () => {
    const lamp = manifest.lamp;
    expect(lamp?.path).toBe("/api/directory/users");
    expect(lamp?.topics).toContain("users");
    const future = { items: [user("a", { lockedUntil: new Date(Date.now() + 10 * minute).toISOString() }), user("b", { lockedUntil: new Date(Date.now() + minute).toISOString() }), user("c")] };
    expect(lamp?.count(future)).toBe(2);
    expect(lamp?.label(2)).toBe("2 accounts locked");
    expect(lamp?.label(1)).toBe("1 account locked");
  });
});

describe("the user page", () => {
  test("a too-short password shows the API's message beside the field", async () => {
    const calls = serve({
      "GET /api/directory/users/dave": () =>
        json(200, { user: user("dave", { displayName: "Dave Dial" }), memberOf: ["sales"], groups: ["sales", "staff"], roles: ["pingpong.admin"] }),
      "GET /api/directory/effective/user/dave": () =>
        json(200, { kind: "user", name: "dave", ou: "corp/sales", minPasswordLength: { value: 10, ou: "corp", policy: "baseline" }, screenLockMinutes: null, usbStorage: null, wallpaper: null, apps: null }),
      "PUT /api/directory/users/dave/password": () =>
        json(
          400,
          {
            title: "A password here is 10 to 256 characters.",
            status: 400,
            errors: { password: ["A password here is 10 to 256 characters."] },
            codes: { password: ["length"] },
          },
          "application/problem+json",
        ),
    });
    wrap(<UserPage params={{ account: "dave" }} />);
    expect(await screen.findByText("CN=dave,OU=sales,OU=corp,DC=plat,DC=local")).toBeTruthy();
    expect(await screen.findByText("At least 10 characters here, from the effective policy.")).toBeTruthy();
    // Direct groups and those reached through nesting are told apart.
    expect(screen.getByRole("link", { name: "staff" })).toBeTruthy();

    fireEvent.change(screen.getByLabelText("New password"), { target: { value: "short" } });
    fireEvent.click(screen.getByRole("button", { name: "Set password" }));

    const error = await screen.findByText("A password here is 10 to 256 characters.");
    const field = screen.getByLabelText("New password");
    expect(field.getAttribute("aria-invalid")).toBe("true");
    expect(field.getAttribute("aria-describedby")).toContain(error.id);
    expect(calls.find((c) => c.method === "PUT")?.body).toEqual({ password: "short" });
  });
});

describe("the group page", () => {
  const group = (name: string, members: unknown[] = []) => ({
    group: { id: `g-${name}`, name, ou: "corp", dn: `CN=${name},OU=corp,DC=plat,DC=local`, description: "", createdAt: "2026-12-05T10:00:00Z" },
    members,
    roles: [],
  });

  test("a nesting cycle shows the API's error beside the member field", async () => {
    const message = "That would make a group a member of itself, through the groups it already belongs to.";
    const calls = serve({
      "GET /api/directory/groups/eu-sales": () => json(200, group("eu-sales", [{ id: "u-carol", kind: "user", name: "carol", dn: "CN=carol,OU=eu,OU=sales,OU=corp,DC=plat,DC=local" }])),
      "GET /api/directory/users": () => json(200, { items: [] }),
      "GET /api/directory/groups": () => json(200, { items: [] }),
      "POST /api/directory/groups/eu-sales/members": () =>
        json(409, { title: message, status: 409, errors: { member: [message] }, codes: { member: ["cycle"] } }, "application/problem+json"),
    });
    wrap(<GroupPage params={{ name: "eu-sales" }} />);
    expect(await screen.findByRole("link", { name: "carol" })).toBeTruthy();

    fireEvent.click(screen.getByLabelText("Group (nested)"));
    fireEvent.change(screen.getByLabelText("Group name"), { target: { value: "Staff" } });
    fireEvent.click(screen.getByRole("button", { name: "Add member" }));

    const error = await screen.findByText(message);
    const field = screen.getByLabelText("Group name");
    expect(field.getAttribute("aria-invalid")).toBe("true");
    expect(field.getAttribute("aria-describedby")).toContain(error.id);
    expect(calls.find((c) => c.method === "POST")?.body).toEqual({ kind: "group", name: "staff" });
  });

  test("a nested group unfolds to its own members", async () => {
    serve({
      "GET /api/directory/groups/staff": () => json(200, group("staff", [{ id: "g-sales", kind: "group", name: "sales", dn: "CN=sales,OU=corp,DC=plat,DC=local" }])),
      "GET /api/directory/groups/sales": () => json(200, group("sales", [{ id: "u-alice", kind: "user", name: "alice", dn: "CN=alice,OU=corp,DC=plat,DC=local" }])),
      "GET /api/directory/users": () => json(200, { items: [] }),
      "GET /api/directory/groups": () => json(200, { items: [] }),
    });
    wrap(<GroupPage params={{ name: "staff" }} />);
    expect(await screen.findByRole("link", { name: "alice" })).toBeTruthy();
  });
});

describe("the desk surface", () => {
  const payload: A2uiMessages = [
    ...(template as A2uiMessages),
    {
      version: "1.0",
      updateDataModel: {
        surfaceId: "desk",
        path: "/",
        value: {
          computer: "PC-042",
          user: "carol",
          steps: [
            { stage: "installed", allowed: ["*"], modules: ["directory", "pingpong"], shown: "directory, pingpong", source: "Platform:Modules" },
            { stage: "computer", allowed: ["*"], modules: ["directory", "pingpong"], shown: "directory, pingpong", source: "policy baseline at corp" },
            { stage: "user", allowed: ["directory"], modules: ["directory"], shown: "directory", source: "policy sales-desk at corp/sales" },
          ],
          usable: ["directory"],
        },
      },
    },
  ];

  test("is a valid A2UI v1.0 payload for the basic catalog", () => {
    expect(() => validatePayload([basicCatalog as never], payload)).not.toThrow();
  });

  test("renders: the title and one row per step with its source", async () => {
    const { container } = render(<A2uiView messages={payload} />);
    expect(await screen.findByText("What this desk shows")).toBeTruthy();
    const items = container.querySelectorAll('[role="listitem"]');
    expect(items).toHaveLength(3);
    expect(within(items[2] as HTMLElement).getByText("policy sales-desk at corp/sales")).toBeTruthy();
  });
});

describe("helpers", () => {
  test("the OU tree hangs each OU under its parent", () => {
    const ou = (path: string, parent: string) => ({ id: path, path, name: path.split("/").pop() ?? "", parent, dn: "", description: "", createdAt: "" });
    const root = ouTree([ou("corp/sales", "corp"), ou("", ""), ou("corp", ""), ou("corp/it", "corp")]);
    expect(root?.children.map((c) => c.ou.path)).toEqual(["corp"]);
    expect(root?.children[0]?.children.map((c) => c.ou.path)).toEqual(["corp/it", "corp/sales"]);
  });

  test("policy settings leave out what is not set and split apps on commas", () => {
    expect(settingsOf({ name: "p", minPasswordLength: "12", screenLockMinutes: "", usbStorage: "deny", wallpaper: " ", apps: "directory, pingpong" })).toEqual({
      minPasswordLength: 12,
      usbStorage: false,
      apps: ["directory", "pingpong"],
    });
  });

  test("shell quoting keeps plat commands copyable", () => {
    expect(shellQuote("corp/sales")).toBe("corp/sales");
    expect(shellQuote("")).toBe("''");
    expect(shellQuote("Windows 11")).toBe("'Windows 11'");
    expect(shellQuote("*")).toBe("'*'");
  });
});
