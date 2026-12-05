import type { Wiring, WiringTable } from "@plat/ui";

export type LeadStatus = "new" | "contacted" | "callback" | "won" | "lost";
export type Outcome = "no-answer" | "connected" | "callback" | "won" | "lost";

export const statuses: readonly LeadStatus[] = ["new", "contacted", "callback", "won", "lost"];
export const outcomes: readonly Outcome[] = ["no-answer", "connected", "callback", "won", "lost"];

export interface Campaign {
  id: string;
  name: string;
  active: boolean;
  createdAt: string;
}

export interface Lead {
  id: string;
  campaign: string;
  name: string;
  company: string | null;
  phone: string;
  status: LeadStatus;
  callbackAt: string | null;
  heldBy: string | null;
  leaseUntil: string | null;
  lastCalledAt: string | null;
  createdAt: string;
}

export interface Call {
  id: string;
  lead: string;
  agent: string;
  outcome: Outcome;
  seconds: number;
  notes: string | null;
  callbackAt: string | null;
  at: string;
}

export interface CallLogged {
  call: Call;
  lead: Lead;
}

export interface AuditEntry {
  id: string;
  actor: string;
  asAgent: string;
  action: string;
  subject: string | null;
  at: string;
}

export interface CampaignList {
  campaigns: Campaign[];
}

export interface LeadList {
  leads: Lead[];
  next: string | null;
}

export interface AuditList {
  entries: AuditEntry[];
  next: string | null;
}

export interface CardCall {
  at: string;
  agent: string;
  outcome: Outcome;
  seconds: number;
  notes: string | null;
}

export interface LeadCard {
  agent: string;
  holding: boolean;
  headline: string;
  campaign: string | null;
  company: string | null;
  phone: string | null;
  status: LeadStatus | null;
  leaseUntil: string | null;
  lead: string | null;
  history: CardCall[];
  telephony: string;
}

export interface AgentRow {
  agent: string;
  calls: number;
  connects: number;
  wins: number;
  talkSeconds: number;
  conversion: number;
}

export interface Panel {
  day: string;
  calls: number;
  connects: number;
  wins: number;
  conversion: number;
  callbacksDue: number;
  talkSeconds: number;
  agents: AgentRow[];
  perHour: number[];
}

export interface CampaignBody {
  name: string;
  active: boolean;
}

export interface LeadBody {
  campaign?: string;
  name: string;
  company: string | null;
  phone: string;
}

export interface CallBody {
  lead: string;
  outcome: Outcome;
  seconds: number;
  notes: string | null;
  callbackAt: string | null;
}

export const module = "telesales";
export const root = "/api/telesales";
export const watchLeads = { module, topics: ["leads", "calls"] } as const;
export const watchCampaigns = { module, topics: ["campaigns"] } as const;
export const watchCalls = { module, topics: ["calls"] } as const;

export const outcomeText: Readonly<Record<Outcome, string>> = {
  "no-answer": "No answer",
  connected: "Connected",
  callback: "Call back",
  won: "Won",
  lost: "Lost",
};

export const statusText: Readonly<Record<LeadStatus, string>> = {
  new: "New",
  contacted: "Contacted",
  callback: "Callback",
  won: "Won",
  lost: "Lost",
};

export function query(params: Readonly<Record<string, string | null | undefined>>): string {
  const search = new URLSearchParams();
  for (const [key, value] of Object.entries(params)) {
    if (value !== null && value !== undefined && value !== "") search.set(key, value);
  }
  const text = search.toString();
  return text === "" ? "" : `?${text}`;
}

export const cardPath = (agent: string | null) => `${root}/agent/card${query({ agent })}`;
export const leadCardPath = (agent: string | null) => `${root}/agent/lead-card${query({ agent })}`;
export const nextPath = (agent: string | null, campaign: string | null) => `${root}/agent/next${query({ agent, campaign })}`;
export const callsPath = (agent: string | null) => `${root}/calls${query({ agent })}`;
export const campaignsPath = `${root}/campaigns`;
export const campaignPath = (id: string) => `${root}/campaigns/${encodeURIComponent(id)}`;
export const leadsPath = (campaign: string | null, status: string | null, after: string | null, limit?: number) =>
  `${root}/leads${query({ campaign, status, after, limit: limit === undefined ? null : String(limit) })}`;
export const leadPath = (id: string) => `${root}/leads/${encodeURIComponent(id)}`;
export const panelPath = (day: string | null) => `${root}/panel${query({ day })}`;
export const auditPath = (after: string | null, limit: number) => `${root}/audit${query({ after, limit: String(limit) })}`;

export function shellQuote(value: string): string {
  return /^[A-Za-z0-9_./:=@+-]+$/.test(value) ? value : `'${value.replaceAll("'", `'\\''`)}'`;
}

const flag = (name: string, value: string | null | undefined) => (value === null || value === undefined || value === "" ? "" : ` --${name} ${shellQuote(value)}`);

export function utcDay(now: Date = new Date()): string {
  return now.toISOString().slice(0, 10);
}

export function isDay(value: string | null): value is string {
  if (value === null || !/^\d{4}-\d{2}-\d{2}$/.test(value)) return false;
  const date = new Date(`${value}T00:00:00Z`);
  return !Number.isNaN(date.getTime()) && date.toISOString().slice(0, 10) === value;
}

export function wholeSeconds(text: string): number | undefined {
  const trimmed = text.trim();
  if (trimmed === "") return 0;
  const value = Number(trimmed);
  return Number.isInteger(value) ? value : undefined;
}

export function localToIso(local: string): string | null {
  if (local.trim() === "") return null;
  const date = new Date(local);
  return Number.isNaN(date.getTime()) ? null : date.toISOString();
}

export function clock(seconds: number): string {
  const s = Math.max(0, Math.floor(seconds));
  const h = Math.floor(s / 3600);
  const m = Math.floor((s % 3600) / 60);
  const rest = String(s % 60).padStart(2, "0");
  return h > 0 ? `${h}:${String(m).padStart(2, "0")}:${rest}` : `${m}:${rest}`;
}

const tables = {
  campaigns: { database: "telesales", table: "campaigns", note: "One row per campaign: its unique name and whether agents get its leads." },
  leads: {
    database: "telesales",
    table: "leads",
    note: "One row per lead: contact, status, callback time and the lease (held_by, lease_until) that next writes with FOR UPDATE SKIP LOCKED.",
  },
  calls: { database: "telesales", table: "calls", note: "One row per logged call: agent, outcome, seconds, notes and callback time." },
  audit: { database: "telesales", table: "acting_audit", note: "Append-only: one row each time someone acts as another agent. Even telesales_app cannot change or delete it." },
} satisfies Record<string, WiringTable>;

export function deskWiring(agent: string | null, campaign: string | null, lead: string | null, call: Partial<CallBody>): Wiring {
  const leadArg = lead === null ? "<lead>" : lead;
  const body = { lead: leadArg, outcome: call.outcome ?? "connected", seconds: call.seconds ?? 0, notes: call.notes ?? null, callbackAt: call.callbackAt ?? null };
  return {
    calls: [
      { label: "Read the lead you hold", plat: `plat telesales leads card${flag("agent", agent)}`, http: { method: "GET", path: cardPath(agent) } },
      { label: "Take the next lead", plat: `plat telesales leads next${flag("campaign", campaign)}${flag("agent", agent)}`, http: { method: "POST", path: nextPath(agent, campaign) } },
      {
        label: "Log the call",
        plat: `plat telesales calls log ${leadArg} --outcome ${body.outcome} --seconds ${body.seconds}${flag("notes", body.notes)}${flag("callback", body.callbackAt)}${flag("agent", agent)}`,
        http: { method: "POST", path: callsPath(agent), body },
      },
      { label: "Campaigns to pick from", plat: "plat telesales campaigns list", http: { method: "GET", path: campaignsPath } },
      { label: "The agent's view of it", plat: "plat mcp  (tool telesales_lead_card)", http: { method: "GET", path: leadCardPath(agent) } },
    ],
    tables: [tables.leads, tables.calls, tables.campaigns, ...(agent === null ? [] : [tables.audit])],
  };
}

export function leadsWiring(campaign: string | null, status: string | null, after: string | null, edit: Lead | undefined, draft: LeadBody): Wiring {
  const add: LeadBody = { campaign: draft.campaign ?? campaign ?? "<campaign>", name: draft.name, company: draft.company, phone: draft.phone };
  return {
    calls: [
      { label: "List leads", plat: `plat telesales leads list${flag("campaign", campaign)}${flag("status", status)}${flag("after", after)}`, http: { method: "GET", path: leadsPath(campaign, status, after) } },
      {
        label: "Add a lead",
        plat: `plat telesales leads add ${shellQuote(add.name || "<name>")} --campaign ${add.campaign} --phone ${shellQuote(add.phone || "<phone>")}${flag("company", add.company)}`,
        http: { method: "POST", path: leadsPath(null, null, null), body: add },
      },
      ...(edit === undefined
        ? []
        : [
            {
              label: "Edit the lead",
              plat: `plat telesales leads edit ${edit.id} --name ${shellQuote(edit.name)} --phone ${shellQuote(edit.phone)}${flag("company", edit.company)}`,
              http: { method: "PUT" as const, path: leadPath(edit.id), body: { name: edit.name, company: edit.company, phone: edit.phone } },
            },
          ]),
      { label: "Campaign names", plat: "plat telesales campaigns list", http: { method: "GET", path: campaignsPath } },
    ],
    tables: [tables.leads, tables.campaigns],
  };
}

export function campaignsWiring(name: string, active: boolean, target: Campaign | undefined): Wiring {
  return {
    calls: [
      { label: "List campaigns", plat: "plat telesales campaigns list", http: { method: "GET", path: campaignsPath } },
      {
        label: "Add a campaign",
        plat: `plat telesales campaigns add ${shellQuote(name || "<name>")}${active ? "" : " --inactive"}`,
        http: { method: "POST", path: campaignsPath, body: { name: name || "<name>", active } },
      },
      {
        label: "Rename, pause or start one",
        plat: `plat telesales campaigns set ${target?.id ?? "<campaign>"} --name ${shellQuote(target?.name ?? "<name>")}${target === undefined || target.active ? "" : " --inactive"}`,
        http: { method: "PUT", path: target === undefined ? `${campaignsPath}/<campaign>` : campaignPath(target.id), body: { name: target?.name ?? "<name>", active: target?.active ?? true } },
      },
    ],
    tables: [tables.campaigns],
  };
}

export function panelWiring(day: string | null): Wiring {
  return {
    calls: [
      { label: "Read the day's panel", plat: `plat telesales panel${flag("day", day)}`, http: { method: "GET", path: panelPath(day) } },
      { label: "The calls behind it", plat: `plat telesales calls list${flag("day", day)}`, http: { method: "GET", path: `${root}/calls${query({ day })}` } },
      { label: "The agent's view of it", plat: `plat mcp  (tool telesales_panel)`, http: { method: "GET", path: panelPath(day) } },
    ],
    tables: [
      { ...tables.calls, note: "The panel sums this day's calls (UTC) per agent and per hour, with System.Numerics.Vector in Telesales.Core." },
      { ...tables.leads, note: "Callbacks due: leads with status callback whose callback_at is before the end of the day." },
    ],
  };
}

export function auditWiring(limit: number): Wiring {
  return {
    calls: [{ label: "Read the audit, a page at a time", plat: `plat telesales audit --limit ${limit} --after <id>`, http: { method: "GET", path: auditPath("<id>", limit) } }],
    tables: [tables.audit],
  };
}
