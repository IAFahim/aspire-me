import { useId, useState, type FormEvent } from "react";
import { EmptyState, Field, Loading, Notice, call, useAnnounce, useQuery, useWiring } from "@plat/ui";
import { ouLabel, paths, policiesWiring, watchOus, watchPolicies, type Items, type OrgUnit, type Policy, type PolicySettings } from "./api.ts";
import { Header, Ident, OuLink, OuSelect, appsText, chip, clear, outcomeOf, type Outcome } from "./parts.tsx";

interface Draft {
  name: string;
  minPasswordLength: string;
  screenLockMinutes: string;
  usbStorage: "" | "allow" | "deny";
  wallpaper: string;
  apps: string;
}

const empty: Draft = { name: "", minPasswordLength: "", screenLockMinutes: "", usbStorage: "", wallpaper: "", apps: "" };

function draftOf(policy: Policy): Draft {
  const s = policy.settings;
  return {
    name: policy.name,
    minPasswordLength: s.minPasswordLength == null ? "" : String(s.minPasswordLength),
    screenLockMinutes: s.screenLockMinutes == null ? "" : String(s.screenLockMinutes),
    usbStorage: s.usbStorage == null ? "" : s.usbStorage ? "allow" : "deny",
    wallpaper: s.wallpaper ?? "",
    apps: s.apps == null ? "" : s.apps.join(", "),
  };
}

const whole = (text: string): number | undefined => (text.trim() === "" ? undefined : Number(text.trim()));

export function settingsOf(draft: Draft): PolicySettings {
  const settings: PolicySettings = {};
  const min = whole(draft.minPasswordLength);
  const lock = whole(draft.screenLockMinutes);
  if (min !== undefined) settings.minPasswordLength = min;
  if (lock !== undefined) settings.screenLockMinutes = lock;
  if (draft.usbStorage !== "") settings.usbStorage = draft.usbStorage === "allow";
  if (draft.wallpaper.trim() !== "") settings.wallpaper = draft.wallpaper.trim();
  const apps = draft.apps
    .split(",")
    .map((a) => a.trim())
    .filter((a) => a !== "");
  if (apps.length > 0) settings.apps = apps;
  return settings;
}

function Settings({ settings }: { settings: PolicySettings }) {
  const parts: [string, string][] = [];
  if (settings.minPasswordLength != null) parts.push(["Password", `${settings.minPasswordLength}+ characters`]);
  if (settings.screenLockMinutes != null) parts.push(["Screen lock", settings.screenLockMinutes === 0 ? "never" : `${settings.screenLockMinutes} min`]);
  if (settings.usbStorage != null) parts.push(["USB storage", settings.usbStorage ? "allowed" : "denied"]);
  if (settings.wallpaper != null) parts.push(["Wallpaper", settings.wallpaper]);
  if (settings.apps != null) parts.push(["Apps", appsText(settings.apps)]);
  if (parts.length === 0) return <span className="text-sm text-muted">Sets nothing.</span>;
  return (
    <dl className="grid gap-x-4 gap-y-0.5 text-sm sm:grid-cols-[auto_minmax(0,1fr)]">
      {parts.map(([k, v]) => (
        <div key={k} className="contents">
          <dt className="text-muted">{k}</dt>
          <dd className={k === "Wallpaper" || k === "Apps" ? "font-mono text-xs break-all" : "tabular-nums"}>{v}</dd>
        </div>
      ))}
    </dl>
  );
}

export function PoliciesPage() {
  const policies = useQuery<Items<Policy>>(paths.policies, watchPolicies);
  const ous = useQuery<Items<OrgUnit>>(paths.ous, watchOus);
  const announce = useAnnounce();
  const usbId = useId();
  const linkPolicyId = useId();
  const [draft, setDraft] = useState<Draft>(empty);
  const [set, setSet] = useState<Outcome>(clear);
  const [linkPolicy, setLinkPolicy] = useState("");
  const [linkOu, setLinkOu] = useState("");
  const [link, setLink] = useState<Outcome>(clear);
  const [rowError, setRowError] = useState<string | undefined>(undefined);
  const [busy, setBusy] = useState<string | undefined>(undefined);
  const [result, setResult] = useState<string | undefined>(undefined);
  const settings = settingsOf(draft);
  const chosenPolicy = linkPolicy !== "" ? linkPolicy : (policies.data?.items[0]?.name ?? "");
  useWiring(policiesWiring(draft.name, settings, chosenPolicy, linkOu));

  const update = (changes: Partial<Draft>) => setDraft((d) => ({ ...d, ...changes }));

  const run = async (key: string, request: () => Promise<unknown>, success: string, fail: (error: unknown) => void) => {
    setBusy(key);
    setResult(undefined);
    setRowError(undefined);
    try {
      await request();
      setResult(success);
      announce(success);
      policies.refetch();
      return true;
    } catch (error) {
      fail(error);
      return false;
    } finally {
      setBusy(undefined);
    }
  };

  const save = async (event: FormEvent) => {
    event.preventDefault();
    setSet(clear);
    const name = draft.name.trim().toLowerCase();
    await run("set", () => call({ method: "PUT", path: paths.policy(name), body: settings }), `Saved policy ${name}.`, (e) =>
      setSet(outcomeOf(e, ["policy", "minPasswordLength", "screenLockMinutes", "usbStorage", "wallpaper", "apps"])),
    );
  };

  const linkTo = async (event: FormEvent) => {
    event.preventDefault();
    setLink(clear);
    await run("link", () => call({ method: "POST", path: paths.links(chosenPolicy, linkOu) }), `${chosenPolicy} is linked to ${ouLabel(linkOu)}.`, (e) => setLink(outcomeOf(e, ["policy", "ou"])));
  };

  return (
    <>
      <Header title="Policies" />
      <p className="mb-6 max-w-prose text-sm text-muted">
        A policy is a set of settings linked to OUs. For a user or a PC, each setting comes from the nearest OU on its path that sets it: deeper links win, and at one OU the earliest link
        wins. The apps setting decides which modules show.
      </p>
      {result !== undefined && <p className="mb-4 text-sm">{result}</p>}
      {rowError !== undefined && (
        <div className="mb-4">
          <Notice tone="danger">{rowError}</Notice>
        </div>
      )}

      <div className="grid gap-8 lg:grid-cols-[minmax(0,3fr)_minmax(18rem,2fr)]">
        <section aria-labelledby="policies-title" className="min-w-0">
          <h2 id="policies-title" className="sr-only">
            Policies
          </h2>
          {policies.error !== undefined ? (
            <Notice tone="danger">{policies.error.message}</Notice>
          ) : policies.data === undefined ? (
            <Loading what="policies" />
          ) : policies.data.items.length === 0 ? (
            <EmptyState title="No policies yet">
              Set one with the form on the right, then link it to an OU. Try <code className="font-mono">plat directory policies set baseline --apps '*'</code>.
            </EmptyState>
          ) : (
            <ul className="space-y-4">
              {policies.data.items.map((p) => (
                <li key={p.id} className="card p-5">
                  <div className="mb-3 flex flex-wrap items-baseline justify-between gap-3">
                    <h3 className="font-semibold">
                      <Ident>{p.name}</Ident>
                    </h3>
                    <button type="button" className="btn btn-quiet text-sm" onClick={() => setDraft(draftOf(p))}>
                      Edit settings
                    </button>
                  </div>
                  <Settings settings={p.settings} />
                  <h4 className="mt-4 mb-1 text-sm text-muted">Linked to</h4>
                  {p.links.length === 0 ? (
                    <p className="text-sm text-muted">No OU yet, so it applies nowhere. Link it with the form on the right.</p>
                  ) : (
                    <ul className="flex flex-wrap gap-2">
                      {p.links.map((l) => (
                        <li key={l} className={`${chip} flex items-center gap-2`}>
                          <OuLink path={l} />
                          <button
                            type="button"
                            className="rounded border-l border-edge/40 pl-2 font-sans text-muted underline underline-offset-2 hover:text-danger"
                            aria-label={`Unlink ${p.name} from ${ouLabel(l)}`}
                            disabled={busy !== undefined}
                            onClick={() =>
                              void run(`unlink-${p.name}-${l}`, () => call({ method: "DELETE", path: paths.links(p.name, l) }), `${p.name} is no longer linked to ${ouLabel(l)}.`, (e) =>
                                setRowError(outcomeOf(e, []).form),
                              )
                            }
                          >
                            Unlink
                          </button>
                        </li>
                      ))}
                    </ul>
                  )}
                </li>
              ))}
            </ul>
          )}
        </section>

        <div className="space-y-6">
          <form className="card space-y-4 p-5" onSubmit={(e) => void save(e)} noValidate>
            <h2 className="font-semibold">Set a policy</h2>
            <p className="text-sm text-muted">Saving replaces all of the policy's settings. Leave a box empty to not set it.</p>
            {set.form !== undefined && <Notice tone="danger">{set.form}</Notice>}
            <Field label="Name" name="policy-name" mono autoComplete="off" value={draft.name} onChange={(e) => update({ name: e.target.value })} error={set.fields["policy"]} />
            <div className="grid gap-4 sm:grid-cols-2">
              <Field
                label="Minimum password length"
                name="min-password-length"
                type="number"
                inputMode="numeric"
                min={1}
                max={128}
                value={draft.minPasswordLength}
                onChange={(e) => update({ minPasswordLength: e.target.value })}
                error={set.fields["minPasswordLength"]}
                hint="1 to 128."
              />
              <Field
                label="Screen lock minutes"
                name="screen-lock-minutes"
                type="number"
                inputMode="numeric"
                min={0}
                max={1440}
                value={draft.screenLockMinutes}
                onChange={(e) => update({ screenLockMinutes: e.target.value })}
                error={set.fields["screenLockMinutes"]}
                hint="0 to 1,440. 0 never locks."
              />
            </div>
            <div className="field">
              <label htmlFor={usbId} className="mb-1 block text-sm font-medium">
                USB storage
              </label>
              <select id={usbId} className="input" value={draft.usbStorage} onChange={(e) => update({ usbStorage: e.target.value as Draft["usbStorage"] })}>
                <option value="">Not set</option>
                <option value="allow">Allow</option>
                <option value="deny">Deny</option>
              </select>
            </div>
            <Field label="Wallpaper" name="wallpaper" mono autoComplete="off" placeholder="https://" value={draft.wallpaper} onChange={(e) => update({ wallpaper: e.target.value })} error={set.fields["wallpaper"]} hint="An https:// address." />
            <Field
              label="Apps"
              name="apps"
              mono
              autoComplete="off"
              value={draft.apps}
              onChange={(e) => update({ apps: e.target.value })}
              error={set.fields["apps"]}
              hint={
                <>
                  <Ident>*</Ident> for every installed module, or module names with commas, like <Ident>directory, pingpong</Ident>.
                </>
              }
            />
            <div className="flex gap-2">
              <button className="btn" disabled={busy !== undefined}>
                {busy === "set" ? "Saving…" : "Save policy"}
              </button>
              <button type="button" className="btn btn-quiet" onClick={() => setDraft(empty)}>
                Clear
              </button>
            </div>
          </form>

          <form className="card space-y-4 p-5" onSubmit={(e) => void linkTo(e)} noValidate>
            <h2 className="font-semibold">Link a policy to an OU</h2>
            {link.form !== undefined && <Notice tone="danger">{link.form}</Notice>}
            <div className="field">
              <label htmlFor={linkPolicyId} className="mb-1 block text-sm font-medium">
                Policy
              </label>
              <select id={linkPolicyId} className="input font-mono" value={chosenPolicy} onChange={(e) => setLinkPolicy(e.target.value)}>
                {(policies.data?.items ?? []).map((p) => (
                  <option key={p.id} value={p.name}>
                    {p.name}
                  </option>
                ))}
              </select>
              {link.fields["policy"] !== undefined && <p className="mt-1 text-sm text-danger">{link.fields["policy"]}</p>}
            </div>
            <OuSelect ous={ous.data?.items ?? []} value={linkOu} onChange={setLinkOu} hint="It applies to this OU and every OU below it." />
            {link.fields["ou"] !== undefined && <p className="text-sm text-danger">{link.fields["ou"]}</p>}
            <button className="btn" disabled={busy !== undefined || chosenPolicy === ""}>
              {busy === "link" ? "Linking…" : "Link policy"}
            </button>
          </form>
        </div>
      </div>
    </>
  );
}
