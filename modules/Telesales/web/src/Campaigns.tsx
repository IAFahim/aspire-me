import { useState, type FormEvent } from "react";
import { EmptyState, Field, Loading, Notice, call, useAnnounce, useQuery, useSearchParam, useWiring } from "@plat/ui";
import { campaignPath, campaignsPath, campaignsWiring, watchCampaigns, type Campaign, type CampaignList } from "./api.ts";
import { TelesalesHeader, When, clear, outcomeOf, type Outcome } from "./shared.tsx";

function AddCampaign({ name, setName, active, setActive, onAdded }: { name: string; setName: (v: string) => void; active: boolean; setActive: (v: boolean) => void; onAdded: (c: Campaign) => void }) {
  const [outcome, setOutcome] = useState<Outcome>(clear);
  const [busy, setBusy] = useState(false);
  const submit = async (event: FormEvent) => {
    event.preventDefault();
    setBusy(true);
    setOutcome(clear);
    try {
      onAdded(await call<Campaign>({ method: "POST", path: campaignsPath, body: { name, active } }));
      setName("");
      setActive(true);
    } catch (error) {
      setOutcome(outcomeOf(error, ["name"]));
    } finally {
      setBusy(false);
    }
  };
  return (
    <form className="card space-y-3 p-5" onSubmit={(e) => void submit(e)} noValidate aria-labelledby="add-title">
      <h2 id="add-title" className="font-semibold">
        Add a campaign
      </h2>
      {outcome.form !== undefined && <Notice tone="danger">{outcome.form}</Notice>}
      <Field label="Name" name="name" autoComplete="off" value={name} onChange={(e) => setName(e.target.value)} error={outcome.fields["name"]} hint="Unique, 1 to 100 characters." />
      <label className="flex items-center gap-2 text-sm">
        <input type="checkbox" checked={!active} onChange={(e) => setActive(!e.target.checked)} />
        Start it paused, so agents get none of its leads yet
      </label>
      <button className="btn" disabled={busy}>
        {busy ? "Adding…" : "Add campaign"}
      </button>
    </form>
  );
}

function Rename({ campaign, onDone }: { campaign: Campaign; onDone: (c: Campaign | undefined) => void }) {
  const [name, setName] = useState(campaign.name);
  const [outcome, setOutcome] = useState<Outcome>(clear);
  const [busy, setBusy] = useState(false);
  const submit = async (event: FormEvent) => {
    event.preventDefault();
    setBusy(true);
    setOutcome(clear);
    try {
      onDone(await call<Campaign>({ method: "PUT", path: campaignPath(campaign.id), body: { name, active: campaign.active } }));
    } catch (error) {
      setOutcome(outcomeOf(error, ["name"]));
    } finally {
      setBusy(false);
    }
  };
  return (
    <form className="card space-y-3 p-5" onSubmit={(e) => void submit(e)} noValidate aria-labelledby="rename-title">
      <h2 id="rename-title" className="font-semibold">
        Rename {campaign.name}
      </h2>
      {outcome.form !== undefined && <Notice tone="danger">{outcome.form}</Notice>}
      <Field label="New name" name="rename" autoComplete="off" value={name} onChange={(e) => setName(e.target.value)} error={outcome.fields["name"]} />
      <div className="flex gap-2">
        <button className="btn" disabled={busy}>
          {busy ? "Saving…" : "Save name"}
        </button>
        <button type="button" className="btn btn-quiet" onClick={() => onDone(undefined)}>
          Cancel
        </button>
      </div>
    </form>
  );
}

export function Campaigns() {
  const campaigns = useQuery<CampaignList>(campaignsPath, watchCampaigns);
  const [edit, setEdit] = useSearchParam("edit");
  const announce = useAnnounce();
  const [name, setName] = useState("");
  const [active, setActive] = useState(true);
  const [busy, setBusy] = useState<string | undefined>(undefined);
  const [problem, setProblem] = useState<string | undefined>(undefined);
  const [result, setResult] = useState<string | undefined>(undefined);
  const list = campaigns.data?.campaigns ?? [];
  const editing = list.find((c) => c.id === edit);
  const [last, setLast] = useState<Campaign | undefined>(undefined);
  useWiring(campaignsWiring(name, active, editing ?? last));

  const tell = (text: string) => {
    setResult(text);
    announce(text);
    campaigns.refetch();
  };

  const toggle = async (c: Campaign) => {
    setBusy(c.id);
    setProblem(undefined);
    try {
      const saved = await call<Campaign>({ method: "PUT", path: campaignPath(c.id), body: { name: c.name, active: !c.active } });
      setLast(saved);
      tell(saved.active ? `${saved.name} is taking leads again.` : `${saved.name} is paused. Agents get none of its leads.`);
    } catch (error) {
      setProblem(outcomeOf(error, []).form);
    } finally {
      setBusy(undefined);
    }
  };

  return (
    <>
      <TelesalesHeader title="Campaigns" />
      <div className="grid gap-6 lg:grid-cols-[minmax(0,2fr)_minmax(16rem,1fr)]">
        <section aria-labelledby="campaigns-title">
          <h2 id="campaigns-title" className="mb-3 text-lg font-semibold">
            Campaigns
          </h2>
          {problem !== undefined && (
            <div className="mb-3">
              <Notice tone="danger">{problem}</Notice>
            </div>
          )}
          {result !== undefined && <p className="mb-3 text-sm">{result}</p>}
          {campaigns.error !== undefined ? (
            <Notice tone="danger">{campaigns.error.message}</Notice>
          ) : campaigns.data === undefined ? (
            <Loading what="campaigns" />
          ) : list.length === 0 ? (
            <EmptyState title="No campaigns yet">Add one on the right, or run <code className="font-mono">plat telesales campaigns add &quot;Spring renewals&quot;</code>.</EmptyState>
          ) : (
            <table className="card w-full text-left text-sm">
              <caption className="sr-only">Campaigns, oldest first</caption>
              <thead className="border-b border-edge/40 text-muted">
                <tr>
                  <th scope="col" className="px-4 py-2 font-medium">
                    Name
                  </th>
                  <th scope="col" className="px-4 py-2 font-medium">
                    State
                  </th>
                  <th scope="col" className="px-4 py-2 font-medium">
                    Added
                  </th>
                  <th scope="col" className="px-4 py-2">
                    <span className="sr-only">Actions</span>
                  </th>
                </tr>
              </thead>
              <tbody>
                {list.map((c) => (
                  <tr key={c.id} className="table-row border-b border-edge/20 last:border-0">
                    <td className="px-4 py-2 font-medium">{c.name}</td>
                    <td className="px-4 py-2">{c.active ? "Taking leads" : <span className="text-muted">Paused</span>}</td>
                    <td className="px-4 py-2 whitespace-nowrap">
                      <When at={c.createdAt} />
                    </td>
                    <td className="px-4 py-2 text-right whitespace-nowrap">
                      <button type="button" className="btn btn-quiet text-sm" disabled={busy !== undefined} onClick={() => void toggle(c)} aria-label={`${c.active ? "Pause" : "Start"} ${c.name}`}>
                        {busy === c.id ? "Saving…" : c.active ? "Pause" : "Start"}
                      </button>{" "}
                      <button type="button" className="btn btn-quiet text-sm" onClick={() => setEdit(c.id, false)} aria-label={`Rename ${c.name}`}>
                        Rename
                      </button>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
        </section>
        <aside className="space-y-6">
          {editing !== undefined && (
            <Rename
              key={editing.id}
              campaign={editing}
              onDone={(saved) => {
                setEdit(null);
                if (saved !== undefined) {
                  setLast(saved);
                  tell(`Renamed to ${saved.name}.`);
                }
              }}
            />
          )}
          <AddCampaign name={name} setName={setName} active={active} setActive={setActive} onAdded={(c) => tell(`Added ${c.name}${c.active ? "" : ", paused"}.`)} />
        </aside>
      </div>
    </>
  );
}
