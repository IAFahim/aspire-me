import { ProblemError, fieldErrors, formError, plural, useQuery, type FieldErrors, type Wiring, type WiringTable } from "@plat/ui";

// The JSON the Office API returns (Office.Core records, System.Text.Json web defaults: camelCase, nulls written).

export interface Person {
  id: string;
  account: string;
  displayName: string;
  team: string;
  email: string;
  createdAt: string;
}

export interface People {
  items: Person[];
}

export interface NewPerson {
  account: string;
  displayName: string;
  team: string;
  email: string;
}

export interface PersonChange {
  displayName: string | null;
  team: string | null;
  email: string | null;
}

export type LeaveKind = "holiday" | "sick" | "other";
export type LeaveStatus = "pending" | "approved" | "declined";

export interface Leave {
  id: string;
  account: string;
  from: string;
  to: string;
  kind: LeaveKind;
  note: string | null;
  status: LeaveStatus;
  decidedBy: string | null;
  decidedAt: string | null;
  createdAt: string;
}

export interface Leaves {
  items: Leave[];
}

export interface NewLeave {
  account: string;
  from: string;
  to: string;
  kind: LeaveKind;
  note: string | null;
}

export interface Away {
  account: string;
  displayName: string;
  initials: string;
  from: string;
  to: string;
  kind: LeaveKind;
}

export interface OutThisWeek {
  week: string;
  until: string;
  people: Away[];
}

export type AssetKind = "laptop" | "phone";

export interface Asset {
  id: string;
  tag: string;
  kind: AssetKind;
  holder: string | null;
  since: string | null;
  createdAt: string;
}

export interface Assets {
  items: Asset[];
}

export interface NewAsset {
  tag: string;
  kind: AssetKind;
}

export interface Assignment {
  id: string;
  tag: string;
  account: string;
  assignedAt: string;
  returnedAt: string | null;
}

export interface AssetHistory {
  tag: string;
  assignments: Assignment[];
}

// Names, roles and paths.

export const module = "office";
export const roles = { approver: "office.approver", admin: "office.admin" } as const;
export const leaveKinds: readonly LeaveKind[] = ["holiday", "sick", "other"];
export const leaveStatuses: readonly LeaveStatus[] = ["pending", "approved", "declined"];
export const assetKinds: readonly AssetKind[] = ["laptop", "phone"];

export const watchPeople = { module, topics: ["people"] } as const;
export const watchLeave = { module, topics: ["leave"] } as const;
export const watchAssets = { module, topics: ["assets"] } as const;
export const watchPerson = { module, topics: ["people", "leave", "assets"] } as const;

const api = "/api/office";
export const segment = (value: string) => encodeURIComponent(value);

function query(pairs: Record<string, string | null | undefined>): string {
  const given = Object.entries(pairs).flatMap(([k, v]) => (v === null || v === undefined || v === "" ? [] : [`${k}=${encodeURIComponent(v)}`]));
  return given.length === 0 ? "" : `?${given.join("&")}`;
}

export const peoplePath = (team?: string | null) => `${api}/people${query({ team })}`;
export const personPath = (account: string) => `${api}/people/${segment(account)}`;
export const leavePath = (filter: { account?: string | null; status?: string | null } = {}) => `${api}/leave${query({ account: filter.account, status: filter.status })}`;
export const decidePath = (id: string, decision: "approve" | "decline") => `${api}/leave/${segment(id)}/${decision}`;
export const outPath = (week?: string | null) => `${api}/out-this-week${query({ week })}`;
export const agentOutPath = (week?: string | null) => `${api}/agent/out-this-week${query({ week })}`;
export const assetsPath = `${api}/assets`;
export const assetPath = (tag: string) => `${api}/assets/${segment(tag)}`;
export const assignPath = (tag: string, account: string) => `${assetPath(tag)}/assign${query({ account })}`;
export const returnPath = (tag: string) => `${assetPath(tag)}/return`;
export const historyPath = (tag: string) => `${assetPath(tag)}/history`;
export const pendingPath = leavePath({ status: "pending" });

export const personPage = (account: string) => `/office/people/${segment(account)}`;
export const surface = "a2ui://office/out-this-week";

// Who is signed in, from the kernel's /api/platform.

interface PlatformView {
  me: { account: string; operator: boolean; roles: string[] };
}

export interface Me {
  account: string | undefined;
  can: (role: string) => boolean;
  known: boolean;
}

export function useMe(): Me {
  const view = useQuery<PlatformView>("/api/platform");
  const me = view.data?.me;
  return {
    account: me?.account,
    can: (role) => me !== undefined && (me.operator || me.roles.includes(role)),
    known: me !== undefined,
  };
}

// Problems from the API, placed beside their fields.

export interface Outcome {
  fields: FieldErrors;
  form: string | undefined;
}

export const clear: Outcome = { fields: {}, form: undefined };

export function outcomeOf(error: unknown, known: readonly string[]): Outcome {
  if (error instanceof ProblemError) return { fields: fieldErrors(error.problem, known), form: formError(error.problem, known) };
  return { fields: {}, form: "The host did not answer. Check that it runs, then try again." };
}

// Days. The API speaks yyyy-mm-dd; people read them through Intl.

const days = new Intl.DateTimeFormat(undefined, { dateStyle: "medium" });
const weekdays = new Intl.DateTimeFormat(undefined, { weekday: "short", day: "numeric", month: "short" });

export function dayOf(text: string): Date {
  const [y, m, d] = text.split("-").map(Number);
  return new Date(y ?? 1970, (m ?? 1) - 1, d ?? 1);
}

export function isoDay(date: Date): string {
  const pad = (n: number) => String(n).padStart(2, "0");
  return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}`;
}

export const isDay = (text: string | null | undefined): text is string => text != null && /^\d{4}-\d{2}-\d{2}$/.test(text) && !Number.isNaN(dayOf(text).getTime());

export function addDays(text: string, n: number): string {
  const date = dayOf(text);
  date.setDate(date.getDate() + n);
  return isoDay(date);
}

export function mondayOf(text: string): string {
  const date = dayOf(text);
  return addDays(text, -((date.getDay() + 6) % 7));
}

export const formatDay = (text: string) => days.format(dayOf(text));
export const formatOn = (instant: string) => days.format(new Date(instant));
export const formatWeekday = (text: string) => weekdays.format(dayOf(text));

export function formatDays(from: string, to: string): string {
  return from === to ? formatDay(from) : days.formatRange(dayOf(from), dayOf(to));
}

export function dayCount(from: string, to: string): number {
  return Math.round((dayOf(to).getTime() - dayOf(from).getTime()) / 86_400_000) + 1;
}

export const daysLabel = (from: string, to: string) => plural(dayCount(from, to), "day", "days");

export const kindLabel: Record<string, string> = { holiday: "Holiday", sick: "Sick", other: "Other", laptop: "Laptop", phone: "Phone" };
export const statusLabel: Record<string, string> = { pending: "Pending", approved: "Approved", declined: "Declined" };

// The wiring strip: the plat commands and HTTP calls behind each view, and the tables they touch.

export function shellQuote(value: string): string {
  return /^[A-Za-z0-9_./:=@-]+$/.test(value) ? value : `'${value.replaceAll("'", `'\\''`)}'`;
}

const memory = " Held in the host's memory when it runs in Development without a database.";

export const tables = {
  people: { database: "office", table: "people", note: `One row per person: account (never changes), display name, team, email.${memory}` },
  leaves: { database: "office", table: "leaves", note: `One row per leave request: first and last day, kind, note, status, and who decided when.${memory}` },
  assets: { database: "office", table: "assets", note: `One row per laptop or phone: tag and kind.${memory}` },
  assignments: {
    database: "office",
    table: "assignments",
    note: `One row per hand-out: asset, account, when it was assigned and returned. At most one open row per asset.${memory}`,
  },
} satisfies Record<string, WiringTable>;

const opt = (flag: string, value: string | null | undefined) => (value === null || value === undefined || value.trim() === "" ? "" : ` ${flag} ${shellQuote(value.trim())}`);
const orPlaceholder = (value: string, placeholder: string) => (value.trim() === "" ? placeholder : shellQuote(value.trim()));

export function peopleWiring(team: string | null, form: NewPerson, change: { account: string; body: PersonChange } | null): Wiring {
  const calls: Wiring["calls"][number][] = [
    { label: "List people", plat: `plat office people list${opt("--team", team)}`, http: { method: "GET", path: peoplePath(team) } },
    {
      label: "Add a person",
      plat: `plat office people add ${orPlaceholder(form.account, "<account>")} --name ${orPlaceholder(form.displayName, "<name>")} --team ${orPlaceholder(form.team, "<team>")} --email ${orPlaceholder(form.email, "<email>")}`,
      http: { method: "POST", path: peoplePath(), body: form },
    },
  ];
  if (change !== null) {
    calls.push({
      label: "Change the person",
      plat: `plat office people change ${shellQuote(change.account)}${opt("--name", change.body.displayName)}${opt("--team", change.body.team)}${opt("--email", change.body.email)}`,
      http: { method: "PUT", path: personPath(change.account), body: change.body },
    });
  }
  return { calls, tables: [tables.people] };
}

export function personWiring(account: string): Wiring {
  const a = shellQuote(account);
  return {
    calls: [
      { label: "Read the person", plat: `plat office people get ${a}`, http: { method: "GET", path: personPath(account) } },
      { label: "Their leave", plat: `plat office leave list --account ${a}`, http: { method: "GET", path: leavePath({ account }) } },
      { label: "Assets they hold", plat: "plat office assets list", http: { method: "GET", path: assetsPath } },
    ],
    tables: [tables.people, tables.leaves, tables.assets, tables.assignments],
  };
}

export function leaveWiring(status: string | null, week: string | null, form: NewLeave, pending: string | undefined): Wiring {
  const id = pending ?? "<id>";
  const idPath = pending ?? "{id}";
  return {
    calls: [
      { label: "List leave", plat: `plat office leave list${opt("--status", status)}`, http: { method: "GET", path: leavePath({ status }) } },
      {
        label: "Request leave",
        plat: `plat office leave request ${orPlaceholder(form.account, "<account>")} --from ${orPlaceholder(form.from, "<yyyy-mm-dd>")} --to ${orPlaceholder(form.to, "<yyyy-mm-dd>")} --kind ${form.kind}${opt("--note", form.note)}`,
        http: { method: "POST", path: leavePath(), body: form },
      },
      { label: "Approve a request", plat: `plat office leave approve ${id}`, http: { method: "POST", path: `${api}/leave/${idPath}/approve` } },
      { label: "Decline a request", plat: `plat office leave decline ${id}`, http: { method: "POST", path: `${api}/leave/${idPath}/decline` } },
      { label: "Who is out this week", plat: `plat office leave out${opt("--week", week)}`, http: { method: "GET", path: outPath(week) } },
      { label: "The agent's view of it", plat: "plat mcp  (tool office_out_this_week)", http: { method: "GET", path: agentOutPath(week) } },
    ],
    tables: [tables.leaves, tables.people],
  };
}

export function assetsWiring(form: NewAsset, assign: { tag: string; account: string } | null, history: string | null, holding: string | undefined): Wiring {
  const calls: Wiring["calls"][number][] = [
    { label: "List assets", plat: "plat office assets list", http: { method: "GET", path: assetsPath } },
    {
      label: "Add an asset",
      plat: `plat office assets add ${orPlaceholder(form.tag, "<tag>")} --kind ${form.kind}`,
      http: { method: "POST", path: assetsPath, body: form },
    },
  ];
  if (assign !== null) {
    calls.push({
      label: "Assign it",
      plat: `plat office assets assign ${shellQuote(assign.tag)} ${orPlaceholder(assign.account, "<account>")}`,
      http: { method: "POST", path: assignPath(assign.tag, assign.account.trim() === "" ? "{account}" : assign.account.trim()) },
    });
  }
  const back = holding ?? "<tag>";
  calls.push({ label: "Return an asset", plat: `plat office assets return ${holding === undefined ? back : shellQuote(back)}`, http: { method: "POST", path: holding === undefined ? `${api}/assets/{tag}/return` : returnPath(holding) } });
  if (history !== null) {
    calls.push({ label: "Its history", plat: `plat office assets history ${shellQuote(history)}`, http: { method: "GET", path: historyPath(history) } });
  }
  return { calls, tables: [tables.assets, tables.assignments, tables.people] };
}
