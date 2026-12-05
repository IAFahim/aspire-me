import { useId, type ReactNode } from "react";
import { Link, PageHeader, ProblemError, fieldErrors, formError, formatDate, lampColour, useLocation, type FieldErrors } from "@plat/ui";
import { module, ouLabel, pages, sourceOf, type Effective, type OrgUnit, type User, stateOf } from "./api.ts";

export interface Outcome {
  fields: FieldErrors;
  form: string | undefined;
}

export const clear: Outcome = { fields: {}, form: undefined };

export function outcomeOf(error: unknown, known: readonly string[]): Outcome {
  if (error instanceof ProblemError) {
    if (error.status === 403) return { fields: {}, form: `${error.problem.title ?? "Not allowed."} Changes here need the role directory.admin.` };
    return { fields: fieldErrors(error.problem, known), form: formError(error.problem, known) };
  }
  return { fields: {}, form: "The host did not answer. Check that it runs, then try again." };
}

const tabs = [
  { href: "/directory", label: "Tree", match: (p: string) => p === "/directory" || p.startsWith("/directory/users") },
  { href: pages.groups, label: "Groups", match: (p: string) => p.startsWith(pages.groups) },
  { href: pages.computers, label: "Computers", match: (p: string) => p.startsWith(pages.computers) },
  { href: pages.policies, label: "Policies", match: (p: string) => p.startsWith(pages.policies) },
  { href: pages.desk(), label: "Desk", match: (p: string) => p.startsWith("/directory/desk") },
  { href: pages.audit, label: "Audit", match: (p: string) => p.startsWith(pages.audit) },
];

export function DirectoryNav() {
  const { path } = useLocation();
  return (
    <nav aria-label="Directory" className="-mt-3 mb-6">
      <ul className="flex flex-wrap gap-1 text-sm">
        {tabs.map((tab) => {
          const current = tab.match(path);
          return (
            <li key={tab.href}>
              <Link
                href={tab.href}
                aria-current={current ? "page" : undefined}
                className={`block rounded px-3 py-1.5 ${current ? "bg-ink/8 font-semibold" : "text-muted hover:bg-ink/5 hover:text-ink"}`}
              >
                {tab.label}
              </Link>
            </li>
          );
        })}
      </ul>
    </nav>
  );
}

export function Header({ title, eyebrow, children }: { title: ReactNode; eyebrow?: ReactNode | false; children?: ReactNode }) {
  return (
    <>
      <PageHeader title={title} eyebrow={eyebrow === false ? undefined : (eyebrow ?? "Directory")} colour={lampColour(module)}>
        {children}
      </PageHeader>
      <DirectoryNav />
    </>
  );
}

/** Identifiers (DNs, account names, GUIDs, paths) in system monospace. */
export function Ident({ children, className = "" }: { children: ReactNode; className?: string }) {
  return <code className={`font-mono text-[0.9em] break-words ${className}`}>{children}</code>;
}

export function OuLink({ path }: { path: string }) {
  return (
    <Link href={pages.tree(path)} className="font-mono text-[0.9em] underline-offset-2 hover:underline">
      {ouLabel(path)}
    </Link>
  );
}

const stateText = { enabled: "Enabled", disabled: "Disabled", locked: "Locked" } as const;

export function StateBadge({ user }: { user: User }) {
  const state = stateOf(user);
  const title = state === "locked" && user.lockedUntil != null ? `Locked until ${formatDate(user.lockedUntil)}` : undefined;
  return (
    <span
      title={title}
      className={`inline-flex items-center gap-1.5 rounded-full border px-2 py-0.5 text-xs font-medium ${
        state === "enabled" ? "border-edge/60 text-muted" : state === "locked" ? "border-danger text-danger" : "border-ink text-ink"
      }`}
    >
      <span aria-hidden="true" className={`size-1.5 rounded-full ${state === "enabled" ? "bg-edge" : state === "locked" ? "bg-danger" : "bg-ink"}`} />
      {stateText[state]}
    </span>
  );
}

export function OuSelect({ ous, value, onChange, label = "OU", hint }: { ous: readonly OrgUnit[]; value: string; onChange: (value: string) => void; label?: string; hint?: ReactNode }) {
  const id = useId();
  return (
    <div className="field">
      <label htmlFor={id} className="mb-1 block text-sm font-medium">
        {label}
      </label>
      <select id={id} className="input font-mono" value={value} onChange={(e) => onChange(e.target.value)} aria-describedby={hint === undefined ? undefined : `${id}-hint`}>
        {ous.map((ou) => (
          <option key={ou.path} value={ou.path}>
            {ouLabel(ou.path)}
          </option>
        ))}
      </select>
      {hint !== undefined && (
        <p id={`${id}-hint`} className="mt-1 text-sm text-muted">
          {hint}
        </p>
      )}
    </div>
  );
}

export const chip = "inline-block rounded border border-edge/50 bg-exchange px-2 py-0.5 font-mono text-xs";

export function Chips({ items, empty, href }: { items: readonly string[]; empty: string; href?: (item: string) => string }) {
  if (items.length === 0) return <span className="text-sm text-muted">{empty}</span>;
  return (
    <ul className="flex flex-wrap gap-1.5">
      {items.map((item) => (
        <li key={item}>
          {href !== undefined ? (
            <Link href={href(item)} className={`${chip} hover:border-ink`}>
              {item}
            </Link>
          ) : (
            <span className={chip}>{item}</span>
          )}
        </li>
      ))}
    </ul>
  );
}

const settingRows = [
  { key: "minPasswordLength", label: "Minimum password length", show: (v: unknown) => `${String(v)} characters`, fallback: "8 characters" },
  { key: "screenLockMinutes", label: "Screen lock", show: (v: unknown) => (v === 0 ? "Never" : `After ${String(v)} min idle`), fallback: "Not set" },
  { key: "usbStorage", label: "USB storage", show: (v: unknown) => (v === true ? "Allowed" : "Denied"), fallback: "Not set" },
  { key: "wallpaper", label: "Wallpaper", show: (v: unknown) => String(v), fallback: "Not set" },
  { key: "apps", label: "Apps", show: (v: unknown) => appsText(v as string[]), fallback: "Every installed module" },
] as const;

export function appsText(apps: readonly string[]): string {
  return apps.length === 1 && apps[0] === "*" ? "All (*)" : apps.join(", ");
}

/** Each setting with the policy and OU it comes from, like `plat directory policies effective`. */
export function EffectiveTable({ effective, caption }: { effective: Effective; caption: string }) {
  return (
    <table className="w-full text-left text-sm">
      <caption className="sr-only">{caption}</caption>
      <thead className="border-b border-edge/40 text-muted">
        <tr>
          <th scope="col" className="py-2 pr-4 font-medium">
            Setting
          </th>
          <th scope="col" className="py-2 pr-4 font-medium">
            Value
          </th>
          <th scope="col" className="py-2 font-medium">
            From
          </th>
        </tr>
      </thead>
      <tbody>
        {settingRows.map((row) => {
          const setting = effective[row.key];
          return (
            <tr key={row.key} className="border-b border-edge/20 align-top last:border-0">
              <th scope="row" className="py-2 pr-4 font-normal">
                {row.label}
              </th>
              <td className={`py-2 pr-4 ${row.key === "wallpaper" || row.key === "apps" ? "font-mono text-xs break-all" : ""}`}>
                {setting == null ? <span className="text-muted">{row.fallback}</span> : row.show(setting.value)}
              </td>
              <td className="py-2">
                {setting == null ? (
                  <span className="text-muted">default</span>
                ) : (
                  <span>
                    <span className="font-mono text-xs">{setting.policy}</span> <span className="text-muted">at</span> <OuLink path={setting.ou} />
                  </span>
                )}
              </td>
            </tr>
          );
        })}
      </tbody>
    </table>
  );
}

export { sourceOf };
