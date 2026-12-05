import { useEffect, useId } from "react";
import {
  AgentStrip,
  EmptyState,
  Link,
  Loading,
  Notice,
  ProblemError,
  navigate,
  plural,
  useLocation,
  useQuery,
  useSearchParam,
  useWiring,
  withSearch,
} from "@plat/ui";
import {
  deskWiring,
  everything,
  ouLabel,
  pages,
  paths,
  watchAll,
  type Computer,
  type Desk,
  type DeskStep,
  type Effective,
  type Items,
  type User,
} from "./api.ts";
import { Header, Ident, OuLink, appsText } from "./parts.tsx";

interface Source {
  policy: string | undefined;
  ou: string | undefined;
  text: string;
}

function sourceFor(step: DeskStep, effective: Effective | undefined): Source {
  if (step.stage === "installed") return { policy: undefined, ou: undefined, text: "Platform:Modules, the modules this host runs" };
  const apps = effective?.apps;
  if (apps != null) return { policy: apps.policy, ou: apps.ou, text: step.source };
  return { policy: undefined, ou: undefined, text: step.source === "default" ? "No policy sets apps here, so everything passes" : step.source };
}

const appRow = "flex items-center gap-2 rounded border px-2 py-1 text-sm";
const kept = "border-edge/50 bg-exchange";
const dropped = "border-dashed border-edge/40 text-muted";
const dot = "size-2.5 shrink-0 rounded-full";

const stageTitle = { installed: "Installed", computer: "This PC allows", user: "This user allows" } as const;

function SourceLine({ source }: { source: Source }) {
  if (source.policy === undefined || source.ou === undefined) return <p className="text-xs text-muted">{source.text}</p>;
  return (
    <p className="text-xs text-muted">
      policy <Ident className="text-ink">{source.policy}</Ident> at <OuLink path={source.ou} />
    </p>
  );
}

function Stage({ step, before, source, index }: { step: DeskStep; before: readonly string[]; source: Source; index: number }) {
  const dropped = before.filter((m) => !step.modules.includes(m));
  const all = step.allowed.includes(everything);
  return (
    <li className="card relative flex min-w-0 flex-col p-4 md:after:absolute md:after:top-1/2 md:after:-right-[0.7rem] md:after:z-10 md:after:-translate-y-1/2 md:after:text-muted md:after:content-['→']">
      <p className="text-xs font-medium tracking-wide text-muted tabular-nums">Step {index + 1}</p>
      <h3 className="font-semibold">{stageTitle[step.stage]}</h3>
      <p className="mt-1 mb-3 text-sm">
        {step.stage === "installed" ? (
          plural(step.modules.length, "module", "modules")
        ) : all ? (
          <>
            <Ident>*</Ident> <span className="text-muted">everything</span>
          </>
        ) : (
          <>
            only <Ident>{appsText(step.allowed)}</Ident>
          </>
        )}
      </p>
      <ul className="mb-3 flex flex-1 flex-col gap-1.5" aria-label={`Apps after step ${index + 1}`}>
        {step.modules.map((m) => (
          <li key={m} className={`${appRow} ${kept}`}>
            <span aria-hidden="true" className={dot} style={{ background: `var(--color-lamp-${m}, var(--color-ink))` }} />
            <span className="font-mono">{m}</span>
          </li>
        ))}
        {dropped.map((m) => (
          <li key={m} className={`${appRow} ${dropped}`}>
            <span aria-hidden="true" className={`${dot} border border-edge`} />
            <span className="font-mono line-through">{m}</span>
            <span className="ml-auto text-xs">stopped here</span>
          </li>
        ))}
        {step.modules.length === 0 && dropped.length === 0 && <li className="text-sm text-muted">Nothing reaches this step.</li>}
      </ul>
      <SourceLine source={source} />
    </li>
  );
}

function Picker({ label, value, options, onChange, empty }: { label: string; value: string; options: { value: string; text: string }[]; onChange: (v: string) => void; empty: string }) {
  const id = useId();
  return (
    <div className="field min-w-48">
      <label htmlFor={id} className="mb-1 block text-sm font-medium">
        {label}
      </label>
      <select id={id} className="input font-mono" value={value} onChange={(e) => onChange(e.target.value)} disabled={options.length === 0}>
        {options.length === 0 && <option value="">{empty}</option>}
        {options.map((o) => (
          <option key={o.value} value={o.value}>
            {o.text}
          </option>
        ))}
      </select>
    </div>
  );
}

function Funnel({ desk, pc, person }: { desk: Desk; pc: Effective | undefined; person: Effective | undefined }) {
  const installed = desk.steps[0]?.modules ?? [];
  const policies = [undefined, pc, person];
  const stoppedAt = (m: string) => desk.steps.findIndex((s) => !s.modules.includes(m));
  return (
    <>
      <ol className="grid gap-3 md:grid-cols-4" aria-label="From installed to the desk">
        {desk.steps.map((step, i) => (
          <Stage key={step.stage} step={step} index={i} before={i === 0 ? [] : (desk.steps[i - 1]?.modules ?? [])} source={sourceFor(step, policies[i])} />
        ))}
        <li className="card flex min-w-0 flex-col border-lamp-directory p-4" style={{ borderWidth: 2 }}>
          <p className="text-xs font-medium tracking-wide text-muted">Result</p>
          <h3 className="font-semibold">On the desk</h3>
          <p className="mt-1 mb-3 text-sm tabular-nums">
            {desk.usable.length} of {installed.length}
          </p>
          {desk.usable.length === 0 ? (
            <p className="text-sm">Nothing shows. The user sees an empty switchboard on this PC.</p>
          ) : (
            <ul className="flex flex-col gap-1.5">
              {desk.usable.map((m) => (
                <li key={m} className={`${appRow} ${kept}`}>
                  <span aria-hidden="true" className={dot} style={{ background: `var(--color-lamp-${m}, var(--color-ink))` }} />
                  <span className="font-mono font-semibold">{m}</span>
                </li>
              ))}
            </ul>
          )}
        </li>
      </ol>

      <section className="card mt-6 overflow-x-auto p-5" aria-labelledby="why-title">
        <h2 id="why-title" className="mb-3 font-semibold">
          Why each app shows or not
        </h2>
        <table className="w-full text-left text-sm">
          <caption className="sr-only">Each installed app at each step, with the policy and OU that decide it</caption>
          <thead className="border-b border-edge/40 text-muted">
            <tr>
              <th scope="col" className="py-2 pr-4 font-medium">
                App
              </th>
              <th scope="col" className="py-2 pr-4 font-medium">
                PC <Ident>{desk.computer}</Ident>
              </th>
              <th scope="col" className="py-2 pr-4 font-medium">
                User <Ident>{desk.user}</Ident>
              </th>
              <th scope="col" className="py-2 font-medium">
                Shows
              </th>
            </tr>
          </thead>
          <tbody>
            {installed.map((m) => {
              const at = stoppedAt(m);
              return (
                <tr key={m} className="border-b border-edge/20 align-top last:border-0">
                  <th scope="row" className="py-2 pr-4 font-mono font-normal">
                    {m}
                  </th>
                  {[1, 2].map((i) => {
                    const step = desk.steps[i];
                    if (step === undefined) return <td key={i} />;
                    const source = sourceFor(step, policies[i]);
                    const reached = at === -1 || at >= i;
                    return (
                      <td key={i} className="py-2 pr-4">
                        {!reached ? (
                          <span className="text-muted">Not reached</span>
                        ) : at === i ? (
                          <span className="font-medium text-danger">Stopped</span>
                        ) : (
                          <span>Allowed{step.allowed.includes(everything) ? " (*)" : ""}</span>
                        )}
                        {reached && <SourceLine source={source} />}
                      </td>
                    );
                  })}
                  <td className="py-2">{at === -1 ? <span className="font-semibold">Yes</span> : <span className="text-danger">No</span>}</td>
                </tr>
              );
            })}
          </tbody>
        </table>
      </section>
    </>
  );
}

function AllOrNone({ desk, pc }: { desk: Desk; pc: Effective | undefined }) {
  const computer = desk.steps[1];
  const pcOu = pc?.ou ?? "";
  return (
    <section className="card mt-6 p-5" aria-labelledby="rule-title">
      <h2 id="rule-title" className="mb-2 font-semibold">
        All of them or some of them, per PC
      </h2>
      <div className="grid gap-4 text-sm md:grid-cols-3">
        <div>
          <p className="font-medium">An app shows only if every step lets it through.</p>
          <p className="mt-1 text-muted">
            Installed, then the PC's apps, then the user's. Each step can only take apps away, so the narrowest list wins.
          </p>
        </div>
        <div>
          <p className="font-medium">
            <Ident>*</Ident> lets everything through
          </p>
          <p className="mt-1 text-muted">
            So does a step where no policy sets apps. To show every installed module on PCs in <Ident>{ouLabel(pcOu)}</Ident>, link a policy with{" "}
            <code className="font-mono">--apps '*'</code> there.
          </p>
        </div>
        <div>
          <p className="font-medium">A list lets only those names through</p>
          <p className="mt-1 text-muted">
            {computer !== undefined && !computer.allowed.includes(everything) ? (
              <>
                Here the PC allows only <Ident>{appsText(computer.allowed)}</Ident>, whoever logs on.
              </>
            ) : (
              <>Set one on the PC's OU to pin what every user sees there, for example a kiosk.</>
            )}{" "}
            Deeper OUs override shallower ones.
          </p>
        </div>
      </div>
    </section>
  );
}

export function DeskPage() {
  const location = useLocation();
  const computerParam = location.search.get("computer") ?? "";
  const userParam = location.search.get("user") ?? "";
  const [agent, setAgent] = useSearchParam("a2ui");
  const computers = useQuery<Items<Computer>>(paths.computers, watchAll);
  const users = useQuery<Items<User>>(paths.users(), watchAll);
  const chosen = computerParam !== "" && userParam !== "";
  const desk = useQuery<Desk>(chosen ? paths.desk(computerParam, userParam) : null, watchAll);
  const pc = useQuery<Effective>(chosen ? paths.effective("computer", computerParam) : null, watchAll);
  const person = useQuery<Effective>(chosen ? paths.effective("user", userParam) : null, watchAll);
  useWiring(deskWiring(computerParam, userParam));

  const pick = (changes: { computer?: string; user?: string }, replace = false) => navigate(withSearch(location, changes), { replace });

  // Opened without a choice (the operator banner's "Open the desk"): start at the first PC and its last user.
  useEffect(() => {
    if (chosen || computers.data === undefined || users.data === undefined) return;
    const first = computers.data.items.find((c) => c.name === computerParam) ?? computers.data.items[0];
    const user = userParam !== "" ? userParam : (first?.lastUser ?? users.data.items[0]?.account);
    if (first !== undefined && user != null) pick({ computer: first.name, user }, true);
  });

  const missing = desk.error instanceof ProblemError && desk.error.status === 404;

  return (
    <>
      <Header title="Desk">
        <button type="button" className="btn btn-quiet text-sm" aria-pressed={agent === "1"} onClick={() => setAgent(agent === "1" ? null : "1")} disabled={!chosen}>
          {agent === "1" ? "Hide agent view" : "Show agent view"}
        </button>
      </Header>
      <p className="mb-6 max-w-prose text-sm text-muted">
        What a user sees when they log on at a PC: the host's installed modules, narrowed by the PC's policy, then by the user's. Each step names the policy and the OU it comes from.
      </p>

      <div className="mb-6 flex flex-wrap items-end gap-4">
        <Picker
          label="Computer"
          value={computerParam}
          empty="No computers have joined"
          options={(computers.data?.items ?? []).map((c) => ({ value: c.name, text: `${c.name}  (${ouLabel(c.ou)})` }))}
          onChange={(computer) => pick({ computer })}
        />
        <span aria-hidden="true" className="pb-2 text-muted">
          +
        </span>
        <Picker
          label="User"
          value={userParam}
          empty="No users yet"
          options={(users.data?.items ?? []).map((u) => ({ value: u.account, text: `${u.account}  (${ouLabel(u.ou)})` }))}
          onChange={(user) => pick({ user })}
        />
        {chosen && (
          <p className="pb-2 text-sm text-muted">
            <Link href={pages.computer(computerParam)} className="underline">
              PC details
            </Link>{" "}
            ·{" "}
            <Link href={pages.user(userParam)} className="underline">
              User details
            </Link>
          </p>
        )}
      </div>

      {computers.data !== undefined && computers.data.items.length === 0 ? (
        <EmptyState title="No computers have joined yet">
          A desk is a user at a PC. <Link href={pages.computers} className="underline">Join a computer</Link> first, or run <code className="font-mono">plat directory join PC-042 --ou corp/it</code>.
        </EmptyState>
      ) : !chosen ? (
        computers.error !== undefined || users.error !== undefined ? (
          <Notice tone="danger">{(computers.error ?? users.error)?.message}</Notice>
        ) : (
          <Loading what="computers and users" />
        )
      ) : missing ? (
        <Notice tone="danger">{desk.error?.message} Pick another computer or user above.</Notice>
      ) : desk.error !== undefined ? (
        <Notice tone="danger">{desk.error.message}</Notice>
      ) : desk.data === undefined ? (
        <Loading what="the desk" />
      ) : (
        <>
          <p className="mb-4 text-lg">
            <Ident>{desk.data.user}</Ident> at <Ident>{desk.data.computer}</Ident> sees{" "}
            <strong className="tabular-nums">{plural(desk.data.usable.length, "app", "apps")}</strong> of {desk.data.steps[0]?.modules.length ?? 0} installed.
          </p>
          <Funnel desk={desk.data} pc={pc.data} person={person.data} />
          <AllOrNone desk={desk.data} pc={pc.data} />
        </>
      )}

      {agent === "1" && chosen && (
        <AgentStrip path={paths.agentDesk(computerParam, userParam)} surface="a2ui://directory/desk" watch={watchAll} onClose={() => setAgent(null)} />
      )}
    </>
  );
}
