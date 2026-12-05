import { useId, type ReactNode, type SelectHTMLAttributes } from "react";
import { Link, Notice, PageHeader, lampColour, useLocation } from "@plat/ui";
import { module } from "./api.ts";

const sections = [
  { href: "/office", label: "People" },
  { href: "/office/leave", label: "Leave" },
  { href: "/office/assets", label: "Assets" },
] as const;

function current(path: string, href: string): boolean {
  if (href === "/office") return path === "/office" || path.startsWith("/office/people/");
  return path === href || path.startsWith(`${href}/`);
}

export function OfficeHeader({ title, eyebrow, children }: { title: ReactNode; eyebrow?: ReactNode; children?: ReactNode }) {
  const location = useLocation();
  return (
    <>
      <PageHeader title={title} eyebrow={eyebrow} colour={lampColour(module)}>
        {children}
      </PageHeader>
      <nav aria-label="Office" className="-mt-3 mb-6">
        <ul className="flex flex-wrap gap-1 text-sm">
          {sections.map((s) => {
            const here = current(location.path, s.href);
            return (
              <li key={s.href}>
                <Link
                  href={s.href}
                  aria-current={here ? "page" : undefined}
                  className={`inline-block rounded px-3 py-1.5 ${here ? "bg-ink/8 font-semibold" : "text-muted hover:text-ink hover:underline"}`}
                >
                  {s.label}
                </Link>
              </li>
            );
          })}
        </ul>
      </nav>
    </>
  );
}

export function SelectField({
  label,
  error,
  hint,
  children,
  ...select
}: { label: string; error?: string | undefined; hint?: ReactNode; children: ReactNode } & SelectHTMLAttributes<HTMLSelectElement>) {
  const id = useId();
  const described = [hint !== undefined ? `${id}-hint` : "", error !== undefined ? `${id}-error` : ""].filter(Boolean).join(" ");
  return (
    <div className="field">
      <label htmlFor={id} className="mb-1 block text-sm font-medium">
        {label}
      </label>
      <select
        id={id}
        className="input"
        aria-invalid={error !== undefined ? true : undefined}
        aria-describedby={described === "" ? undefined : described}
        {...select}
      >
        {children}
      </select>
      {hint !== undefined && (
        <p id={`${id}-hint`} className="mt-1 text-sm text-muted">
          {hint}
        </p>
      )}
      {error !== undefined && (
        <p id={`${id}-error`} className="mt-1 text-sm text-danger">
          {error}
        </p>
      )}
    </div>
  );
}

export function FormProblem({ text }: { text: string | undefined }) {
  return text === undefined ? null : <Notice tone="danger">{text}</Notice>;
}

export function NeedsRole({ role, what }: { role: string; what: string }) {
  return (
    <p className="text-sm text-muted">
      {what} needs the role <code className="font-mono text-xs">{role}</code>. Ask the operator to grant it, or run the <code className="font-mono text-xs">plat</code>{" "}
      command from the wiring strip as someone who holds it.
    </p>
  );
}

export function Muted({ children }: { children: ReactNode }) {
  return <span className="text-muted">{children}</span>;
}
