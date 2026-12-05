import { useState, type FormEvent } from "react";
import {
  EmptyState,
  Field,
  Link,
  Loading,
  Notice,
  ProblemError,
  call,
  formatAgo,
  navigate,
  useAnnounce,
  useLocation,
  useQuery,
  useSearchParam,
  useWiring,
  withSearch,
} from "@plat/ui";
import {
  campaignsPath,
  leadPath,
  leadsPath,
  leadsWiring,
  statusText,
  statuses,
  watchCampaigns,
  watchLeads,
  type Campaign,
  type CampaignList,
  type Lead,
  type LeadBody,
  type LeadList,
} from "./api.ts";
import { Select, TelesalesHeader, clear, outcomeOf, type Outcome } from "./shared.tsx";

export const pageSize = 25;
const leadFields = ["campaign", "name", "company", "phone"] as const;

interface Draft {
  campaign: string;
  name: string;
  company: string;
  phone: string;
}

const empty: Draft = { campaign: "", name: "", company: "", phone: "" };

const bodyOf = (draft: Draft): LeadBody => ({ name: draft.name, company: draft.company.trim() === "" ? null : draft.company, phone: draft.phone });

function LeadFields({ draft, set, errors }: { draft: Draft; set: (change: Partial<Draft>) => void; errors: Outcome["fields"] }) {
  return (
    <>
      <Field label="Name" name="name" autoComplete="off" value={draft.name} onChange={(e) => set({ name: e.target.value })} error={errors["name"]} hint="The person to call, 1 to 100 characters." />
      <Field label="Company" name="company" autoComplete="off" value={draft.company} onChange={(e) => set({ company: e.target.value })} error={errors["company"]} hint="Optional." />
      <Field
        label="Phone"
        name="phone"
        mono
        autoComplete="off"
        inputMode="tel"
        value={draft.phone}
        onChange={(e) => set({ phone: e.target.value })}
        error={errors["phone"]}
        hint="Digits, spaces, '+', '-', '(' or ')'. Kept as you type it."
      />
    </>
  );
}

function AddLead({ campaigns, filter, onDraft, onAdded }: { campaigns: readonly Campaign[]; filter: string | null; onDraft: (draft: Draft) => void; onAdded: (lead: Lead) => void }) {
  const [draft, setDraft] = useState<Draft>(empty);
  const [outcome, setOutcome] = useState<Outcome>(clear);
  const [busy, setBusy] = useState(false);
  const campaign = draft.campaign || filter || campaigns[0]?.id || "";
  const set = (change: Partial<Draft>) => {
    const next = { ...draft, ...change };
    setDraft(next);
    onDraft({ ...next, campaign: next.campaign || campaign });
  };

  const submit = async (event: FormEvent) => {
    event.preventDefault();
    setBusy(true);
    setOutcome(clear);
    try {
      const lead = await call<Lead>({ method: "POST", path: leadsPath(null, null, null), body: { campaign, ...bodyOf(draft) } });
      setDraft({ ...empty, campaign: draft.campaign });
      onDraft({ ...empty, campaign });
      onAdded(lead);
    } catch (error) {
      setOutcome(outcomeOf(error, leadFields));
    } finally {
      setBusy(false);
    }
  };

  if (campaigns.length === 0) {
    return (
      <EmptyState title="Add a campaign first">
        Leads belong to a campaign. Open <Link href="/telesales/campaigns" className="underline">
          Campaigns
        </Link> and add one.
      </EmptyState>
    );
  }

  return (
    <form className="card space-y-3 p-5" onSubmit={(e) => void submit(e)} noValidate aria-labelledby="add-title">
      <h2 id="add-title" className="font-semibold">
        Add a lead
      </h2>
      {outcome.form !== undefined && <Notice tone="danger">{outcome.form}</Notice>}
      <div className="grid items-start gap-3 sm:grid-cols-2 xl:grid-cols-4">
        <Select label="Campaign" name="campaign" value={campaign} onChange={(v) => set({ campaign: v })} error={outcome.fields["campaign"]}>
          {campaigns.map((c) => (
            <option key={c.id} value={c.id}>
              {c.name}
              {c.active ? "" : " (paused)"}
            </option>
          ))}
        </Select>
        <LeadFields draft={{ ...draft, campaign }} set={set} errors={outcome.fields} />
      </div>
      <button className="btn" disabled={busy}>
        {busy ? "Adding…" : "Add lead"}
      </button>
    </form>
  );
}

function EditLead({ lead, onDone }: { lead: Lead; onDone: (lead: Lead | undefined) => void }) {
  const [draft, setDraft] = useState<Draft>({ campaign: lead.campaign, name: lead.name, company: lead.company ?? "", phone: lead.phone });
  const [outcome, setOutcome] = useState<Outcome>(clear);
  const [busy, setBusy] = useState(false);

  const submit = async (event: FormEvent) => {
    event.preventDefault();
    setBusy(true);
    setOutcome(clear);
    try {
      onDone(await call<Lead>({ method: "PUT", path: leadPath(lead.id), body: bodyOf(draft) }));
    } catch (error) {
      setOutcome(outcomeOf(error, leadFields));
    } finally {
      setBusy(false);
    }
  };

  return (
    <form className="card space-y-3 p-5" onSubmit={(e) => void submit(e)} noValidate aria-labelledby="edit-title">
      <h2 id="edit-title" className="font-semibold">
        Edit {lead.name}
      </h2>
      {outcome.form !== undefined && <Notice tone="danger">{outcome.form}</Notice>}
      <div className="grid items-start gap-3 sm:grid-cols-3">
        <LeadFields draft={draft} set={(change) => setDraft((d) => ({ ...d, ...change }))} errors={outcome.fields} />
      </div>
      <div className="flex gap-2">
        <button className="btn" disabled={busy}>
          {busy ? "Saving…" : "Save lead"}
        </button>
        <button type="button" className="btn btn-quiet" onClick={() => onDone(undefined)}>
          Cancel
        </button>
      </div>
    </form>
  );
}

function LeadRows({ leads, names, onEdit }: { leads: readonly Lead[]; names: ReadonlyMap<string, string>; onEdit: (lead: Lead) => void }) {
  return (
    <div className="card overflow-x-auto">
      <table className="w-full text-left text-sm">
        <caption className="sr-only">Leads, oldest first</caption>
        <thead className="border-b border-edge/40 text-muted">
          <tr>
            <th scope="col" className="px-4 py-2 font-medium">
              Name
            </th>
            <th scope="col" className="px-4 py-2 font-medium">
              Phone
            </th>
            <th scope="col" className="px-4 py-2 font-medium">
              Campaign
            </th>
            <th scope="col" className="px-4 py-2 font-medium">
              Status
            </th>
            <th scope="col" className="px-4 py-2 font-medium">
              Held by
            </th>
            <th scope="col" className="px-4 py-2 font-medium">
              Last called
            </th>
            <th scope="col" className="px-4 py-2">
              <span className="sr-only">Actions</span>
            </th>
          </tr>
        </thead>
        <tbody>
          {leads.map((lead) => (
            <tr key={lead.id} className="table-row border-b border-edge/20 last:border-0">
              <td className="px-4 py-2">
                <span className="font-medium whitespace-nowrap">{lead.name}</span>
                {lead.company !== null && <span className="block text-muted">{lead.company}</span>}
              </td>
              <td className="px-4 py-2 font-mono whitespace-nowrap tabular-nums">{lead.phone}</td>
              <td className="px-4 py-2 whitespace-nowrap">{names.get(lead.campaign) ?? <span className="font-mono text-xs">{lead.campaign}</span>}</td>
              <td className="px-4 py-2 whitespace-nowrap">
                {statusText[lead.status]}
                {lead.callbackAt !== null && (
                  <span className="block text-muted">
                    due <time dateTime={lead.callbackAt}>{formatAgo(lead.callbackAt)}</time>
                  </span>
                )}
              </td>
              <td className="px-4 py-2 font-mono">{lead.heldBy ?? <span className="font-sans text-muted">Nobody</span>}</td>
              <td className="px-4 py-2 whitespace-nowrap">
                {lead.lastCalledAt === null ? <span className="text-muted">Never</span> : <time dateTime={lead.lastCalledAt}>{formatAgo(lead.lastCalledAt)}</time>}
              </td>
              <td className="px-4 py-2 text-right">
                <button type="button" className="btn btn-quiet text-sm" onClick={() => onEdit(lead)} aria-label={`Edit ${lead.name}`}>
                  Edit
                </button>
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

export function Leads() {
  const location = useLocation();
  const [campaign] = useSearchParam("campaign");
  const [status] = useSearchParam("status");
  const [after] = useSearchParam("after");
  const [edit, setEdit] = useSearchParam("edit");
  const leads = useQuery<LeadList>(leadsPath(campaign, status, after, pageSize), watchLeads);
  const campaigns = useQuery<CampaignList>(campaignsPath, watchCampaigns);
  const editing = useQuery<Lead>(edit === null ? null : leadPath(edit), watchLeads);
  const announce = useAnnounce();
  const [draft, setDraft] = useState<Draft>(empty);
  const [result, setResult] = useState<string | undefined>(undefined);
  const list = campaigns.data?.campaigns ?? [];
  const names = new Map(list.map((c) => [c.id, c.name]));
  useWiring(leadsWiring(campaign, status, after, editing.data, { ...bodyOf(draft), name: draft.name, campaign: draft.campaign || undefined }));

  const filter = (changes: Record<string, string | null>) => navigate(withSearch(location, { ...changes, after: null }), { replace: true });
  const badFilter = leads.error instanceof ProblemError && leads.error.status === 400;

  const tell = (text: string) => {
    setResult(text);
    announce(text);
    leads.refetch();
  };

  return (
    <>
      <TelesalesHeader title="Leads" />
      <div className="space-y-6">
        <div className="space-y-6">
          {edit !== null &&
            (editing.data !== undefined ? (
              <EditLead
                key={editing.data.id}
                lead={editing.data}
                onDone={(saved) => {
                  setEdit(null);
                  if (saved !== undefined) tell(`Saved ${saved.name}.`);
                }}
              />
            ) : editing.error !== undefined ? (
              <Notice tone="danger">{editing.error.message}</Notice>
            ) : (
              <Loading what="the lead" />
            ))}
          {campaigns.data === undefined ? (
            <Loading what="campaigns" />
          ) : (
            <AddLead campaigns={list} filter={campaign} onDraft={setDraft} onAdded={(lead) => tell(`Added ${lead.name} to ${names.get(lead.campaign) ?? "the campaign"}.`)} />
          )}
        </div>
        <section aria-labelledby="leads-title">
          <div className="mb-3 flex flex-wrap items-end justify-between gap-3">
            <h2 id="leads-title" className="text-lg font-semibold">
              {after === null ? "Leads" : "Leads, later page"}
            </h2>
            <div className="flex flex-wrap gap-3">
              <Select label="Campaign" name="filter-campaign" inline value={campaign ?? ""} onChange={(v) => filter({ campaign: v === "" ? null : v })}>
                <option value="">All campaigns</option>
                {list.map((c) => (
                  <option key={c.id} value={c.id}>
                    {c.name}
                  </option>
                ))}
              </Select>
              <Select label="Status" name="filter-status" inline value={status ?? ""} onChange={(v) => filter({ status: v === "" ? null : v })}>
                <option value="">Any status</option>
                {statuses.map((s) => (
                  <option key={s} value={s}>
                    {statusText[s]}
                  </option>
                ))}
              </Select>
            </div>
          </div>
          {result !== undefined && <p className="mb-3 text-sm">{result}</p>}
          {badFilter ? (
            <Notice tone="danger">
              {leads.error?.message}{" "}
              <button type="button" className="underline" onClick={() => filter({ campaign: null, status: null })}>
                Clear the filters
              </button>
            </Notice>
          ) : leads.error !== undefined ? (
            <Notice tone="danger">{leads.error.message}</Notice>
          ) : leads.data === undefined ? (
            <Loading what="leads" />
          ) : leads.data.leads.length === 0 ? (
            <EmptyState title={campaign !== null || status !== null || after !== null ? "No leads match" : "No leads yet"}>
              {campaign !== null || status !== null
                ? "Pick another campaign or status, or add a lead on the right."
                : "Add a lead on the right, or run plat telesales leads add 'Ada Byron' --campaign <id> --phone '+44 20 7946 0001'."}
            </EmptyState>
          ) : (
            <LeadRows leads={leads.data.leads} names={names} onEdit={(lead) => setEdit(lead.id, false)} />
          )}
          <nav aria-label="Pages of leads" className="mt-3 flex gap-2">
            {after !== null && (
              <button type="button" className="btn btn-quiet text-sm" onClick={() => navigate(withSearch(location, { after: null }))}>
                First page
              </button>
            )}
            {leads.data?.next != null && (
              <button type="button" className="btn btn-quiet text-sm" onClick={() => navigate(withSearch(location, { after: leads.data?.next ?? null }))}>
                Next page
              </button>
            )}
          </nav>
        </section>

      </div>
    </>
  );
}
