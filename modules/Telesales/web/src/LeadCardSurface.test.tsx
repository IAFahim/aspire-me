import { describe, expect, test } from "vitest";
import { render, screen } from "@testing-library/react";
import { validatePayload } from "@a2ui/agent";
import { basicCatalog } from "@a2ui/web_core/catalogs/basic/v1";
import template from "../../Telesales.Mcp/lead-card.a2ui.json";
import { A2uiView, type A2uiMessages } from "../../../../src/Platform.Web/src/a2ui/A2uiView.tsx";

const payload = (value: Record<string, unknown>): A2uiMessages => [
  ...(template as A2uiMessages),
  { version: "1.0", updateDataModel: { surfaceId: "lead-card", path: "/", value } },
];

const telephony = "No telephony: dial is a timer and an outcome form. Call the number yourself, then log the outcome.";

const held = payload({
  agent: "bob",
  holding: true,
  headline: "Ada Byron",
  campaign: "Spring renewals",
  company: "Analytical Ltd",
  phone: "+44 20 7946 0001",
  status: "callback",
  leaseUntil: "2026-12-05T12:00:43.752152+00:00",
  lead: "01a24609-9d58-7333-a467-2f2a56ec79a5",
  history: [{ at: "2026-12-05T11:49:27.922662+00:00", agent: "alice", outcome: "callback", seconds: 95, notes: "Busy, call back in a minute" }],
  telephony,
});

const empty = payload({ agent: "bob", holding: false, headline: "No lead held. Take the next one.", campaign: null, company: null, phone: null, status: null, leaseUntil: null, lead: null, history: [], telephony });

describe("the Telesales lead-card surface", () => {
  test("is a valid A2UI v1.0 payload for the basic catalog, held or empty", () => {
    expect(() => validatePayload([basicCatalog as never], held)).not.toThrow();
    expect(() => validatePayload([basicCatalog as never], empty)).not.toThrow();
  });

  test("the web renderer draws it", async () => {
    render(<A2uiView messages={held} />);
    expect(await screen.findByText("Ada Byron")).toBeTruthy();
    expect(screen.queryByText(/could not be drawn/)).toBeNull();
  });
});
