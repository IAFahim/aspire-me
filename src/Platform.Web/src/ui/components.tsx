import { useEffect, useId, useRef, useState, type InputHTMLAttributes, type ReactNode } from "react";
import { useReducedMotion } from "./hooks.tsx";
import { formatNumber } from "./format.ts";

export function Field({
  label,
  error,
  hint,
  mono = false,
  ...input
}: { label: string; error?: string | undefined; hint?: ReactNode; mono?: boolean } & InputHTMLAttributes<HTMLInputElement>) {
  const id = useId();
  const described = [hint !== undefined ? `${id}-hint` : "", error !== undefined ? `${id}-error` : ""].filter(Boolean).join(" ");
  return (
    <div className="field">
      <label htmlFor={id} className="mb-1 block text-sm font-medium">
        {label}
      </label>
      <input
        id={id}
        className={`input ${mono ? "font-mono" : ""}`}
        aria-invalid={error !== undefined ? true : undefined}
        aria-describedby={described === "" ? undefined : described}
        {...input}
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

export function Loading({ what }: { what: string }) {
  return <p className="text-muted">Loading {what}…</p>;
}

export function Notice({ children, tone = "plain" }: { children: ReactNode; tone?: "plain" | "danger" }) {
  return (
    <div role={tone === "danger" ? "alert" : undefined} className={`card px-4 py-3 text-sm ${tone === "danger" ? "border-danger text-danger" : ""}`}>
      {children}
    </div>
  );
}

export function EmptyState({ title, children }: { title: string; children: ReactNode }) {
  return (
    <div className="card px-6 py-8">
      <p className="font-semibold">{title}</p>
      <div className="mt-2 max-w-prose text-sm text-muted">{children}</div>
    </div>
  );
}

export function Lamp({ count, colour, label, size = "md" }: { count: number | undefined; colour: string; label: string; size?: "md" | "lg" }) {
  const previous = useRef<number | undefined>(undefined);
  const [pulse, setPulse] = useState(0);
  const reduced = useReducedMotion();
  useEffect(() => {
    if (count === undefined) return;
    if (previous.current !== undefined && count > previous.current && !reduced) setPulse((p) => p + 1);
    previous.current = count;
  }, [count, reduced]);
  const lit = count !== undefined && count > 0;
  return (
    <span
      className={`lamp ${size === "lg" ? "lamp-lg" : ""} ${lit ? "lamp-lit" : ""}`}
      style={lit ? { ["--lamp" as string]: colour } : undefined}
      title={label}
    >
      {pulse > 0 && <span key={pulse} className="lamp-pulse" aria-hidden="true" />}
      <span className="lamp-count">{lit ? formatNumber(count) : ""}</span>
      <span className="sr-only">{label}</span>
    </span>
  );
}

export function PageHeader({ title, colour, children, eyebrow }: { title: ReactNode; colour?: string; children?: ReactNode; eyebrow?: ReactNode }) {
  return (
    <header className="mb-6">
      {eyebrow !== undefined && <div className="mb-1 text-sm text-muted">{eyebrow}</div>}
      <div className="flex flex-wrap items-end justify-between gap-4 pb-3">
        <h1 className="text-2xl font-semibold tracking-tight">{title}</h1>
        {children !== undefined && <div className="flex flex-wrap items-center gap-2">{children}</div>}
      </div>
      <div className="module-line" style={colour !== undefined ? { background: colour } : undefined} />
    </header>
  );
}

export function ConfirmButton({
  label,
  question,
  confirm,
  onConfirm,
  busy = false,
  note = "This cannot be undone.",
}: {
  label: string;
  question: string;
  confirm: string;
  onConfirm: () => void;
  busy?: boolean;
  note?: string;
}) {
  const dialog = useRef<HTMLDialogElement>(null);
  const titleId = useId();
  const open = () => {
    const d = dialog.current;
    if (d === null) return;
    if (typeof d.showModal === "function") d.showModal();
    else d.setAttribute("open", "");
  };
  const close = () => {
    const d = dialog.current;
    if (d === null) return;
    if (typeof d.close === "function") d.close();
    else d.removeAttribute("open");
  };
  return (
    <>
      <button type="button" className="btn btn-danger" onClick={open} disabled={busy}>
        {busy ? `${label}…` : label}
      </button>
      <dialog ref={dialog} aria-labelledby={titleId} className="confirm card m-auto max-w-md p-6 text-ink">
        <p id={titleId} className="font-semibold">
          {question}
        </p>
        <p className="mt-2 text-sm text-muted">{note}</p>
        <div className="mt-6 flex justify-end gap-2">
          <button type="button" className="btn btn-quiet" onClick={close} autoFocus>
            Keep it
          </button>
          <button
            type="button"
            className="btn btn-danger-solid"
            onClick={() => {
              close();
              onConfirm();
            }}
          >
            {confirm}
          </button>
        </div>
      </dialog>
    </>
  );
}
