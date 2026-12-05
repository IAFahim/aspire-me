import { useId, useState, type FormEvent } from "react";
import {
  ConfirmButton,
  EmptyState,
  Field,
  Link,
  Loading,
  Notice,
  ProblemError,
  call,
  navigate,
  plural,
  useAnnounce,
  useQuery,
  useWiring,
} from "@plat/ui";
import {
  groupWiring,
  groupsWiring,
  ouLabel,
  pages,
  paths,
  watchGroups,
  watchOus,
  watchUsers,
  type Group,
  type GroupDetail,
  type Items,
  type MemberKind,
  type OrgUnit,
  type User,
} from "./api.ts";
import { Header, Ident, OuLink, OuSelect, chip, clear, outcomeOf, type Outcome } from "./parts.tsx";

export function GroupsPage() {
  const groups = useQuery<Items<Group>>(paths.groups, watchGroups);
  const ous = useQuery<Items<OrgUnit>>(paths.ous, watchOus);
  const announce = useAnnounce();
  const [name, setName] = useState("");
  const [ou, setOu] = useState("");
  const [description, setDescription] = useState("");
  const [add, setAdd] = useState<Outcome>(clear);
  const [busy, setBusy] = useState(false);
  useWiring(groupsWiring(name, ou, description));

  const addGroup = async (event: FormEvent) => {
    event.preventDefault();
    setBusy(true);
    setAdd(clear);
    try {
      const body: Record<string, string> = { name: name.trim() };
      if (ou !== "") body["ou"] = ou;
      if (description.trim() !== "") body["description"] = description.trim();
      const made = await call<Group>({ method: "POST", path: paths.groups, body });
      announce(`Created ${made.dn}.`);
      navigate(pages.group(made.name));
    } catch (error) {
      setAdd(outcomeOf(error, ["name", "ou", "description"]));
    } finally {
      setBusy(false);
    }
  };

  return (
    <>
      <Header title="Groups" />
      <div className="grid gap-8 lg:grid-cols-[minmax(0,2fr)_minmax(16rem,1fr)]">
        <section aria-labelledby="groups-title">
          <h2 id="groups-title" className="sr-only">
            Security groups
          </h2>
          {groups.error !== undefined ? (
            <Notice tone="danger">{groups.error.message}</Notice>
          ) : groups.data === undefined ? (
            <Loading what="groups" />
          ) : groups.data.items.length === 0 ? (
            <EmptyState title="No groups yet">
              Add one on the right, or run <code className="font-mono">plat directory groups add staff --ou corp</code>. Groups grant roles to everyone they reach.
            </EmptyState>
          ) : (
            <table className="card w-full overflow-hidden text-left text-sm">
              <caption className="sr-only">Security groups</caption>
              <thead className="border-b border-edge/40 text-muted">
                <tr>
                  <th scope="col" className="px-4 py-2 font-medium">
                    Group
                  </th>
                  <th scope="col" className="px-4 py-2 font-medium">
                    OU
                  </th>
                  <th scope="col" className="px-4 py-2 font-medium">
                    Description
                  </th>
                </tr>
              </thead>
              <tbody>
                {groups.data.items.map((g) => (
                  <tr key={g.id} className="table-row border-b border-edge/20 last:border-0">
                    <td className="px-4 py-2">
                      <Link href={pages.group(g.name)} className="font-mono underline-offset-2 hover:underline">
                        {g.name}
                      </Link>
                    </td>
                    <td className="px-4 py-2">
                      <OuLink path={g.ou} />
                    </td>
                    <td className="px-4 py-2 text-muted">{g.description}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
        </section>

        <form className="card h-fit space-y-4 p-5" onSubmit={(e) => void addGroup(e)} noValidate>
          <h2 className="font-semibold">Add a group</h2>
          {add.form !== undefined && <Notice tone="danger">{add.form}</Notice>}
          <Field label="Name" name="group-name" mono autoComplete="off" value={name} onChange={(e) => setName(e.target.value)} error={add.fields["name"]} hint="a to z, 0 to 9, '.', '_' or '-', up to 64." />
          <OuSelect ous={ous.data?.items ?? []} value={ou} onChange={setOu} />
          {add.fields["ou"] !== undefined && <p className="text-sm text-danger">{add.fields["ou"]}</p>}
          <Field label="Description" name="group-description" autoComplete="off" value={description} onChange={(e) => setDescription(e.target.value)} error={add.fields["description"]} hint="Optional." />
          <button className="btn" disabled={busy}>
            {busy ? "Adding…" : "Add group"}
          </button>
        </form>
      </div>
    </>
  );
}

const maxDepth = 6;

/** A nested group's own members, fetched as it unfolds, so the page shows everyone a group reaches. */
function Nested({ group, seen }: { group: string; seen: readonly string[] }) {
  const query = useQuery<GroupDetail>(paths.group(group), watchGroups);
  if (seen.length > maxDepth) return null;
  if (query.data === undefined) return <p className="py-1 pl-6 text-xs text-muted">Loading {group}…</p>;
  if (query.data.members.length === 0) return <p className="py-1 pl-6 text-xs text-muted">No members.</p>;
  return (
    <ul className="ml-3 border-l border-edge/40 pl-3">
      {query.data.members.map((m) => (
        <li key={m.id} className="py-0.5 text-sm">
          <span className="text-xs text-muted">{m.kind === "group" ? "group" : "user"} </span>
          <Link href={m.kind === "group" ? pages.group(m.name) : pages.user(m.name)} className="font-mono underline-offset-2 hover:underline">
            {m.name}
          </Link>
          {m.kind === "group" && !seen.includes(m.name) && <Nested group={m.name} seen={[...seen, m.name]} />}
        </li>
      ))}
    </ul>
  );
}

export function GroupPage({ params }: { params: Readonly<Record<string, string>> }) {
  const name = (params["name"] ?? "").toLowerCase();
  const detail = useQuery<GroupDetail>(paths.group(name), watchGroups);
  const users = useQuery<Items<User>>(paths.users(), watchUsers);
  const groups = useQuery<Items<Group>>(paths.groups, watchGroups);
  const announce = useAnnounce();
  const listId = useId();
  const [kind, setKind] = useState<MemberKind>("user");
  const [member, setMember] = useState("");
  const [role, setRole] = useState("");
  const [add, setAdd] = useState<Outcome>(clear);
  const [grant, setGrant] = useState<Outcome>(clear);
  const [rowError, setRowError] = useState<string | undefined>(undefined);
  const [busy, setBusy] = useState<string | undefined>(undefined);
  const [result, setResult] = useState<string | undefined>(undefined);
  useWiring(groupWiring(name, kind, member, role));

  const notFound = detail.error instanceof ProblemError && detail.error.status === 404;
  const group = detail.data?.group;

  const done = (text: string) => {
    setResult(text);
    announce(text);
    detail.refetch();
  };

  const run = async (key: string, request: () => Promise<unknown>, success: string, fail: (error: unknown) => void) => {
    setBusy(key);
    setResult(undefined);
    setRowError(undefined);
    try {
      await request();
      done(success);
      return true;
    } catch (error) {
      fail(error);
      return false;
    } finally {
      setBusy(undefined);
    }
  };

  const addMember = async (event: FormEvent) => {
    event.preventDefault();
    setAdd(clear);
    const m = member.trim().toLowerCase();
    const ok = await run("add", () => call({ method: "POST", path: paths.members(name), body: { kind, name: m } }), `${m} is now a member of ${name}.`, (e) =>
      setAdd(outcomeOf(e, ["member", "kind"])),
    );
    if (ok) setMember("");
  };

  const grantRole = async (event: FormEvent) => {
    event.preventDefault();
    setGrant(clear);
    const r = role.trim().toLowerCase();
    const ok = await run("grant", () => call({ method: "POST", path: paths.role(name, r) }), `${name} now grants ${r}.`, (e) => setGrant(outcomeOf(e, ["role"])));
    if (ok) setRole("");
  };

  const suggestions = kind === "user" ? (users.data?.items ?? []).map((u) => u.account) : (groups.data?.items ?? []).map((g) => g.name).filter((g) => g !== name);

  return (
    <>
      <Header
        eyebrow={
          <Link href={pages.groups} className="underline-offset-2 hover:underline">
            Groups
          </Link>
        }
        title={<span className="font-mono">{name}</span>}
      />

      {result !== undefined && <p className="mb-4 text-sm">{result}</p>}
      {rowError !== undefined && (
        <div className="mb-4">
          <Notice tone="danger">{rowError}</Notice>
        </div>
      )}

      {notFound ? (
        <Notice tone="danger">
          No group named <Ident>{name}</Ident>. Go back to the <Link href={pages.groups} className="underline">groups</Link> and pick one.
        </Notice>
      ) : detail.error !== undefined ? (
        <Notice tone="danger">{detail.error.message}</Notice>
      ) : detail.data === undefined || group === undefined ? (
        <Loading what="the group" />
      ) : (
        <div className="grid gap-6 lg:grid-cols-[minmax(0,3fr)_minmax(16rem,2fr)]">
          <div className="min-w-0 space-y-6">
            <dl className="grid gap-x-6 gap-y-1 text-sm sm:grid-cols-[auto_minmax(0,1fr)]">
              <dt className="text-muted">DN</dt>
              <dd>
                <Ident>{group.dn}</Ident>
              </dd>
              <dt className="text-muted">OU</dt>
              <dd>
                <OuLink path={group.ou} />
              </dd>
              {group.description !== "" && (
                <>
                  <dt className="text-muted">Description</dt>
                  <dd>{group.description}</dd>
                </>
              )}
            </dl>

            <section className="card p-5" aria-labelledby="members-title">
              <h2 id="members-title" className="mb-1 font-semibold">
                Members
              </h2>
              <p className="mb-3 text-sm text-muted">
                {plural(detail.data.members.length, "direct member", "direct members")}. Nested groups unfold to show everyone the group reaches; roles granted here reach them all.
              </p>
              {detail.data.members.length === 0 ? (
                <p className="text-sm text-muted">No members yet. Add a user or a group with the form on the right.</p>
              ) : (
                <ul className="divide-y divide-edge/20">
                  {detail.data.members.map((m) => (
                    <li key={m.id} className="py-2">
                      <div className="flex flex-wrap items-center justify-between gap-3">
                        <div className="min-w-0">
                          <span className="mr-2 text-xs text-muted">{m.kind}</span>
                          <Link href={m.kind === "group" ? pages.group(m.name) : pages.user(m.name)} className="font-mono underline-offset-2 hover:underline">
                            {m.name}
                          </Link>
                          <Ident className="block text-xs text-muted">{m.dn}</Ident>
                        </div>
                        <ConfirmButton
                          label="Remove"
                          question={`Remove ${m.kind} ${m.name} from ${name}?`}
                          note={`${m.name} loses the roles that come through ${name}. You can add it back.`}
                          confirm="Remove member"
                          busy={busy === `remove-${m.id}`}
                          onConfirm={() =>
                            void run(`remove-${m.id}`, () => call({ method: "DELETE", path: paths.member(name, m.kind, m.name) }), `${m.name} left ${name}.`, (e) => setRowError(outcomeOf(e, []).form))
                          }
                        />
                      </div>
                      {m.kind === "group" && <Nested group={m.name} seen={[name, m.name]} />}
                    </li>
                  ))}
                </ul>
              )}
            </section>

            <section className="card p-5" aria-labelledby="roles-title">
              <h2 id="roles-title" className="mb-3 font-semibold">
                Roles granted
              </h2>
              {detail.data.roles.length === 0 ? (
                <p className="text-sm text-muted">This group grants no roles. Grant one with the form on the right.</p>
              ) : (
                <ul className="flex flex-wrap gap-3">
                  {detail.data.roles.map((r) => (
                    <li key={r} className="flex items-center gap-2">
                      <span className={chip}>{r}</span>
                      <ConfirmButton
                        label="Revoke"
                        question={`Revoke ${r} from ${name}?`}
                        note={`Everyone who holds ${r} only through ${name} loses it on their next request.`}
                        confirm={`Revoke ${r}`}
                        busy={busy === `revoke-${r}`}
                        onConfirm={() =>
                          void run(`revoke-${r}`, () => call({ method: "DELETE", path: paths.role(name, r) }), `${name} no longer grants ${r}.`, (e) => setRowError(outcomeOf(e, []).form))
                        }
                      />
                    </li>
                  ))}
                </ul>
              )}
            </section>
          </div>

          <div className="space-y-6">
            <form className="card space-y-4 p-5" onSubmit={(e) => void addMember(e)} noValidate>
              <h2 className="font-semibold">Add a member</h2>
              {add.form !== undefined && <Notice tone="danger">{add.form}</Notice>}
              <fieldset>
                <legend className="mb-1 text-sm font-medium">Kind</legend>
                <div className="flex gap-4 text-sm">
                  {(["user", "group"] as const).map((k) => (
                    <label key={k} className="flex items-center gap-2">
                      <input type="radio" name="member-kind" value={k} checked={kind === k} onChange={() => setKind(k)} />
                      {k === "user" ? "User" : "Group (nested)"}
                    </label>
                  ))}
                </div>
              </fieldset>
              <Field
                label={kind === "user" ? "Account name" : "Group name"}
                name="member"
                mono
                autoComplete="off"
                list={listId}
                value={member}
                onChange={(e) => setMember(e.target.value)}
                error={add.fields["member"] ?? add.fields["kind"]}
                hint={kind === "group" ? "A group may not end up inside itself: cycles are refused." : undefined}
              />
              <datalist id={listId}>
                {suggestions.map((s) => (
                  <option key={s} value={s} />
                ))}
              </datalist>
              <button className="btn" disabled={busy !== undefined}>
                {busy === "add" ? "Adding…" : "Add member"}
              </button>
            </form>

            <form className="card space-y-4 p-5" onSubmit={(e) => void grantRole(e)} noValidate>
              <h2 className="font-semibold">Grant a role</h2>
              {grant.form !== undefined && <Notice tone="danger">{grant.form}</Notice>}
              <Field
                label="Role"
                name="role"
                mono
                autoComplete="off"
                value={role}
                onChange={(e) => setRole(e.target.value)}
                error={grant.fields["role"]}
                hint={
                  <>
                    <Ident>module.name</Ident>, for example <Ident>directory.admin</Ident> or <Ident>pingpong.player</Ident>.
                  </>
                }
              />
              <button className="btn" disabled={busy !== undefined}>
                {busy === "grant" ? "Granting…" : "Grant role"}
              </button>
            </form>
            <p className="text-sm text-muted">
              In <Ident>{ouLabel(group.ou)}</Ident>. Changes count on the next request: the platform drops its identity cache.
            </p>
          </div>
        </div>
      )}
    </>
  );
}
