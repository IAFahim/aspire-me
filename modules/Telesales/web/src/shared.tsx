import { useId, type ReactNode, type TextareaHTMLAttributes } from "react";
import { Link, PageHeader, ProblemError, fieldErrors, formError, lampColour, useLocation, type FieldErrors } from "@plat/ui";
import { module } from "./api.ts";

export interface Outcome {
  fields: FieldErrors;
  form: string | undefined;
}

export const clear: Outcome = { fields: {}, form: undefined };

export function outcomeOf(error: unknown, known: readonly string[]): Outcome {
  if (error instanceof ProblemError) return { fields: fieldErrors(error.problem, known), form: formError(error.problem, known) };
  return { fields: {}, form: "The host did not answer. Check that it runs, then try again." };
}

const pages = [
  { href: "/telesales", label: "Agent desk" },
  { href: "/telesales/leads", label: "Leads" },
  { href: "/telesales/campaigns", label: "Campaigns" },
  { href: "/telesales/panel", label: "Panel" },
  { href: "/telesales/audit", label: "Audit" },
] as const;

export function TelesalesHeader({ title, children }: { title: string; children?: ReactNode }) {
  const location = useLocation();
  return (
    <>
      <nav aria-label="Telesales pages" className="mb-4">
        <ul className="flex flex-wrap gap-1 text-sm">
          {pages.map((p) => {
            const current = location.path === p.href;
            return (
              <li key={p.href}>
                <Link
                  href={p.href}
                  aria-current={current ? "page" : undefined}
                  className={`block rounded px-3 py-1 ${current ? "bg-ink/10 font-semibold" : "text-muted hover:bg-ink/5 hover:text-ink"}`}
                >
                  {p.label}
                </Link>
              </li>
            );
          })}
        </ul>
      </nav>
      <PageHeader title={title} colour={lampColour(module)}>
        {children}
      </PageHeader>
    </>
  );
}

export function TextArea({ label, error, hint, ...area }: { label: string; error?: string | undefined; hint?: ReactNode } & TextareaHTMLAttributes<HTMLTextAreaElement>) {
  const id = useId();
  const described = [hint !== undefined ? `${id}-hint` : "", error !== undefined ? `${id}-error` : ""].filter(Boolean).join(" ");
  return (
    <div className="field">
      <label htmlFor={id} className="mb-1 block text-sm font-medium">
        {label}
      </label>
      <textarea
        id={id}
        className="input min-h-20"
        aria-invalid={error !== undefined ? true : undefined}
        aria-describedby={described === "" ? undefined : described}
        {...area}
      />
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

export function Select({
  label,
  error,
  hint,
  children,
  value,
  onChange,
  name,
  inline = false,
}: {
  label: string;
  error?: string | undefined;
  hint?: ReactNode;
  children: ReactNode;
  value: string;
  onChange: (value: string) => void;
  name: string;
  inline?: boolean;
}) {
  const id = useId();
  const described = [hint !== undefined ? `${id}-hint` : "", error !== undefined ? `${id}-error` : ""].filter(Boolean).join(" ");
  return (
    <div className={inline ? "flex items-center gap-2 text-sm" : "field"}>
      <label htmlFor={id} className={inline ? "text-muted" : "mb-1 block text-sm font-medium"}>
        {label}
      </label>
      <select
        id={id}
        name={name}
        className={`input ${inline ? "w-auto py-1" : ""}`}
        value={value}
        onChange={(e) => onChange(e.target.value)}
        aria-invalid={error !== undefined ? true : undefined}
        aria-describedby={described === "" ? undefined : described}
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

const shortDate = new Intl.DateTimeFormat(undefined, { dateStyle: "medium", timeStyle: "short" });
const timeOnly = new Intl.DateTimeFormat(undefined, { timeStyle: "short" });
const percent = new Intl.NumberFormat(undefined, { style: "percent", maximumFractionDigits: 1 });
const dayFormat = new Intl.DateTimeFormat(undefined, { dateStyle: "full", timeZone: "UTC" });

export const formatWhen = (value: string): string => shortDate.format(new Date(value));
export const formatTime = (value: string): string => timeOnly.format(new Date(value));
export const formatPercent = (value: number): string => percent.format(value);
export const formatDay = (day: string): string => dayFormat.format(new Date(`${day}T00:00:00Z`));

export function When({ at, time = false }: { at: string; time?: boolean }) {
  return (
    <time dateTime={at} title={shortDate.format(new Date(at))} className="whitespace-nowrap">
      {time ? formatTime(at) : formatWhen(at)}
    </time>
  );
}
