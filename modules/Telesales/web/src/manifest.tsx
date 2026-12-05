import { defineModule, plural } from "@plat/ui";
import type { Panel as PanelData } from "./api.ts";
import { Audit } from "./Audit.tsx";
import { Campaigns } from "./Campaigns.tsx";
import { Desk } from "./Desk.tsx";
import { Leads } from "./Leads.tsx";
import { Panel } from "./Panel.tsx";

export default defineModule({
  name: "telesales",
  title: "Telesales",
  summary: "Agents take the next lead, call it themselves and log the outcome.",
  routes: [
    { path: "", title: "Agent desk", Page: Desk },
    { path: "leads", title: "Leads", Page: Leads },
    { path: "campaigns", title: "Campaigns", Page: Campaigns },
    { path: "panel", title: "Panel", Page: Panel },
    { path: "audit", title: "Audit", Page: Audit },
  ],
  lamp: {
    path: "/api/telesales/panel",
    topics: ["calls"],
    count: (data) => (data as PanelData).callbacksDue,
    label: (count) => `${plural(count, "callback", "callbacks")} due today`,
  },
});
