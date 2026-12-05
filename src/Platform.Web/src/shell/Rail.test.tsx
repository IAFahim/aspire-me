import { describe, expect, test } from "vitest";
import { render, screen } from "@testing-library/react";
import { Lamp } from "../ui/components.tsx";
import { compiledModules } from "./modules.ts";
import { jacksOf, Rail } from "./Rail.tsx";

describe("the rail of jacks", () => {
  test("a running module is a link with a lit lamp and a count", () => {
    const jacks = jacksOf(compiledModules, ["pingpong"], []);
    render(<Rail jacks={jacks} counts={{ pingpong: 239 }} open={undefined} />);
    const link = screen.getByRole("link", { name: /Ping pong/ });
    expect(link.getAttribute("href")).toBe("/pingpong");
    expect(link.textContent).toContain("239");
    expect(link.textContent).toContain("239 new hits since you last looked");
  });

  test("a module the platform does not run is dimmed, with its reason and source, and is not a link", () => {
    const jacks = jacksOf(compiledModules, [], [{ module: "pingpong", reason: "Not installed on this host.", source: "Platform:Modules" }]);
    render(<Rail jacks={jacks} counts={{}} open={undefined} />);
    expect(screen.queryByRole("link", { name: /Ping pong/ })).toBeNull();
    expect(screen.getByText("Not installed on this host.")).toBeTruthy();
    expect(screen.getByText("Platform:Modules")).toBeTruthy();
  });

  test("running modules come before hidden ones, and hidden modules without pages still show", () => {
    const jacks = jacksOf(compiledModules, ["pingpong"], [
      { module: "zeta", reason: "Not built.", source: "Platform:Modules" },
      { module: "office", reason: "Not in your apps.", source: "OU=Sales" },
    ]);
    expect(jacks.map((j) => [j.name, j.hidden === undefined, j.manifest !== undefined])).toEqual([
      ["pingpong", true, true],
      ["office", false, true],
      ["zeta", false, false],
    ]);
  });
});

describe("a lamp", () => {
  test("pulses once when its count rises, not when it first lights or falls", () => {
    const { container, rerender } = render(<Lamp count={undefined} colour="red" label="x" />);
    rerender(<Lamp count={5} colour="red" label="x" />);
    expect(container.querySelectorAll(".lamp-pulse")).toHaveLength(0);
    rerender(<Lamp count={7} colour="red" label="x" />);
    const first = container.querySelector(".lamp-pulse");
    expect(first).not.toBeNull();
    rerender(<Lamp count={6} colour="red" label="x" />);
    expect(container.querySelector(".lamp-pulse")).toBe(first);
  });

  test("is dark at zero and has no live region", () => {
    const { container } = render(<Lamp count={0} colour="red" label="Nothing waiting" />);
    expect(container.querySelector(".lamp-lit")).toBeNull();
    expect(container.querySelector("[aria-live]")).toBeNull();
  });
});
