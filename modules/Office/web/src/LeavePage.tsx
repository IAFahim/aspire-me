import { Fragment, useEffect, useState, type FormEvent } from "react";
import { AgentStrip, EmptyState, Field, Link, Loading, Notice, call, formatDate, plural, useAnnounce, useQuery, useSearchParam, useWiring } from "@plat/ui";
import {
  addDays,
  agentOutPath,
  clear,
  daysLabel,
  decidePath,
  formatDays,
  formatOn,
  formatWeekday,
  isDay,
  kindLabel,
  leaveKinds,
  leavePath,
  leaveStatuses,
  leaveWiring,
  mondayOf,
  outcomeOf,
  outPath,
  peoplePath,
  personPage,
  roles,
  statusLabel,
  surface,
  useMe,
  watchLeave,
  watchPeople,
  type Leave,
  type LeaveKind,
  type Leaves,
  type NewLeave,
  type Outcome,
  type OutThisWeek,
  type People,
} from "./api.ts";
import { FormProblem, Muted, OfficeHeader, SelectField } from "./parts.tsx";

const leaveFields = ["account", "from", "to", "kind", "note"] as const;

function statusOf(value: string | null): string | null {
  return value !== null && (leaveStatuses as readonly string[]).includes(value) ? value : null;
}

function StatusFilter({ status, onChange }: { status: string | null; onChange: (value: string | null) => void }) {
  const options: { value: string | null; label: string }[] = [{ value: null, label: "All" }, ...leaveStatuses.map((s) => ({ value: s, label: statusLabel[s] ?? s }))];
  return (
    <div role="group" aria-label="Show requests" className="flex flex-wrap gap-1">
      {options.map((o) => (
        <button key={o.label} type="button" className="btn btn-quiet py-1 text-sm" aria-pressed={status === o.value} onClick={() => onChange(o.value)}>
          {o.label}
        </button>
      ))}
    </div>
  );
}

function Decided({ leave }: { leave: Leave }) {
  if (leave.status === "pending") return <span className="font-medium">Pending</span>;
  return (
    <span>
      {statusLabel[leave.status]}
      {leave.decidedBy !== null && (
        <span className="block text-sm whitespace-nowrap text-muted">
          by <span className="font-mono">{leave.decidedBy}</span>
          {leave.decidedAt !== null && (
            <>
              {" · "}
              <time dateTime={leave.decidedAt} title={formatDate(leave.decidedAt)}>
                {formatOn(leave.decidedAt)}
              </time>
            </>
          )}
        </span>
      )}
    </span>
  );
}

function OutPanel({ week, setWeek, agent, setAgent }: { week: string | null; setWeek: (v: string | null) => void; agent: boolean; setAgent: (v: boolean) => void }) {
  const out = useQuery<OutThisWeek>(outPath(week), watchLeave);
  const data = out.data;
  const thisWeek = week === null;
  return (
    <section aria-labelledby="out-title" className="card h-fit p-5">
      <div className="mb-1 flex flex-wrap items-baseline justify-between gap-2">
        <h2 id="out-title" className="font-semibold">
          {thisWeek ? "Out this week" : "Out that week"}
        </h2>
        <button type="button" className="btn btn-quiet py-1 text-sm" aria-pressed={agent} onClick={() => setAgent(!agent)}>
          {agent ? "Hide agent view" : "Show agent view"}
        </button>
      </div>
      {data !== undefined && (
        <p className="mb-3 text-sm text-muted tabular-nums">
          {formatWeekday(data.week)} to {formatWeekday(data.until)}
        </p>
      )}
      <div role="group" aria-label="Pick a week" className="mb-4 flex flex-wrap gap-1">
        <button type="button" className="btn btn-quiet px-2.5 py-1 text-sm" disabled={data === undefined} aria-label="Previous week" onClick={() => data !== undefined && setWeek(addDays(data.week, -7))}>
          ← Previous
        </button>
        <button type="button" className="btn btn-quiet px-2.5 py-1 text-sm" disabled={thisWeek} onClick={() => setWeek(null)}>
          This week
        </button>
        <button type="button" className="btn btn-quiet px-2.5 py-1 text-sm" disabled={data === undefined} aria-label="Next week" onClick={() => data !== undefined && setWeek(addDays(data.week, 7))}>
          Next →
        </button>
      </div>
      {out.error !== undefined ? (
        <Notice tone="danger">{out.error.message}</Notice>
      ) : data === undefined ? (
        <Loading what="who is out" />
      ) : data.people.length === 0 ? (
        <p className="text-sm text-muted">No one is on approved leave {thisWeek ? "this" : "that"} week. Approved requests that touch it show here.</p>
      ) : (
        <ul className="space-y-3">
          {data.people.map((a) => (
            <li key={`${a.account}-${a.from}`} className="flex items-center gap-3">
              <span aria-hidden="true" className="grid size-9 shrink-0 place-items-center rounded-full border border-edge text-sm font-semibold">
                {a.initials}
              </span>
              <span className="min-w-0">
                <Link href={personPage(a.account)} className="font-medium underline-offset-2 hover:underline">
                  {a.displayName}
                </Link>
                <span className="block text-sm text-muted tabular-nums">
                  {formatDays(a.from, a.to)} · {kindLabel[a.kind] ?? a.kind}
                </span>
              </span>
            </li>
          ))}
        </ul>
      )}
    </section>
  );
}

export function LeavePage() {
  const [statusParam, setStatus] = useSearchParam("status");
  const [weekParam, setWeekParam] = useSearchParam("week");
  const [agentParam, setAgent] = useSearchParam("a2ui");
  const status = statusOf(statusParam);
  const week = isDay(weekParam) ? mondayOf(weekParam) : null;
  const agent = agentParam === "1";
  const me = useMe();
  const approver = me.can(roles.approver);
  const admin = me.can(roles.admin);
  const announce = useAnnounce();

  const leaves = useQuery<Leaves>(leavePath({ status }), watchLeave);
  const people = useQuery<People>(peoplePath(), watchPeople);
  const names = new Map((people.data?.items ?? []).map((p) => [p.account, p.displayName]));
  const nameOf = (account: string) => names.get(account) ?? account;

  const [form, setForm] = useState<NewLeave>({ account: "", from: "", to: "", kind: "holiday", note: null });
  const [outcome, setOutcome] = useState<Outcome>(clear);
  const [busy, setBusy] = useState(false);
  const [result, setResult] = useState<string | undefined>(undefined);
  const [deciding, setDeciding] = useState<string | undefined>(undefined);
  const [refused, setRefused] = useState<Record<string, string>>({});

  const peopleLoaded = people.data !== undefined;
  const mePerson = me.account !== undefined && names.has(me.account);
  useEffect(() => {
    // Default to your own account; an admin who is not a person in the office picks someone instead.
    if (me.account === undefined || (admin && !peopleLoaded) || (admin && !mePerson)) return;
    setForm((f) => (f.account === "" ? { ...f, account: me.account ?? "" } : f));
  }, [me.account, admin, peopleLoaded, mePerson]);

  const listed = leaves.data?.items ?? [];
  const rows = [...listed.filter((l) => l.status === "pending"), ...listed.filter((l) => l.status !== "pending")];
  const firstPending = rows.find((l) => l.status === "pending")?.id;
  useWiring(leaveWiring(status, week, { ...form, note: form.note?.trim() === "" ? null : form.note }, firstPending));

  const request = async (event: FormEvent) => {
    event.preventDefault();
    const missing: Record<string, string> = {};
    if (form.account === "") missing["account"] = "Pick who the leave is for.";
    if (form.from === "") missing["from"] = "Pick the first day of leave.";
    if (form.to === "") missing["to"] = "Pick the last day of leave.";
    if (Object.keys(missing).length > 0) {
      setOutcome({ fields: missing, form: undefined });
      return;
    }
    setBusy(true);
    setOutcome(clear);
    try {
      const body: NewLeave = { ...form, note: form.note === null || form.note.trim() === "" ? null : form.note };
      const made = await call<Leave>({ method: "POST", path: leavePath(), body });
      const text = `Asked for leave for ${nameOf(made.account)}: ${formatDays(made.from, made.to)}, ${daysLabel(made.from, made.to)}, ${(kindLabel[made.kind] ?? made.kind).toLowerCase()}. It waits for an approver.`;
      setResult(text);
      announce(text);
      setForm((f) => ({ ...f, from: "", to: "", note: null }));
      leaves.refetch();
    } catch (error) {
      setOutcome(outcomeOf(error, leaveFields));
    } finally {
      setBusy(false);
    }
  };

  const decide = async (leave: Leave, decision: "approve" | "decline") => {
    setDeciding(leave.id);
    setRefused(({ [leave.id]: _, ...rest }) => rest);
    try {
      const done = await call<Leave>({ method: "POST", path: decidePath(leave.id, decision) });
      announce(`${decision === "approve" ? "Approved" : "Declined"} ${nameOf(done.account)}'s leave, ${formatDays(done.from, done.to)}.`);
    } catch (error) {
      const text = outcomeOf(error, []).form ?? "The decision did not go through.";
      setRefused((r) => ({ ...r, [leave.id]: text }));
      announce(text);
    } finally {
      setDeciding(undefined);
      leaves.refetch();
    }
  };

  const pendingCount = rows.filter((l) => l.status === "pending").length;
  const columns = 4;

  return (
    <>
      <OfficeHeader title="Leave" />
      <div className="grid gap-8 lg:grid-cols-[minmax(0,1fr)_19rem]">
        <section aria-labelledby="leave-title">
          <div className="mb-3 flex flex-wrap items-end justify-between gap-3">
            <h2 id="leave-title" className="text-lg font-semibold">
              Requests
              {status === null && leaves.data !== undefined && pendingCount > 0 && <span className="ml-2 text-sm font-normal text-muted">{plural(pendingCount, "request waits", "requests wait")} for a decision</span>}
            </h2>
            <StatusFilter status={status} onChange={setStatus} />
          </div>
          {leaves.error !== undefined ? (
            <Notice tone="danger">{leaves.error.message}</Notice>
          ) : leaves.data === undefined ? (
            <Loading what="leave requests" />
          ) : rows.length === 0 ? (
            <EmptyState title={status === null ? "No leave requests yet" : `No ${statusLabel[status]?.toLowerCase()} requests`}>
              {status === null ? "Ask for leave with the form beside this list. Requests wait here for an approver." : "Show all requests, or pick another status."}
            </EmptyState>
          ) : (
            <div className="card overflow-x-auto">
              <table className="w-full text-left">
                <caption className="sr-only">Leave requests{status === null ? ", pending first" : `, ${status}`}, oldest first</caption>
                <thead className="border-b border-edge/40 text-sm text-muted">
                  <tr>
                    <th scope="col" className="px-3 py-2 font-medium">
                      Person
                    </th>
                    <th scope="col" className="px-3 py-2 font-medium">
                      Days
                    </th>
                    <th scope="col" className="px-3 py-2 font-medium">
                      Kind
                    </th>
                    <th scope="col" className="px-3 py-2 font-medium">
                      Status
                    </th>
                  </tr>
                </thead>
                <tbody>
                  {rows.map((l) => {
                    const error = refused[l.id];
                    const errorId = `refused-${l.id}`;
                    const who = nameOf(l.account);
                    return (
                      <Fragment key={l.id}>
                        <tr className={`align-top ${error === undefined ? "border-b border-edge/20 last:border-0" : ""}`}>
                          <td className="px-3 py-2 whitespace-nowrap">
                            <Link href={personPage(l.account)} className="font-medium underline-offset-2 hover:underline">
                              {who}
                            </Link>
                            <span className="block font-mono text-xs text-muted">{l.account}</span>
                          </td>
                          <td className="px-3 py-2 tabular-nums">
                            <span className="whitespace-nowrap">{formatDays(l.from, l.to)}</span>
                            <span className="block text-sm text-muted">
                              {daysLabel(l.from, l.to)}
                              {l.note !== null && <> · {l.note}</>}
                            </span>
                          </td>
                          <td className="px-3 py-2">{kindLabel[l.kind] ?? l.kind}</td>
                          <td className="px-3 py-2">
                            <Decided leave={l} />
                            {approver && l.status === "pending" && (
                              <span className="mt-1.5 flex gap-1">
                                <button
                                  type="button"
                                  className="btn px-2.5 py-1 text-sm"
                                  disabled={deciding !== undefined}
                                  aria-label={`Approve leave for ${who}`}
                                  aria-describedby={error === undefined ? undefined : errorId}
                                  onClick={() => void decide(l, "approve")}
                                >
                                  {deciding === l.id ? "Deciding…" : "Approve"}
                                </button>
                                <button
                                  type="button"
                                  className="btn btn-quiet px-2.5 py-1 text-sm"
                                  disabled={deciding !== undefined}
                                  aria-label={`Decline leave for ${who}`}
                                  aria-describedby={error === undefined ? undefined : errorId}
                                  onClick={() => void decide(l, "decline")}
                                >
                                  Decline
                                </button>
                              </span>
                            )}
                          </td>
                        </tr>
                        {error !== undefined && (
                          <tr className="border-b border-edge/20 last:border-0">
                            <td colSpan={columns} className="px-3 pb-3">
                              <p id={errorId} role="alert" className="text-sm text-danger">
                                {error}
                              </p>
                            </td>
                          </tr>
                        )}
                      </Fragment>
                    );
                  })}
                </tbody>
              </table>
            </div>
          )}
          {!approver && me.known && rows.some((l) => l.status === "pending") && (
            <p className="mt-3 text-sm text-muted">
              Approving and declining needs the role <code className="font-mono text-xs">{roles.approver}</code>.
            </p>
          )}
        </section>

        <div className="space-y-6">
          <section aria-labelledby="request-title" className="card p-5">
            <form onSubmit={(e) => void request(e)} noValidate className="space-y-4">
              <h2 id="request-title" className="font-semibold">
                Ask for leave
              </h2>
              {result !== undefined && <p className="text-sm">{result}</p>}
              <FormProblem text={outcome.form} />
              {admin ? (
                <SelectField label="Person" name="account" value={form.account} onChange={(e) => { const value = e.target.value; setForm((f) => ({ ...f, account: value })); }} error={outcome.fields["account"]} hint="As office.admin you may ask for someone else.">
                  <option value="">Pick a person…</option>
                  {form.account !== "" && !names.has(form.account) && <option value={form.account}>{form.account}</option>}
                  {(people.data?.items ?? []).map((p) => (
                    <option key={p.account} value={p.account}>
                      {p.displayName} ({p.account})
                    </option>
                  ))}
                </SelectField>
              ) : (
                <div>
                  <p className="mb-1 text-sm font-medium">Person</p>
                  <p>{me.account === undefined ? <Muted>…</Muted> : <span className="font-mono">{me.account}</span>} <Muted>(you)</Muted></p>
                  {outcome.fields["account"] !== undefined && <p className="mt-1 text-sm text-danger">{outcome.fields["account"]}</p>}
                </div>
              )}
              <div className="grid gap-4 sm:grid-cols-2 lg:grid-cols-1">
                <Field label="First day" name="from" type="date" value={form.from} onChange={(e) => { const value = e.target.value; setForm((f) => ({ ...f, from: value })); }} error={outcome.fields["from"]} />
                <Field label="Last day" name="to" type="date" value={form.to} min={form.from === "" ? undefined : form.from} onChange={(e) => { const value = e.target.value; setForm((f) => ({ ...f, to: value })); }} error={outcome.fields["to"]} hint="Both days are included." />
              </div>
              <SelectField label="Kind" name="kind" value={form.kind} onChange={(e) => { const value = e.target.value as LeaveKind; setForm((f) => ({ ...f, kind: value })); }} error={outcome.fields["kind"]}>
                {leaveKinds.map((k) => (
                  <option key={k} value={k}>
                    {kindLabel[k]}
                  </option>
                ))}
              </SelectField>
              <Field label="Note" name="note" autoComplete="off" value={form.note ?? ""} onChange={(e) => { const value = e.target.value; setForm((f) => ({ ...f, note: value })); }} error={outcome.fields["note"]} hint="Optional, up to 200 characters." />
              <button className="btn" disabled={busy || (!admin && form.account === "")}>
                {busy ? "Asking…" : "Ask for leave"}
              </button>
            </form>
          </section>

          <OutPanel week={week} setWeek={(v) => setWeekParam(v)} agent={agent} setAgent={(v) => setAgent(v ? "1" : null)} />
        </div>
      </div>

      {agent && <AgentStrip path={agentOutPath(week)} surface={surface} watch={watchLeave} onClose={() => setAgent(null)} />}
    </>
  );
}
