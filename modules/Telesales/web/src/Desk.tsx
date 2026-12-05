import { useEffect, useState, type FormEvent } from "react";
import {
  AgentStrip,
  ConfirmButton,
  EmptyState,
  Field,
  Link,
  Loading,
  Notice,
  ProblemError,
  call,
  formatAgo,
  formatNumber,
  useAnnounce,
  useQuery,
  useSearchParam,
  useWiring,
} from "@plat/ui";
import {
  cardPath,
  callsPath,
  campaignsPath,
  clock,
  deskWiring,
  leadCardPath,
  localToIso,
  nextPath,
  outcomeText,
  outcomes,
  statusText,
  watchCampaigns,
  watchLeads,
  wholeSeconds,
  type CallBody,
  type CallLogged,
  type CampaignList,
  type Lead,
  type LeadCard,
  type Outcome as CallOutcome,
} from "./api.ts";
import { Select, TelesalesHeader, TextArea, When, clear, formatTime, outcomeOf, type Outcome } from "./shared.tsx";
import { useNow, useTimer } from "./timer.ts";

const callFields = ["outcome", "seconds", "notes", "callbackAt"] as const;

function ActAs({ agent, onChange }: { agent: string | null; onChange: (agent: string | null) => void }) {
  const [name, setName] = useState(agent ?? "");
  useEffect(() => setName(agent ?? ""), [agent]);
  const apply = (event: FormEvent) => {
    event.preventDefault();
    onChange(name.trim() === "" ? null : name.trim());
  };
  return (
    <form onSubmit={apply} className="card space-y-3 p-5">
      <h2 className="font-semibold">Work as</h2>
      <Field
        label="Agent"
        name="agent"
        mono
        autoComplete="off"
        placeholder="you"
        value={name}
        onChange={(e) => setName(e.target.value)}
        hint="Leave empty to work as yourself. Acting as another agent needs telesales.lead, and every use is audited."
      />
      <div className="flex flex-wrap gap-2">
        <button className="btn btn-quiet text-sm">Use this agent</button>
        {agent !== null && (
          <button type="button" className="btn btn-quiet text-sm" onClick={() => onChange(null)}>
            Back to me
          </button>
        )}
      </div>
    </form>
  );
}

function CallTimer({ seconds, running, onStart, onStop, onReset }: { seconds: number; running: boolean; onStart: () => void; onStop: () => void; onReset: () => void }) {
  return (
    <div className="flex flex-wrap items-center gap-3">
      <span role="timer" aria-live="off" aria-label={`Call timer ${clock(seconds)}`} className="font-mono text-3xl font-semibold tabular-nums">
        {clock(seconds)}
      </span>
      {running ? (
        <button type="button" className="btn" onClick={onStop}>
          Stop timer
        </button>
      ) : (
        <button type="button" className="btn" onClick={onStart}>
          {seconds > 0 ? "Resume timer" : "Start timer"}
        </button>
      )}
      <button type="button" className="btn btn-quiet text-sm" onClick={onReset} disabled={seconds === 0 && !running}>
        Reset
      </button>
    </div>
  );
}

function History({ card }: { card: LeadCard }) {
  if (card.history.length === 0) return <p className="text-sm text-muted">Nobody has called this lead yet.</p>;
  return (
    <table className="w-full text-left text-sm">
      <caption className="sr-only">Last calls on this lead, newest last</caption>
      <thead className="text-muted">
        <tr>
          <th scope="col" className="py-1 pr-3 font-medium">
            When
          </th>
          <th scope="col" className="py-1 pr-3 font-medium">
            Agent
          </th>
          <th scope="col" className="py-1 pr-3 font-medium">
            Outcome
          </th>
          <th scope="col" className="py-1 pr-3 text-right font-medium">
            Length
          </th>
          <th scope="col" className="py-1 font-medium">
            Notes
          </th>
        </tr>
      </thead>
      <tbody>
        {card.history.map((h) => (
          <tr key={h.at} className="border-t border-edge/30 align-top">
            <td className="py-1 pr-3 whitespace-nowrap">
              <When at={h.at} />
            </td>
            <td className="py-1 pr-3 font-mono">{h.agent}</td>
            <td className="py-1 pr-3">{outcomeText[h.outcome]}</td>
            <td className="py-1 pr-3 text-right tabular-nums">{clock(h.seconds)}</td>
            <td className="py-1 break-words">{h.notes ?? <span className="text-muted">None</span>}</td>
          </tr>
        ))}
      </tbody>
    </table>
  );
}

function LeadView({ card, now }: { card: LeadCard; now: Date }) {
  return (
    <div className="space-y-4">
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div>
          <h2 className="text-2xl font-semibold">{card.headline}</h2>
          <p className="text-muted">{card.company ?? "No company"}</p>
        </div>
        {card.status !== null && <span className="rounded border border-edge px-2 py-0.5 text-sm">{statusText[card.status]}</span>}
      </div>
      <dl className="grid gap-3 sm:grid-cols-3">
        <div>
          <dt className="text-sm text-muted">Phone</dt>
          <dd className="font-mono text-lg tabular-nums">{card.phone}</dd>
        </div>
        <div>
          <dt className="text-sm text-muted">Campaign</dt>
          <dd>{card.campaign ?? <span className="text-muted">Unknown</span>}</dd>
        </div>
        <div>
          <dt className="text-sm text-muted">Yours until</dt>
          <dd>
            {card.leaseUntil !== null && (
              <>
                <When at={card.leaseUntil} time /> <span className="text-sm text-muted">({formatAgo(card.leaseUntil, now)})</span>
              </>
            )}
          </dd>
        </div>
      </dl>
      <p className="text-sm text-muted">{card.telephony}</p>
      <section aria-labelledby="history-title">
        <h3 id="history-title" className="mb-1 text-sm font-semibold">
          Last calls
        </h3>
        <History card={card} />
      </section>
    </div>
  );
}

interface Draft {
  outcome: CallOutcome;
  seconds: string;
  notes: string;
  callbackAt: string;
}

const blank: Draft = { outcome: "connected", seconds: "0", notes: "", callbackAt: "" };

function bodyOf(lead: string, draft: Draft, seconds: number): CallBody {
  return {
    lead,
    outcome: draft.outcome,
    seconds,
    notes: draft.notes.trim() === "" ? null : draft.notes.trim(),
    callbackAt: draft.outcome === "callback" ? localToIso(draft.callbackAt) : null,
  };
}

export function Desk() {
  const [agent, setAgent] = useSearchParam("agent");
  const [campaign, setCampaign] = useSearchParam("campaign");
  const [a2ui, setA2ui] = useSearchParam("a2ui");
  const card = useQuery<LeadCard>(cardPath(agent), watchLeads);
  const campaigns = useQuery<CampaignList>(campaignsPath, watchCampaigns);
  const announce = useAnnounce();
  const timer = useTimer();
  const now = useNow(15000);
  const [draft, setDraft] = useState<Draft>(blank);
  const [busy, setBusy] = useState<"next" | "log" | undefined>(undefined);
  const [next, setNext] = useState<string | undefined>(undefined);
  const [logged, setLogged] = useState<Outcome>(clear);
  const [result, setResult] = useState<string | undefined>(undefined);

  const held = card.data?.holding === true ? card.data : undefined;
  const lead = held?.lead ?? null;
  const shownSeconds = timer.running ? String(timer.seconds) : draft.seconds;
  const seconds = wholeSeconds(shownSeconds);
  useWiring(deskWiring(agent, campaign, lead, { outcome: draft.outcome, seconds: seconds ?? 0, notes: draft.notes.trim() || null, callbackAt: draft.outcome === "callback" ? localToIso(draft.callbackAt) : null }));

  const { reset } = timer;
  useEffect(() => {
    setDraft(blank);
    reset();
  }, [lead, reset]);

  const forbidden = card.error instanceof ProblemError && card.error.status === 403;

  const takeNext = async () => {
    setBusy("next");
    setNext(undefined);
    setLogged(clear);
    setResult(undefined);
    try {
      const taken = await call<Lead>({ method: "POST", path: nextPath(agent, campaign) });
      const text = `${taken.name} is yours until ${taken.leaseUntil === null ? "the lease ends" : formatTime(taken.leaseUntil)}.`;
      setResult(text);
      announce(text);
      card.refetch();
    } catch (error) {
      const outcome = outcomeOf(error, []);
      const text =
        error instanceof ProblemError && error.status === 404
          ? "No lead is waiting. Add leads, switch a campaign on, or wait for a callback to fall due."
          : (outcome.form ?? Object.values(outcome.fields).join(" "));
      setNext(text);
      announce(text);
    } finally {
      setBusy(undefined);
    }
  };

  const logCall = async () => {
    if (lead === null) return;
    const total = timer.running ? timer.stop() : seconds;
    if (total === undefined) {
      setLogged({ fields: { seconds: "Seconds is a whole number, such as 95." }, form: undefined });
      return;
    }
    setBusy("log");
    setLogged(clear);
    setResult(undefined);
    try {
      const done = await call<CallLogged>({ method: "POST", path: callsPath(agent), body: bodyOf(lead, draft, total) });
      const text = `Logged ${outcomeText[done.call.outcome].toLowerCase()} (${formatNumber(done.call.seconds)} s) on ${done.lead.name}. Status now ${statusText[done.lead.status].toLowerCase()}.`;
      setResult(text);
      announce(text);
      card.refetch();
    } catch (error) {
      setLogged(outcomeOf(error, callFields));
      if (error instanceof ProblemError && error.status === 409) announce(error.message);
    } finally {
      setBusy(undefined);
    }
  };

  const submit = (event: FormEvent) => {
    event.preventDefault();
    if (draft.outcome !== "lost") void logCall();
  };

  const active = campaigns.data?.campaigns.filter((c) => c.active) ?? [];

  return (
    <>
      <TelesalesHeader title="Agent desk">
        <button type="button" className="btn btn-quiet text-sm" aria-pressed={a2ui === "1"} onClick={() => setA2ui(a2ui === "1" ? null : "1")}>
          {a2ui === "1" ? "Hide agent view" : "Show agent view"}
        </button>
      </TelesalesHeader>

      <div className="grid gap-6 lg:grid-cols-[minmax(0,2fr)_minmax(16rem,1fr)]">
        <div className="space-y-6">
          <section aria-labelledby="lead-title" className="card p-5">
            <div className="mb-4 flex flex-wrap items-end justify-between gap-3">
              <h2 id="lead-title" className="text-lg font-semibold">
                {card.data !== undefined ? (
                  <>
                    Lead held by <span className="font-mono">{card.data.agent}</span>
                  </>
                ) : (
                  "Lead"
                )}
              </h2>
              <div className="flex flex-wrap items-center gap-3">
                <Select label="From" name="campaign" inline value={campaign ?? ""} onChange={(v) => setCampaign(v === "" ? null : v)}>
                  <option value="">Any active campaign</option>
                  {active.map((c) => (
                    <option key={c.id} value={c.id}>
                      {c.name}
                    </option>
                  ))}
                </Select>
                <button type="button" className="btn" onClick={() => void takeNext()} disabled={busy !== undefined || forbidden}>
                  {busy === "next" ? "Taking…" : "Next lead"}
                </button>
              </div>
            </div>
            {next !== undefined && (
              <div className="mb-4">
                <Notice tone="danger">{next}</Notice>
              </div>
            )}
            {logged.form !== undefined && (
              <div className="mb-4">
                <Notice tone="danger">
                  {logged.form}{" "}
                  {lead === null && (
                    <button type="button" className="underline" onClick={() => void takeNext()}>
                      Take the next lead
                    </button>
                  )}
                </Notice>
              </div>
            )}
            {result !== undefined && <p className="mb-4 text-sm">{result}</p>}
            {forbidden ? (
              <Notice tone="danger">
                {card.error?.message} <Link href="/telesales" className="underline">Work as yourself</Link> instead.
              </Notice>
            ) : card.error !== undefined ? (
              <Notice tone="danger">{card.error.message}</Notice>
            ) : card.data === undefined ? (
              <Loading what="your lead" />
            ) : held === undefined ? (
              <EmptyState title="No lead held">
                Press <strong>Next lead</strong> to take one. You hold it for 10 minutes; due callbacks come first. Or run{" "}
                <code className="font-mono">plat telesales leads next</code>.
              </EmptyState>
            ) : (
              <LeadView card={held} now={now} />
            )}
          </section>

          {held !== undefined && (
            <form className="card space-y-4 p-5" onSubmit={submit} noValidate aria-labelledby="call-title">
              <h2 id="call-title" className="text-lg font-semibold">
                The call
              </h2>
              <CallTimer
                seconds={timer.seconds}
                running={timer.running}
                onStart={timer.start}
                onStop={() => {
                  const total = timer.stop();
                  setDraft((d) => ({ ...d, seconds: String(total) }));
                }}
                onReset={() => {
                  timer.reset();
                  setDraft((d) => ({ ...d, seconds: "0" }));
                }}
              />
              <fieldset aria-describedby={logged.fields["outcome"] !== undefined ? "outcome-error" : undefined}>
                <legend className="mb-1 text-sm font-medium">Outcome</legend>
                <div className="flex flex-wrap gap-2">
                  {outcomes.map((o) => (
                    <label key={o} className="flex cursor-pointer items-center gap-2 rounded border border-edge/60 px-3 py-1.5 text-sm has-[:checked]:border-ink has-[:checked]:font-semibold">
                      <input type="radio" name="outcome" value={o} checked={draft.outcome === o} onChange={() => setDraft((d) => ({ ...d, outcome: o }))} />
                      {outcomeText[o]}
                    </label>
                  ))}
                </div>
                {logged.fields["outcome"] !== undefined && (
                  <p id="outcome-error" className="mt-1 text-sm text-danger">
                    {logged.fields["outcome"]}
                  </p>
                )}
              </fieldset>
              <div className="grid gap-4 sm:grid-cols-2">
                <Field
                  label="Seconds"
                  name="seconds"
                  type="number"
                  inputMode="numeric"
                  min={0}
                  max={86400}
                  step={1}
                  value={shownSeconds}
                  readOnly={timer.running}
                  onChange={(e) => setDraft((d) => ({ ...d, seconds: e.target.value }))}
                  error={logged.fields["seconds"]}
                  hint="The timer fills this in when you stop it."
                />
                {draft.outcome === "callback" && (
                  <Field
                    label="Call back at"
                    name="callbackAt"
                    type="datetime-local"
                    value={draft.callbackAt}
                    onChange={(e) => setDraft((d) => ({ ...d, callbackAt: e.target.value }))}
                    error={logged.fields["callbackAt"]}
                    hint="Your local time. It must be in the future."
                  />
                )}
              </div>
              {draft.outcome !== "callback" && logged.fields["callbackAt"] !== undefined && <p className="text-sm text-danger">{logged.fields["callbackAt"]}</p>}
              <TextArea
                label="Notes"
                name="notes"
                value={draft.notes}
                onChange={(e) => setDraft((d) => ({ ...d, notes: e.target.value }))}
                error={logged.fields["notes"]}
                hint="Optional, up to 2,000 characters."
              />
              {draft.outcome === "lost" ? (
                <ConfirmButton
                  label="Log call"
                  question={`Log a lost call on ${held.headline}?`}
                  confirm="Log lost call"
                  busy={busy === "log"}
                  onConfirm={() => void logCall()}
                />
              ) : (
                <button className="btn" disabled={busy !== undefined}>
                  {busy === "log" ? "Logging…" : "Log call"}
                </button>
              )}
              {draft.outcome === "lost" && <p className="text-sm text-muted">A lost lead leaves the queue for good.</p>}
            </form>
          )}
        </div>

        <aside className="space-y-6">
          <ActAs agent={agent} onChange={(a) => setAgent(a)} />
        </aside>
      </div>

      {a2ui === "1" && <AgentStrip path={leadCardPath(agent)} surface="a2ui://telesales/lead-card" watch={watchLeads} onClose={() => setA2ui(null)} />}
    </>
  );
}
