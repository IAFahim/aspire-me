import { useEffect, useState, type FormEvent } from "react";

type Editable = "displayName" | "team" | "email";
import { EmptyState, Field, Link, Loading, Notice, call, useAnnounce, useQuery, useSearchParam, useWiring } from "@plat/ui";
import {
  clear,
  outcomeOf,
  peoplePath,
  peopleWiring,
  personPage,
  personPath,
  roles,
  useMe,
  watchPeople,
  type NewPerson,
  type Outcome,
  type People,
  type Person,
  type PersonChange,
} from "./api.ts";
import { FormProblem, NeedsRole, OfficeHeader } from "./parts.tsx";

const blank: NewPerson = { account: "", displayName: "", team: "", email: "" };
const personFields = ["account", "displayName", "team", "email"] as const;

function changeOf(person: Person, form: NewPerson): PersonChange {
  const differs = (now: string, was: string) => (now.trim() === was ? null : now);
  return { displayName: differs(form.displayName, person.displayName), team: differs(form.team, person.team), email: differs(form.email, person.email) };
}

export function PeoplePage() {
  const [team, setTeam] = useSearchParam("team");
  const [changing, setChanging] = useSearchParam("change");
  const me = useMe();
  const admin = me.can(roles.admin);
  const announce = useAnnounce();
  const shown = useQuery<People>(peoplePath(team), watchPeople);
  const everyone = useQuery<People>(team === null ? null : peoplePath(), watchPeople);
  const all = team === null ? shown.data : everyone.data;
  const teams = [...new Set((all?.items ?? []).map((p) => p.team))].sort((a, b) => a.localeCompare(b));
  const target = changing === null ? undefined : all?.items.find((p) => p.account === changing);

  const [form, setForm] = useState<NewPerson>(blank);
  const [draft, setDraft] = useState<{ account: string; fields: Partial<Record<Editable, string>> }>({ account: "", fields: {} });
  const [outcome, setOutcome] = useState<Outcome>(clear);
  const [busy, setBusy] = useState(false);
  const [result, setResult] = useState<string | undefined>(undefined);

  useEffect(() => setOutcome(clear), [changing]);

  const typed = target !== undefined && draft.account === target.account ? draft.fields : {};
  const edit = { displayName: typed.displayName ?? target?.displayName ?? "", team: typed.team ?? target?.team ?? "", email: typed.email ?? target?.email ?? "" };
  const type = (field: Editable, value: string) =>
    setDraft((d) => ({ account: target?.account ?? "", fields: { ...(d.account === target?.account ? d.fields : {}), [field]: value } }));

  const change = target === undefined ? null : { account: target.account, body: changeOf(target, { account: target.account, ...edit }) };
  useWiring(peopleWiring(team, form, change));

  const add = async (event: FormEvent) => {
    event.preventDefault();
    setBusy(true);
    setOutcome(clear);
    try {
      const made = await call<Person>({ method: "POST", path: peoplePath(), body: form });
      const text = `Added ${made.displayName} (${made.account}) to ${made.team}.`;
      setResult(text);
      announce(text);
      setForm(blank);
      shown.refetch();
    } catch (error) {
      setOutcome(outcomeOf(error, personFields));
    } finally {
      setBusy(false);
    }
  };

  const save = async (event: FormEvent) => {
    event.preventDefault();
    if (change === null) return;
    setBusy(true);
    setOutcome(clear);
    try {
      const saved = await call<Person>({ method: "PUT", path: personPath(change.account), body: change.body });
      const text = `Saved ${saved.displayName} (${saved.account}).`;
      setResult(text);
      announce(text);
      setChanging(null);
      setDraft({ account: "", fields: {} });
      shown.refetch();
    } catch (error) {
      setOutcome(outcomeOf(error, ["displayName", "team", "email"]));
    } finally {
      setBusy(false);
    }
  };

  const rows = shown.data?.items ?? [];

  return (
    <>
      <OfficeHeader title="People" />
      <div className="grid gap-8 lg:grid-cols-[minmax(0,1fr)_19rem]">
        <section aria-labelledby="people-title">
          <div className="mb-3 flex flex-wrap items-end justify-between gap-3">
            <h2 id="people-title" className="text-lg font-semibold">
              Everyone in the office
            </h2>
            <label className="flex items-center gap-2 text-sm">
              <span className="text-muted">Show</span>
              <select className="input w-auto py-1" value={team ?? ""} onChange={(e) => setTeam(e.target.value === "" ? null : e.target.value)}>
                <option value="">All teams</option>
                {team !== null && !teams.includes(team) && <option value={team}>{team}</option>}
                {teams.map((t) => (
                  <option key={t} value={t}>
                    {t}
                  </option>
                ))}
              </select>
            </label>
          </div>
          {result !== undefined && <p className="mb-3 text-sm">{result}</p>}
          {shown.error !== undefined ? (
            <Notice tone="danger">{shown.error.message}</Notice>
          ) : shown.data === undefined ? (
            <Loading what="people" />
          ) : rows.length === 0 ? (
            <EmptyState title={team === null ? "No one is here yet" : `No one is in ${team}`}>
              {team === null ? (
                <>
                  Add the first person with the form on the right, or run{" "}
                  <code className="font-mono">plat office people add alice --name 'Alice Ng' --team Ops --email alice@example.com</code>.
                </>
              ) : (
                <>Pick another team, or show all teams.</>
              )}
            </EmptyState>
          ) : (
            <div className="card overflow-x-auto">
              <table className="w-full text-left">
                <caption className="sr-only">People, oldest first{team === null ? "" : `, in ${team}`}</caption>
                <thead className="border-b border-edge/40 text-sm text-muted">
                  <tr>
                    <th scope="col" className="px-4 py-2 font-medium">
                      Name
                    </th>
                    <th scope="col" className="px-4 py-2 font-medium">
                      Account
                    </th>
                    <th scope="col" className="px-4 py-2 font-medium">
                      Team
                    </th>
                    <th scope="col" className="px-4 py-2 font-medium">
                      Email
                    </th>
                    {admin && (
                      <th scope="col" className="px-4 py-2 font-medium">
                        <span className="sr-only">Change</span>
                      </th>
                    )}
                  </tr>
                </thead>
                <tbody>
                  {rows.map((p) => (
                    <tr key={p.account} className="border-b border-edge/20 last:border-0">
                      <td className="px-4 py-2">
                        <Link href={personPage(p.account)} className="font-medium underline-offset-2 hover:underline">
                          {p.displayName}
                        </Link>
                      </td>
                      <td className="px-4 py-2 font-mono text-sm">{p.account}</td>
                      <td className="px-4 py-2">{p.team}</td>
                      <td className="px-4 py-2 text-sm break-all">{p.email}</td>
                      {admin && (
                        <td className="px-4 py-2 text-right">
                          <button
                            type="button"
                            className="btn btn-quiet py-1 text-sm"
                            aria-pressed={changing === p.account}
                            aria-label={`Change ${p.displayName}`}
                            onClick={() => setChanging(changing === p.account ? null : p.account)}
                          >
                            Change
                          </button>
                        </td>
                      )}
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </section>

        <section aria-labelledby="person-form-title" className="card h-fit p-5">
          {target !== undefined && admin ? (
            <form onSubmit={(e) => void save(e)} noValidate className="space-y-4">
              <h2 id="person-form-title" className="font-semibold">
                Change {target.displayName}
              </h2>
              <p className="text-sm text-muted">
                The account <code className="font-mono text-xs">{target.account}</code> never changes.
              </p>
              <FormProblem text={outcome.form} />
              <Field label="Display name" name="displayName" autoComplete="off" value={edit.displayName} onChange={(e) => type("displayName", e.target.value)} error={outcome.fields["displayName"]} />
              <Field label="Team" name="team" autoComplete="off" value={edit.team} onChange={(e) => type("team", e.target.value)} error={outcome.fields["team"]} />
              <Field label="Email" name="email" type="email" autoComplete="off" value={edit.email} onChange={(e) => type("email", e.target.value)} error={outcome.fields["email"]} />
              <div className="flex gap-2">
                <button className="btn" disabled={busy}>
                  {busy ? "Saving…" : "Save changes"}
                </button>
                <button type="button" className="btn btn-quiet" onClick={() => setChanging(null)}>
                  Cancel
                </button>
              </div>
            </form>
          ) : (
            <form onSubmit={(e) => void add(e)} noValidate className="space-y-4">
              <h2 id="person-form-title" className="font-semibold">
                Add a person
              </h2>
              {changing !== null && all !== undefined && target === undefined && <Notice tone="danger">No person with the account {changing}.</Notice>}
              {!me.known ? (
                <Loading what="your roles" />
              ) : !admin ? (
                <NeedsRole role={roles.admin} what="Adding and changing people" />
              ) : (
                <>
                  <FormProblem text={outcome.form} />
                  <Field
                    label="Account"
                    name="account"
                    mono
                    autoComplete="off"
                    value={form.account}
                    onChange={(e) => { const value = e.target.value; setForm((f) => ({ ...f, account: value })); }}
                    error={outcome.fields["account"]}
                    hint="Letters, digits, '-', '_' or '.'. It never changes."
                  />
                  <Field label="Display name" name="displayName" autoComplete="off" value={form.displayName} onChange={(e) => { const value = e.target.value; setForm((f) => ({ ...f, displayName: value })); }} error={outcome.fields["displayName"]} />
                  {teams.length > 0 ? (
                    <>
                      <Field label="Team" name="team" autoComplete="off" list="office-teams" value={form.team} onChange={(e) => { const value = e.target.value; setForm((f) => ({ ...f, team: value })); }} error={outcome.fields["team"]} hint="Pick a team or type a new one." />
                      <datalist id="office-teams">
                        {teams.map((t) => (
                          <option key={t} value={t} />
                        ))}
                      </datalist>
                    </>
                  ) : (
                    <Field label="Team" name="team" autoComplete="off" value={form.team} onChange={(e) => { const value = e.target.value; setForm((f) => ({ ...f, team: value })); }} error={outcome.fields["team"]} />
                  )}
                  <Field label="Email" name="email" type="email" autoComplete="off" value={form.email} onChange={(e) => { const value = e.target.value; setForm((f) => ({ ...f, email: value })); }} error={outcome.fields["email"]} />
                  <button className="btn" disabled={busy}>
                    {busy ? "Adding…" : "Add person"}
                  </button>
                </>
              )}
            </form>
          )}
        </section>
      </div>
    </>
  );
}
