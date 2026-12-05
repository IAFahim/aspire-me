import { useEffect, useState, type FormEvent } from "react";
import { ConfirmButton, EmptyState, Field, Link, Loading, Notice, call, formatDate, useAnnounce, useQuery, useSearchParam, useWiring } from "@plat/ui";
import {
  assetKinds,
  assetsPath,
  assetsWiring,
  assignPath,
  clear,
  formatOn,
  historyPath,
  kindLabel,
  outcomeOf,
  peoplePath,
  personPage,
  returnPath,
  roles,
  useMe,
  watchAssets,
  watchPeople,
  type Asset,
  type AssetHistory,
  type AssetKind,
  type Assets,
  type NewAsset,
  type Outcome,
  type People,
} from "./api.ts";
import { FormProblem, Muted, NeedsRole, OfficeHeader, SelectField } from "./parts.tsx";

function When({ at }: { at: string | null }) {
  if (at === null) return <Muted>Not yet</Muted>;
  return (
    <time dateTime={at} title={formatDate(at)} className="tabular-nums">
      {formatOn(at)}
    </time>
  );
}

function HistoryPanel({ tag, nameOf, onClose }: { tag: string; nameOf: (account: string) => string; onClose: () => void }) {
  const history = useQuery<AssetHistory>(historyPath(tag), watchAssets);
  const rows = (history.data?.assignments ?? []).slice().reverse();
  return (
    <section aria-labelledby="history-title" className="card p-5">
      <div className="mb-3 flex items-baseline justify-between gap-3">
        <h2 id="history-title" className="font-semibold">
          History of <span className="font-mono">{tag}</span>
        </h2>
        <button type="button" className="btn btn-quiet py-1 text-sm" onClick={onClose}>
          Close history
        </button>
      </div>
      {history.error !== undefined ? (
        <Notice tone="danger">{history.error.message}</Notice>
      ) : history.data === undefined ? (
        <Loading what="the history" />
      ) : rows.length === 0 ? (
        <p className="text-sm text-muted">Never assigned. Assign it to someone from the list.</p>
      ) : (
        <table className="w-full text-left text-sm">
          <caption className="sr-only">Every assignment of {tag}, newest first</caption>
          <thead className="text-muted">
            <tr>
              <th scope="col" className="py-1 pr-3 font-medium">
                Held by
              </th>
              <th scope="col" className="py-1 pr-3 font-medium">
                From
              </th>
              <th scope="col" className="py-1 font-medium">
                Returned
              </th>
            </tr>
          </thead>
          <tbody>
            {rows.map((a) => (
              <tr key={a.id} className="border-t border-edge/30">
                <td className="py-1.5 pr-3">
                  <Link href={personPage(a.account)} className="underline-offset-2 hover:underline">
                    {nameOf(a.account)}
                  </Link>
                </td>
                <td className="py-1.5 pr-3">
                  <When at={a.assignedAt} />
                </td>
                <td className="py-1.5">{a.returnedAt === null ? <span className="font-medium">Holds it now</span> : <When at={a.returnedAt} />}</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
    </section>
  );
}

export function AssetsPage() {
  const [assignParam, setAssign] = useSearchParam("assign");
  const [historyParam, setHistory] = useSearchParam("history");
  const me = useMe();
  const admin = me.can(roles.admin);
  const announce = useAnnounce();
  const assets = useQuery<Assets>(assetsPath, watchAssets);
  const people = useQuery<People>(peoplePath(), watchPeople);
  const names = new Map((people.data?.items ?? []).map((p) => [p.account, p.displayName]));
  const nameOf = (account: string) => names.get(account) ?? account;

  const rows = assets.data?.items ?? [];
  const assigning = assignParam === null ? undefined : rows.find((a) => a.tag === assignParam);

  const [form, setForm] = useState<NewAsset>({ tag: "", kind: "laptop" });
  const [added, setAdded] = useState<Outcome>(clear);
  const [holder, setHolder] = useState("");
  const [assigned, setAssigned] = useState<Outcome>(clear);
  const [returned, setReturned] = useState<string | undefined>(undefined);
  const [busy, setBusy] = useState<string | undefined>(undefined);
  const [result, setResult] = useState<string | undefined>(undefined);

  useEffect(() => {
    setAssigned(clear);
    setHolder("");
  }, [assignParam]);

  useWiring(assetsWiring(form, assignParam === null ? null : { tag: assignParam, account: holder }, historyParam, rows.find((a) => a.holder !== null)?.tag));

  const done = (text: string) => {
    setResult(text);
    announce(text);
    assets.refetch();
  };

  const add = async (event: FormEvent) => {
    event.preventDefault();
    setBusy("add");
    setAdded(clear);
    try {
      const made = await call<Asset>({ method: "POST", path: assetsPath, body: { tag: form.tag, kind: form.kind } });
      done(`Added the ${made.kind} ${made.tag}. No one holds it yet.`);
      setForm((f) => ({ ...f, tag: "" }));
    } catch (error) {
      setAdded(outcomeOf(error, ["tag", "kind"]));
    } finally {
      setBusy(undefined);
    }
  };

  const assign = async (event: FormEvent) => {
    event.preventDefault();
    if (assignParam === null) return;
    if (holder === "") {
      setAssigned({ fields: { account: "Pick who gets it." }, form: undefined });
      return;
    }
    setBusy("assign");
    setAssigned(clear);
    try {
      const moved = await call<Asset>({ method: "POST", path: assignPath(assignParam, holder) });
      done(`Assigned ${moved.tag} to ${nameOf(holder)}.`);
      setAssign(null);
    } catch (error) {
      setAssigned(outcomeOf(error, ["account"]));
      assets.refetch();
    } finally {
      setBusy(undefined);
    }
  };

  const giveBack = async (asset: Asset) => {
    setBusy(`return:${asset.tag}`);
    setReturned(undefined);
    try {
      const back = await call<Asset>({ method: "POST", path: returnPath(asset.tag) });
      done(`${back.tag} is back from ${nameOf(asset.holder ?? "")}. It is free to assign.`);
    } catch (error) {
      setReturned(outcomeOf(error, []).form);
      assets.refetch();
    } finally {
      setBusy(undefined);
    }
  };

  return (
    <>
      <OfficeHeader title="Assets" />
      <div className="grid gap-8 lg:grid-cols-[minmax(0,1fr)_19rem]">
        <section aria-labelledby="assets-title">
          <h2 id="assets-title" className="mb-3 text-lg font-semibold">
            Laptops and phones
          </h2>
          {result !== undefined && <p className="mb-3 text-sm">{result}</p>}
          {returned !== undefined && (
            <div className="mb-3">
              <Notice tone="danger">{returned}</Notice>
            </div>
          )}
          {assets.error !== undefined ? (
            <Notice tone="danger">{assets.error.message}</Notice>
          ) : assets.data === undefined ? (
            <Loading what="assets" />
          ) : rows.length === 0 ? (
            <EmptyState title="No assets yet">
              Add a laptop or phone with the form beside this list, or run <code className="font-mono">plat office assets add LT-001 --kind laptop</code>.
            </EmptyState>
          ) : (
            <div className="card overflow-x-auto">
              <table className="w-full text-left">
                <caption className="sr-only">Assets and who holds each, oldest first</caption>
                <thead className="border-b border-edge/40 text-sm text-muted">
                  <tr>
                    <th scope="col" className="px-4 py-2 font-medium">
                      Tag
                    </th>
                    <th scope="col" className="px-4 py-2 font-medium">
                      Kind
                    </th>
                    <th scope="col" className="px-4 py-2 font-medium">
                      Held by
                    </th>
                    <th scope="col" className="px-4 py-2 font-medium">
                      Since
                    </th>
                    <th scope="col" className="px-4 py-2 font-medium">
                      <span className="sr-only">Actions</span>
                    </th>
                  </tr>
                </thead>
                <tbody>
                  {rows.map((a) => (
                    <tr key={a.tag} className={`border-b border-edge/20 last:border-0 ${assignParam === a.tag || historyParam === a.tag ? "bg-ink/5" : ""}`}>
                      <td className="px-4 py-2 font-mono">{a.tag}</td>
                      <td className="px-4 py-2">{kindLabel[a.kind] ?? a.kind}</td>
                      <td className="px-4 py-2">
                        {a.holder === null ? (
                          <Muted>Free</Muted>
                        ) : (
                          <Link href={personPage(a.holder)} className="underline-offset-2 hover:underline">
                            {nameOf(a.holder)}
                          </Link>
                        )}
                      </td>
                      <td className="px-4 py-2">{a.holder === null ? <Muted>–</Muted> : <When at={a.since} />}</td>
                      <td className="px-4 py-2 text-right whitespace-nowrap">
                        <span className="inline-flex gap-1">
                          {admin && a.holder === null && (
                            <button
                              type="button"
                              className="btn py-1 text-sm"
                              aria-pressed={assignParam === a.tag}
                              aria-label={`Assign ${a.tag}`}
                              onClick={() => setAssign(assignParam === a.tag ? null : a.tag)}
                            >
                              Assign
                            </button>
                          )}
                          {admin && a.holder !== null && (
                            <span className="contents [&>button]:py-1 [&>button]:text-sm">
                            <ConfirmButton
                              label="Return"
                              question={`Take ${a.tag} back from ${nameOf(a.holder)}?`}
                              confirm={`Return ${a.tag}`}
                              busy={busy === `return:${a.tag}`}
                              onConfirm={() => void giveBack(a)}
                            />
                            </span>
                          )}
                          <button
                            type="button"
                            className="btn btn-quiet py-1 text-sm"
                            aria-pressed={historyParam === a.tag}
                            aria-label={`History of ${a.tag}`}
                            onClick={() => setHistory(historyParam === a.tag ? null : a.tag)}
                          >
                            History
                          </button>
                        </span>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
          {historyParam !== null && (
            <div className="mt-6">
              <HistoryPanel tag={historyParam} nameOf={nameOf} onClose={() => setHistory(null)} />
            </div>
          )}
        </section>

        <div className="space-y-6">
          {assignParam !== null && admin && (
            <section aria-labelledby="assign-title" className="card p-5">
              <form onSubmit={(e) => void assign(e)} noValidate className="space-y-4">
                <h2 id="assign-title" className="font-semibold">
                  Assign <span className="font-mono">{assignParam}</span>
                </h2>
                {assets.data !== undefined && assigning === undefined && <Notice tone="danger">No asset tagged {assignParam}. Pick one from the list.</Notice>}
                {assigning !== undefined && assigning.holder !== null && (
                  <p className="text-sm text-muted">{nameOf(assigning.holder)} holds it now. Return it first.</p>
                )}
                <FormProblem text={assigned.form} />
                <SelectField label="Give it to" name="account" value={holder} onChange={(e) => setHolder(e.target.value)} error={assigned.fields["account"]}>
                  <option value="">Pick a person…</option>
                  {(people.data?.items ?? []).map((p) => (
                    <option key={p.account} value={p.account}>
                      {p.displayName} ({p.account})
                    </option>
                  ))}
                </SelectField>
                <div className="flex gap-2">
                  <button className="btn" disabled={busy !== undefined}>
                    {busy === "assign" ? "Assigning…" : "Assign"}
                  </button>
                  <button type="button" className="btn btn-quiet" onClick={() => setAssign(null)}>
                    Cancel
                  </button>
                </div>
              </form>
            </section>
          )}

          <section aria-labelledby="add-asset-title" className="card p-5">
            <form onSubmit={(e) => void add(e)} noValidate className="space-y-4">
              <h2 id="add-asset-title" className="font-semibold">
                Add an asset
              </h2>
              {!me.known ? (
                <Loading what="your roles" />
              ) : !admin ? (
                <NeedsRole role={roles.admin} what="Adding, assigning and returning assets" />
              ) : (
                <>
                  <FormProblem text={added.form} />
                  <Field label="Tag" name="tag" mono autoComplete="off" value={form.tag} onChange={(e) => { const value = e.target.value; setForm((f) => ({ ...f, tag: value })); }} error={added.fields["tag"]} hint="Letters, digits, '-', '_' or '.', up to 32." />
                  <SelectField label="Kind" name="kind" value={form.kind} onChange={(e) => { const value = e.target.value as AssetKind; setForm((f) => ({ ...f, kind: value })); }} error={added.fields["kind"]}>
                    {assetKinds.map((k) => (
                      <option key={k} value={k}>
                        {kindLabel[k]}
                      </option>
                    ))}
                  </SelectField>
                  <button className="btn" disabled={busy !== undefined}>
                    {busy === "add" ? "Adding…" : "Add asset"}
                  </button>
                </>
              )}
            </form>
          </section>
        </div>
      </div>
    </>
  );
}
