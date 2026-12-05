import { describe, expect, test } from "vitest";
import { ProblemError, fieldErrors, formError, readProblem, type ProblemDetails } from "./problem.ts";

const rally: ProblemDetails = {
  type: "https://plat.local/problems/range",
  title: "Hits must be between 1 and 1000.",
  status: 400,
  errors: { hits: ["Hits must be between 1 and 1000."] },
  codes: { hits: ["range"] },
};

describe("problem details to field errors", () => {
  test("each field gets its messages", () => {
    expect(fieldErrors(rally)).toEqual({ hits: "Hits must be between 1 and 1000." });
  });

  test("several messages for one field are joined", () => {
    expect(fieldErrors({ errors: { message: ["Too long.", "Not allowed."] } })).toEqual({ message: "Too long. Not allowed." });
  });

  test("fields the form does not show go to the form", () => {
    const problem: ProblemDetails = {
      title: "Player names are 1 to 64 characters.",
      errors: { player: ["Player names are 1 to 64 characters."], hits: ["Hits must be between 1 and 1000."] },
    };
    expect(fieldErrors(problem, ["hits"])).toEqual({ "": "Player names are 1 to 64 characters.", hits: "Hits must be between 1 and 1000." });
    expect(formError(problem, ["hits"])).toBe("Player names are 1 to 64 characters.");
  });

  test("a problem with no field errors shows its detail, then its title", () => {
    expect(formError({ title: "Not allowed", detail: "Needs pingpong.admin." }, [])).toBe("Needs pingpong.admin.");
    expect(formError({ title: "Not allowed" }, [])).toBe("Not allowed");
  });

  test("a problem placed entirely on fields has no form error", () => {
    expect(formError(rally, ["hits"])).toBeUndefined();
  });

  test("malformed errors are ignored", () => {
    expect(fieldErrors({ errors: { hits: "oops" as unknown as string[], ok: [] } })).toEqual({});
  });

  test("a response becomes a ProblemError with its fields", async () => {
    const response = new Response(JSON.stringify(rally), { status: 400, headers: { "content-type": "application/problem+json" } });
    const error = new ProblemError(400, await readProblem(response));
    expect(error.message).toBe("Hits must be between 1 and 1000.");
    expect(error.fields).toEqual({ hits: "Hits must be between 1 and 1000." });
  });

  test("a body that is not JSON still gives a problem", async () => {
    const problem = await readProblem(new Response("gateway down", { status: 502, statusText: "Bad Gateway" }));
    expect(problem).toEqual({ status: 502, title: "Bad Gateway" });
  });
});
