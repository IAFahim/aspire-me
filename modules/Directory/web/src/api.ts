import type { Wiring, WiringCall, WiringTable } from "@plat/ui";

// Hand-written to match the JSON of modules/Directory/Directory.Core/Records.cs: camelCase; an unset value comes as null
// (and may be left out), so optional fields are typed `?: T | null`.

export interface OrgUnit {
  id: string;
  path: string;
  name: string;
  parent: string;
  dn: string;
  description: string;
  createdAt: string;
}

export interface User {
  id: string;
  account: string;
  displayName: string;
  mail?: string | null;
  ou: string;
  dn: string;
  enabled: boolean;
  lockedUntil?: string | null;
  createdAt: string;
}

export interface UserDetail {
  user: User;
  memberOf: string[];
  groups: string[];
  roles: string[];
}

export interface Group {
  id: string;
  name: string;
  ou: string;
  dn: string;
  description: string;
  createdAt: string;
}

export type MemberKind = "user" | "group";

export interface Member {
  id: string;
  kind: MemberKind;
  name: string;
  dn: string;
}

export interface GroupDetail {
  group: Group;
  members: Member[];
  roles: string[];
}

export interface Computer {
  id: string;
  name: string;
  os: string;
  ou: string;
  dn: string;
  joinedAt: string;
  lastLogon?: string | null;
  lastUser?: string | null;
}

export interface Joined {
  computer: Computer;
  secret: string;
}

export interface PolicySettings {
  minPasswordLength?: number | null;
  screenLockMinutes?: number | null;
  usbStorage?: boolean | null;
  wallpaper?: string | null;
  apps?: string[] | null;
}

export interface Policy {
  id: string;
  name: string;
  settings: PolicySettings;
  links: string[];
  createdAt: string;
}

export interface Sourced<T> {
  value: T;
  ou: string;
  policy: string;
}

export interface Effective {
  kind: "user" | "computer";
  name: string;
  ou: string;
  minPasswordLength?: Sourced<number> | null;
  screenLockMinutes?: Sourced<number> | null;
  usbStorage?: Sourced<boolean> | null;
  wallpaper?: Sourced<string> | null;
  apps?: Sourced<string[]> | null;
}

export type DeskStage = "installed" | "computer" | "user";

export interface DeskStep {
  stage: DeskStage;
  allowed: string[];
  modules: string[];
  shown: string;
  source: string;
}

export interface Desk {
  computer: string;
  user: string;
  steps: DeskStep[];
  usable: string[];
}

export interface AuditEntry {
  id: string;
  at: string;
  actor: string;
  action: string;
  subject: string;
  ok: boolean;
}

export interface Items<T> {
  items: T[];
}

export interface AuditLog {
  entries: AuditEntry[];
}

export const module = "directory";
export const everything = "*";
export const defaultMinPasswordLength = 8;

export const watchOus = { module, topics: ["ous"] } as const;
export const watchUsers = { module, topics: ["users"] } as const;
export const watchGroups = { module, topics: ["groups"] } as const;
export const watchComputers = { module, topics: ["computers"] } as const;
export const watchPolicies = { module, topics: ["policies", "ous"] } as const;
export const watchAll = { module, topics: ["ous", "users", "groups", "computers", "policies"] } as const;

const api = "/api/directory";
const seg = (value: string) => encodeURIComponent(value);

export const paths = {
  ous: `${api}/ous`,
  ou: (path: string) => `${api}/ous?path=${seg(path)}`,
  users: (ou?: string) => (ou === undefined ? `${api}/users` : `${api}/users?ou=${seg(ou)}`),
  user: (account: string) => `${api}/users/${seg(account)}`,
  password: (account: string) => `${api}/users/${seg(account)}/password`,
  userAction: (account: string, action: "enable" | "disable" | "unlock") => `${api}/users/${seg(account)}/${action}`,
  groups: `${api}/groups`,
  group: (name: string) => `${api}/groups/${seg(name)}`,
  members: (group: string) => `${api}/groups/${seg(group)}/members`,
  member: (group: string, kind: MemberKind, name: string) => `${api}/groups/${seg(group)}/members/${kind}/${seg(name)}`,
  role: (group: string, role: string) => `${api}/groups/${seg(group)}/roles/${seg(role)}`,
  computers: `${api}/computers`,
  computer: (name: string) => `${api}/computers/${seg(name)}`,
  policies: `${api}/policies`,
  policy: (name: string) => `${api}/policies/${seg(name)}`,
  links: (policy: string, ou: string) => `${api}/policies/${seg(policy)}/links?ou=${seg(ou)}`,
  effective: (kind: "user" | "computer", name: string) => `${api}/effective/${kind}/${seg(name)}`,
  desk: (computer: string, user: string) => `${api}/desk/${seg(computer)}/${seg(user)}`,
  agentDesk: (computer: string, user: string) => `${api}/agent/desk?computer=${seg(computer)}&user=${seg(user)}`,
  audit: (limit: number) => `${api}/audit?limit=${limit}`,
};

export const pages = {
  tree: (ou?: string) => (ou === undefined || ou === "" ? "/directory" : `/directory?ou=${seg(ou)}`),
  user: (account: string) => `/directory/users/${seg(account)}`,
  groups: "/directory/groups",
  group: (name: string) => `/directory/groups/${seg(name)}`,
  computers: "/directory/computers",
  computer: (name: string) => `/directory/computers/${seg(name)}`,
  policies: "/directory/policies",
  desk: (computer?: string, user?: string) => {
    const search = new URLSearchParams();
    if (computer !== undefined && computer !== "") search.set("computer", computer);
    if (user !== undefined && user !== "") search.set("user", user);
    const query = search.toString();
    return query === "" ? "/directory/desk" : `/directory/desk?${query}`;
  },
  audit: "/directory/audit",
};

/** The domain root has the path "", shown as "(domain)" like the CLI does. */
export const ouLabel = (path: string) => (path === "" ? "(domain)" : path);

export function isLocked(user: Pick<User, "lockedUntil">, now: Date = new Date()): boolean {
  return user.lockedUntil != null && new Date(user.lockedUntil).getTime() > now.getTime();
}

export function lockedCount(list: Items<User>, now: Date = new Date()): number {
  return list.items.filter((u) => isLocked(u, now)).length;
}

export type UserState = "enabled" | "disabled" | "locked";

export function stateOf(user: User, now: Date = new Date()): UserState {
  if (!user.enabled) return "disabled";
  return isLocked(user, now) ? "locked" : "enabled";
}

export function shellQuote(value: string): string {
  if (value === "") return "''";
  return /^[A-Za-z0-9_./:=@,-]+$/.test(value) ? value : `'${value.replaceAll("'", `'\\''`)}'`;
}

/** "policy baseline at corp" for a sourced setting, "default" when nothing sets it: the same words the API uses. */
export function sourceOf(setting: Sourced<unknown> | null | undefined): string {
  return setting == null ? "default" : `policy ${setting.policy} at ${ouLabel(setting.ou)}`;
}

export interface OuNode {
  ou: OrgUnit;
  children: OuNode[];
}

export function ouTree(ous: readonly OrgUnit[]): OuNode | undefined {
  const nodes = new Map(ous.map((ou) => [ou.path, { ou, children: [] as OuNode[] }]));
  let root: OuNode | undefined;
  for (const node of [...nodes.values()].sort((a, b) => a.ou.path.localeCompare(b.ou.path))) {
    if (node.ou.path === "") root = node;
    else nodes.get(node.ou.parent)?.children.push(node);
  }
  return root;
}

export const chain = (path: string): string[] => {
  const parts = path === "" ? [] : path.split("/");
  return parts.map((_, i) => parts.slice(0, i + 1).join("/"));
};

const tables = {
  ous: { database: "directory", table: "ous", note: "One row per OU, keyed by path; the domain root is the path ''. The DN is worked out from the path." },
  users: {
    database: "directory",
    table: "users",
    note: "Accounts with their OU, enabled flag, PBKDF2 hash and the lockout state (failures, first_failure, locked_until).",
  },
  groups: { database: "directory", table: "groups", note: "Security groups and the OU each sits in." },
  memberships: {
    database: "directory",
    table: "memberships",
    note: "Direct members: member_user or member_group. Nesting is followed upward from here; cycles are refused on insert.",
  },
  grants: { database: "directory", table: "grants", note: "Roles a group grants to everyone it reaches, transitively." },
  computers: { database: "directory", table: "computers", note: "Joined computers: OU, OS, the SHA-256 of the machine secret, last logon and last user." },
  policies: { database: "directory", table: "policies", note: "Each policy's settings; a NULL column means the policy does not set it." },
  links: { database: "directory", table: "policy_links", note: "Which policy is linked to which OU, in link order. Deeper OUs win; at one OU the earliest link wins." },
  audit: { database: "directory", table: "audit.events", note: "Sign-ins, logons, joins, tokens and every change. The app login may only INSERT and SELECT here." },
} satisfies Record<string, WiringTable>;

const read = (label: string, plat: string, path: string): WiringCall => ({ label, plat, http: { method: "GET", path } });

export function treeWiring(ou: string, child: string, description: string): Wiring {
  const newPath = child.trim() === "" ? (ou === "" ? "new-ou" : `${ou}/new-ou`) : ou === "" ? child.trim() : `${ou}/${child.trim()}`;
  const d = description.trim();
  return {
    calls: [
      read("List the OUs", "plat directory ous list", paths.ous),
      read("Users in this OU", `plat directory users list --ou ${shellQuote(ou)}`, paths.users(ou)),
      read("Groups (filtered to this OU here)", "plat directory groups list", paths.groups),
      read("Computers (filtered to this OU here)", "plat directory computers list", paths.computers),
      read("Policies and their links", "plat directory policies list", paths.policies),
      {
        label: "Add an OU",
        plat: `plat directory ous add ${shellQuote(newPath)}${d === "" ? "" : ` -d ${shellQuote(d)}`}`,
        http: { method: "POST", path: paths.ous, body: d === "" ? { path: newPath } : { path: newPath, description: d } },
      },
      ...(ou === "" ? [] : [{ label: "Remove this OU", plat: `plat directory ous remove ${shellQuote(ou)}`, http: { method: "DELETE" as const, path: paths.ou(ou) } }]),
    ],
    tables: [tables.ous, tables.users, tables.groups, tables.computers, tables.policies, tables.links],
  };
}

export function userWiring(account: string): Wiring {
  const a = shellQuote(account);
  return {
    calls: [
      read("Read the user", `plat directory users show ${a}`, paths.user(account)),
      read("Effective user policy", `plat directory policies effective user ${a}`, paths.effective("user", account)),
      { label: "Enable", plat: `plat directory users enable ${a}`, http: { method: "POST", path: paths.userAction(account, "enable") } },
      { label: "Disable", plat: `plat directory users disable ${a}`, http: { method: "POST", path: paths.userAction(account, "disable") } },
      { label: "Unlock", plat: `plat directory users unlock ${a}`, http: { method: "POST", path: paths.userAction(account, "unlock") } },
      {
        label: "Set the password",
        plat: `plat directory users password ${a}   # reads it from the terminal`,
        http: { method: "PUT", path: paths.password(account), body: { password: "…" } },
      },
    ],
    tables: [tables.users, tables.memberships, tables.grants, tables.policies, tables.links, tables.audit],
  };
}

export function groupsWiring(name: string, ou: string, description: string): Wiring {
  const n = name.trim() === "" ? "new-group" : name.trim();
  const body: Record<string, string> = { name: n };
  if (ou !== "") body["ou"] = ou;
  if (description.trim() !== "") body["description"] = description.trim();
  return {
    calls: [
      read("List the groups", "plat directory groups list", paths.groups),
      {
        label: "Add a group",
        plat: `plat directory groups add ${shellQuote(n)}${ou === "" ? "" : ` --ou ${shellQuote(ou)}`}${description.trim() === "" ? "" : ` -d ${shellQuote(description.trim())}`}`,
        http: { method: "POST", path: paths.groups, body },
      },
    ],
    tables: [tables.groups, tables.memberships, tables.grants],
  };
}

export function groupWiring(group: string, kind: MemberKind, member: string, role: string): Wiring {
  const g = shellQuote(group);
  const m = member.trim() === "" ? (kind === "group" ? "other-group" : "alice") : member.trim();
  const r = role.trim() === "" ? "pingpong.player" : role.trim();
  const flag = kind === "group" ? " --group" : "";
  return {
    calls: [
      read("Read the group", `plat directory groups show ${g}`, paths.group(group)),
      { label: "Add a member", plat: `plat directory groups add-member ${g} ${shellQuote(m)}${flag}`, http: { method: "POST", path: paths.members(group), body: { kind, name: m } } },
      { label: "Remove a member", plat: `plat directory groups remove-member ${g} ${shellQuote(m)}${flag}`, http: { method: "DELETE", path: paths.member(group, kind, m) } },
      { label: "Grant a role", plat: `plat directory groups grant ${g} ${shellQuote(r)}`, http: { method: "POST", path: paths.role(group, r) } },
      { label: "Revoke a role", plat: `plat directory groups revoke ${g} ${shellQuote(r)}`, http: { method: "DELETE", path: paths.role(group, r) } },
    ],
    tables: [tables.groups, tables.memberships, tables.grants, tables.audit],
  };
}

export function computersWiring(name: string, os: string, ou: string): Wiring {
  const n = name.trim() === "" ? "PC-042" : name.trim().toUpperCase();
  const body: Record<string, string> = { name: n };
  if (os.trim() !== "") body["os"] = os.trim();
  if (ou !== "") body["ou"] = ou;
  return {
    calls: [
      read("List the computers", "plat directory computers list", paths.computers),
      {
        label: "Join a computer",
        plat: `plat directory join ${shellQuote(n)}${ou === "" ? "" : ` --ou ${shellQuote(ou)}`}${os.trim() === "" ? "" : ` --os ${shellQuote(os.trim())}`}`,
        http: { method: "POST", path: paths.computers, body },
      },
    ],
    tables: [tables.computers, tables.audit],
  };
}

export function computerWiring(name: string, user: string): Wiring {
  const n = shellQuote(name);
  return {
    calls: [
      read("Read the computer", `plat directory computers show ${n}`, paths.computer(name)),
      read("Effective computer policy", `plat directory policies effective computer ${n}`, paths.effective("computer", name)),
      ...(user === "" ? [] : [read("Its last user's desk", `plat directory desk ${n} ${shellQuote(user)}`, paths.desk(name, user))]),
    ],
    tables: [tables.computers, tables.policies, tables.links],
  };
}

export function settingsFlags(settings: PolicySettings): string {
  const flags: string[] = [];
  if (settings.minPasswordLength != null) flags.push(`--min-password-length ${settings.minPasswordLength}`);
  if (settings.screenLockMinutes != null) flags.push(`--screen-lock-minutes ${settings.screenLockMinutes}`);
  if (settings.usbStorage != null) flags.push(`--usb-storage ${settings.usbStorage ? "allow" : "deny"}`);
  if (settings.wallpaper != null) flags.push(`--wallpaper ${shellQuote(settings.wallpaper)}`);
  if (settings.apps != null) flags.push(`--apps ${shellQuote(settings.apps.join(","))}`);
  return flags.length === 0 ? "" : ` ${flags.join(" ")}`;
}

export function policiesWiring(name: string, settings: PolicySettings, policy: string, ou: string): Wiring {
  const n = name.trim() === "" ? "baseline" : name.trim().toLowerCase();
  const p = policy === "" ? "baseline" : policy;
  return {
    calls: [
      read("List the policies", "plat directory policies list", paths.policies),
      { label: "Set a policy", plat: `plat directory policies set ${shellQuote(n)}${settingsFlags(settings)}`, http: { method: "PUT", path: paths.policy(n), body: settings } },
      { label: "Link to an OU", plat: `plat directory policies link ${shellQuote(p)} ${shellQuote(ou)}`, http: { method: "POST", path: paths.links(p, ou) } },
      { label: "Unlink from an OU", plat: `plat directory policies unlink ${shellQuote(p)} ${shellQuote(ou)}`, http: { method: "DELETE", path: paths.links(p, ou) } },
    ],
    tables: [tables.policies, tables.links, tables.audit],
  };
}

export function deskWiring(computer: string, user: string): Wiring {
  const c = computer === "" ? "PC-042" : computer;
  const u = user === "" ? "alice" : user;
  return {
    calls: [
      read("Computers to pick from", "plat directory computers list", paths.computers),
      read("Users to pick from", "plat directory users list", paths.users()),
      read("The desk funnel", `plat directory desk ${shellQuote(c)} ${shellQuote(u)}`, paths.desk(c, u)),
      read("Where the PC's apps come from", `plat directory policies effective computer ${shellQuote(c)}`, paths.effective("computer", c)),
      read("Where the user's apps come from", `plat directory policies effective user ${shellQuote(u)}`, paths.effective("user", u)),
      read("The agent's view of it", "plat mcp  (tool directory_desk)", paths.agentDesk(c, u)),
    ],
    tables: [tables.computers, tables.users, tables.policies, tables.links],
  };
}

export function auditWiring(limit: number): Wiring {
  return {
    calls: [read("Newest audit events", `plat directory audit -n ${limit}`, paths.audit(limit))],
    tables: [tables.audit],
  };
}
