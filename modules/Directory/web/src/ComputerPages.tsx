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
  formatDate,
  useAnnounce,
  useQuery,
  useWiring,
} from "@plat/ui";
import {
  computerWiring,
  computersWiring,
  pages,
  paths,
  watchAll,
  watchComputers,
  watchOus,
  type Computer,
  type Effective,
  type Items,
  type Joined,
  type OrgUnit,
} from "./api.ts";
import { EffectiveTable, Header, Ident, OuLink, OuSelect, clear, outcomeOf, type Outcome } from "./parts.tsx";

function LastLogon({ computer }: { computer: Computer }) {
  if (computer.lastLogon == null) return <span className="text-muted">No logon yet</span>;
  return (
    <span>
      <time dateTime={computer.lastLogon} title={formatDate(computer.lastLogon)}>
        {formatAgo(computer.lastLogon)}
      </time>
      {computer.lastUser != null && (
        <>
          {" by "}
          <Link href={pages.user(computer.lastUser)} className="font-mono underline-offset-2 hover:underline">
            {computer.lastUser}
          </Link>
        </>
      )}
    </span>
  );
}

function SecretOnce({ joined, onDone }: { joined: Joined; onDone: () => void }) {
  const announce = useAnnounce();
  const [copied, setCopied] = useState<"yes" | "no" | undefined>(undefined);
  const copy = async () => {
    try {
      await navigator.clipboard.writeText(joined.secret);
      setCopied("yes");
      announce("Machine secret copied.");
    } catch {
      setCopied("no");
    }
  };
  return (
    <section aria-labelledby="secret-title" className="card mb-6 border-ink p-5">
      <h2 id="secret-title" className="font-semibold">
        <Ident>{joined.computer.name}</Ident> joined. Copy its machine secret now.
      </h2>
      <p className="mt-1 text-sm text-muted">
        Shown once. Only its SHA-256 is stored, so neither this page nor plat can show it again.
      </p>
      <div className="mt-4 flex flex-wrap items-center gap-3">
        <output aria-label="Machine secret" className="rounded border border-edge bg-exchange px-3 py-2 font-mono text-sm break-all select-all">
          {joined.secret}
        </output>
        <button type="button" className="btn" onClick={() => void copy()}>
          {copied === "yes" ? "Copied" : "Copy secret"}
        </button>
        <button type="button" className="btn btn-quiet" onClick={onDone}>
          I have stored it
        </button>
      </div>
      {copied === "no" && <p className="mt-2 text-sm text-danger">The browser would not copy. Select the secret and copy it by hand.</p>}
      <p className="mt-3 text-sm text-muted">
        The PC logs users on with <code className="font-mono">plat directory logon {joined.computer.name} alice</code>, which asks for this secret.
      </p>
    </section>
  );
}

export function ComputersPage() {
  const computers = useQuery<Items<Computer>>(paths.computers, watchComputers);
  const ous = useQuery<Items<OrgUnit>>(paths.ous, watchOus);
  const [name, setName] = useState("");
  const [os, setOs] = useState("");
  const [ou, setOu] = useState("");
  const [join, setJoin] = useState<Outcome>(clear);
  const [joined, setJoined] = useState<Joined | undefined>(undefined);
  const [busy, setBusy] = useState(false);
  const announce = useAnnounce();
  useWiring(computersWiring(name, os, ou));

  const joinComputer = async (event: FormEvent) => {
    event.preventDefault();
    setBusy(true);
    setJoin(clear);
    try {
      const body: Record<string, string> = { name: name.trim().toUpperCase() };
      if (os.trim() !== "") body["os"] = os.trim();
      if (ou !== "") body["ou"] = ou;
      const result = await call<Joined>({ method: "POST", path: paths.computers, body });
      setJoined(result);
      setName("");
      setOs("");
      announce(`${result.computer.name} joined. Its machine secret is shown once.`);
      computers.refetch();
    } catch (error) {
      setJoin(outcomeOf(error, ["computer", "name", "os", "ou"]));
    } finally {
      setBusy(false);
    }
  };

  return (
    <>
      <Header title="Computers" />
      {joined !== undefined && <SecretOnce joined={joined} onDone={() => setJoined(undefined)} />}
      <div className="grid gap-8 lg:grid-cols-[minmax(0,2fr)_minmax(16rem,1fr)]">
        <section aria-labelledby="computers-title">
          <h2 id="computers-title" className="sr-only">
            Joined computers
          </h2>
          {computers.error !== undefined ? (
            <Notice tone="danger">{computers.error.message}</Notice>
          ) : computers.data === undefined ? (
            <Loading what="computers" />
          ) : computers.data.items.length === 0 ? (
            <EmptyState title="No computers have joined">
              Join one with the form on the right, or run <code className="font-mono">plat directory join PC-042 --ou corp/it</code>. A joined PC gets the policy of its OU.
            </EmptyState>
          ) : (
            <table className="card w-full overflow-hidden text-left text-sm">
              <caption className="sr-only">Joined computers</caption>
              <thead className="border-b border-edge/40 text-muted">
                <tr>
                  <th scope="col" className="px-4 py-2 font-medium">
                    Computer
                  </th>
                  <th scope="col" className="px-4 py-2 font-medium">
                    OS
                  </th>
                  <th scope="col" className="px-4 py-2 font-medium">
                    OU
                  </th>
                  <th scope="col" className="px-4 py-2 font-medium">
                    Last logon
                  </th>
                </tr>
              </thead>
              <tbody>
                {computers.data.items.map((c) => (
                  <tr key={c.id} className="table-row border-b border-edge/20 last:border-0">
                    <td className="px-4 py-2">
                      <Link href={pages.computer(c.name)} className="font-mono underline-offset-2 hover:underline">
                        {c.name}
                      </Link>
                    </td>
                    <td className="px-4 py-2">{c.os}</td>
                    <td className="px-4 py-2">
                      <OuLink path={c.ou} />
                    </td>
                    <td className="px-4 py-2">
                      <LastLogon computer={c} />
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
        </section>

        <form className="card h-fit space-y-4 p-5" onSubmit={(e) => void joinComputer(e)} noValidate>
          <h2 className="font-semibold">Join a computer</h2>
          {join.form !== undefined && <Notice tone="danger">{join.form}</Notice>}
          <Field
            label="Computer name"
            name="computer"
            mono
            autoComplete="off"
            value={name}
            onChange={(e) => setName(e.target.value)}
            error={join.fields["computer"] ?? join.fields["name"]}
            hint="A to Z, 0 to 9 or '-', up to 15, like PC-042."
          />
          <Field label="Operating system" name="os" autoComplete="off" placeholder="Windows 11" value={os} onChange={(e) => setOs(e.target.value)} error={join.fields["os"]} hint="Optional. Windows 11 if left empty." />
          <OuSelect ous={ous.data?.items ?? []} value={ou} onChange={setOu} hint="The computer policy comes from this OU and those above it." />
          {join.fields["ou"] !== undefined && <p className="text-sm text-danger">{join.fields["ou"]}</p>}
          <button className="btn" disabled={busy}>
            {busy ? "Joining…" : "Join computer"}
          </button>
          <p className="text-xs text-muted">This is the platform's own join over HTTP. A Windows PC cannot join this directory.</p>
        </form>
      </div>
    </>
  );
}

export function ComputerPage({ params }: { params: Readonly<Record<string, string>> }) {
  const name = (params["name"] ?? "").toUpperCase();
  const computer = useQuery<Computer>(paths.computer(name), watchComputers);
  const effective = useQuery<Effective>(paths.effective("computer", name), watchAll);
  const c = computer.data;
  useWiring(computerWiring(name, c?.lastUser ?? ""));
  const notFound = computer.error instanceof ProblemError && computer.error.status === 404;

  return (
    <>
      <Header
        eyebrow={
          <Link href={pages.computers} className="underline-offset-2 hover:underline">
            Computers
          </Link>
        }
        title={<span className="font-mono">{name}</span>}
      >
        {c !== undefined && (
          <Link href={pages.desk(c.name, c.lastUser ?? undefined)} className="btn btn-quiet text-sm">
            Open its desk
          </Link>
        )}
      </Header>
      {notFound ? (
        <Notice tone="danger">
          No computer named <Ident>{name}</Ident> has joined. <Link href={pages.computers} className="underline">Join it</Link> first.
        </Notice>
      ) : computer.error !== undefined ? (
        <Notice tone="danger">{computer.error.message}</Notice>
      ) : c === undefined ? (
        <Loading what="the computer" />
      ) : (
        <div className="grid gap-6 lg:grid-cols-[minmax(0,2fr)_minmax(0,3fr)]">
          <section className="card p-5" aria-labelledby="pc-title">
            <h2 id="pc-title" className="mb-3 font-semibold">
              Computer
            </h2>
            <dl className="grid gap-x-6 gap-y-2 text-sm sm:grid-cols-[auto_minmax(0,1fr)]">
              <dt className="text-muted">DN</dt>
              <dd>
                <Ident>{c.dn}</Ident>
              </dd>
              <dt className="text-muted">OU</dt>
              <dd>
                <OuLink path={c.ou} />
              </dd>
              <dt className="text-muted">OS</dt>
              <dd>{c.os}</dd>
              <dt className="text-muted">Joined</dt>
              <dd>
                <time dateTime={c.joinedAt}>{formatDate(c.joinedAt)}</time>
              </dd>
              <dt className="text-muted">Last logon</dt>
              <dd>
                <LastLogon computer={c} />
              </dd>
              <dt className="text-muted">Object GUID</dt>
              <dd>
                <Ident className="text-xs">{c.id}</Ident>
              </dd>
            </dl>
          </section>
          <section className="card p-5" aria-labelledby="pc-policy">
            <h2 id="pc-policy" className="mb-1 font-semibold">
              Effective computer policy
            </h2>
            <p className="mb-3 text-sm text-muted">Its apps setting is the second step of every desk on this PC.</p>
            {effective.error !== undefined ? (
              <Notice tone="danger">{effective.error.message}</Notice>
            ) : effective.data === undefined ? (
              <Loading what="the effective policy" />
            ) : (
              <EffectiveTable effective={effective.data} caption={`Effective policy for ${name}`} />
            )}
          </section>
        </div>
      )}
    </>
  );
}
