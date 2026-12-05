import { useState, type FormEvent, type ReactNode } from "react";
import {
  ConfirmButton,
  EmptyState,
  Field,
  Link,
  Loading,
  Notice,
  call,
  formatAgo,
  formatDate,
  navigate,
  plural,
  useAnnounce,
  useQuery,
  useSearchParam,
  useWiring,
} from "@plat/ui";
import {
  chain,
  ouLabel,
  ouTree,
  pages,
  paths,
  treeWiring,
  watchComputers,
  watchGroups,
  watchOus,
  watchPolicies,
  watchUsers,
  type Computer,
  type Group,
  type Items,
  type OrgUnit,
  type OuNode,
  type Policy,
  type User,
} from "./api.ts";
import { Header, Ident, StateBadge, appsText, clear, outcomeOf, type Outcome } from "./parts.tsx";

function TreeNode({ node, selected }: { node: OuNode; selected: string }) {
  const here = node.ou.path === selected;
  return (
    <li>
      <Link
        href={pages.tree(node.ou.path)}
        aria-current={here ? "page" : undefined}
        className={`flex items-center gap-2 rounded px-2 py-1 font-mono text-sm ${here ? "bg-ink/8 font-semibold" : "hover:bg-ink/5"}`}
      >
        <span aria-hidden="true" className={`size-2 shrink-0 rounded-sm border ${here ? "border-lamp-directory bg-lamp-directory" : "border-edge"}`} />
        {node.ou.path === "" ? "plat.local" : node.ou.name}
      </Link>
      {node.children.length > 0 && (
        <ul className="ml-3 border-l border-edge/40 pl-2">
          {node.children.map((child) => (
            <TreeNode key={child.ou.path} node={child} selected={selected} />
          ))}
        </ul>
      )}
    </li>
  );
}

function Section({ title, count, children }: { title: string; count: number | undefined; children: ReactNode }) {
  return (
    <section className="card p-5" aria-label={title}>
      <h2 className="mb-3 flex items-baseline justify-between gap-2 font-semibold">
        {title}
        {count !== undefined && <span className="text-sm font-normal text-muted tabular-nums">{count}</span>}
      </h2>
      {children}
    </section>
  );
}

export function TreePage() {
  const [ouParam] = useSearchParam("ou");
  const selected = (ouParam ?? "").trim().replace(/^\/+|\/+$/g, "").toLowerCase();
  const ous = useQuery<Items<OrgUnit>>(paths.ous, watchOus);
  const users = useQuery<Items<User>>(paths.users(selected), watchUsers);
  const groups = useQuery<Items<Group>>(paths.groups, watchGroups);
  const computers = useQuery<Items<Computer>>(paths.computers, watchComputers);
  const policies = useQuery<Items<Policy>>(paths.policies, watchPolicies);
  const announce = useAnnounce();
  const [child, setChild] = useState("");
  const [description, setDescription] = useState("");
  const [add, setAdd] = useState<Outcome>(clear);
  const [remove, setRemove] = useState<string | undefined>(undefined);
  const [busy, setBusy] = useState<"add" | "remove" | undefined>(undefined);
  useWiring(treeWiring(selected, child, description));

  const root = ous.data === undefined ? undefined : ouTree(ous.data.items);
  const ou = ous.data?.items.find((o) => o.path === selected);
  const above = selected === "" ? [] : ["", ...chain(selected).slice(0, -1)];
  const inheritedLinks = (policies.data?.items ?? []).flatMap((p) => p.links.filter((l) => above.includes(l)).map((l) => ({ policy: p, at: l })));
  const hereLinks = (policies.data?.items ?? []).filter((p) => p.links.includes(selected));
  const hereGroups = (groups.data?.items ?? []).filter((g) => g.ou === selected);
  const hereComputers = (computers.data?.items ?? []).filter((c) => c.ou === selected);
  const childCount = ous.data?.items.filter((o) => o.parent === selected && o.path !== "").length ?? 0;

  const addOu = async (event: FormEvent) => {
    event.preventDefault();
    setBusy("add");
    setAdd(clear);
    const path = selected === "" ? child.trim() : `${selected}/${child.trim()}`;
    try {
      const made = await call<OrgUnit>({ method: "POST", path: paths.ous, body: description.trim() === "" ? { path } : { path, description: description.trim() } });
      announce(`Created ${made.dn}.`);
      setChild("");
      setDescription("");
      ous.refetch();
      navigate(pages.tree(made.path));
    } catch (error) {
      setAdd(outcomeOf(error, ["path", "description"]));
    } finally {
      setBusy(undefined);
    }
  };

  const removeOu = async () => {
    setBusy("remove");
    setRemove(undefined);
    try {
      await call({ method: "DELETE", path: paths.ou(selected) });
      announce(`Removed ${ouLabel(selected)}.`);
      navigate(pages.tree(ou?.parent ?? ""));
      ous.refetch();
    } catch (error) {
      setRemove(outcomeOf(error, []).form);
    } finally {
      setBusy(undefined);
    }
  };

  return (
    <>
      <Header title="Directory" eyebrow={false}>
        {ou !== undefined && selected !== "" && (
          <ConfirmButton
            label="Remove OU"
            question={`Remove the OU ${selected}?`}
            note="Only an empty OU can go: no child OUs, users, groups, computers or policy links."
            confirm={`Remove ${selected}`}
            busy={busy === "remove"}
            onConfirm={() => void removeOu()}
          />
        )}
      </Header>

      <div className="grid gap-8 lg:grid-cols-[16rem_minmax(0,1fr)]">
        <nav aria-label="OU tree" className="h-fit">
          <h2 className="mb-2 text-sm font-medium text-muted">Organizational units</h2>
          {ous.error !== undefined ? (
            <Notice tone="danger">{ous.error.message}</Notice>
          ) : root === undefined ? (
            <Loading what="the tree" />
          ) : (
            <ul className="space-y-0.5">
              <TreeNode node={root} selected={selected} />
            </ul>
          )}
        </nav>

        <div className="min-w-0 space-y-6">
          {ous.data !== undefined && ou === undefined ? (
            <EmptyState title={`No OU at ${ouLabel(selected)}`}>
              Pick an OU in the tree on the left, or add it under its parent with <code className="font-mono">plat directory ous add {selected}</code>.
            </EmptyState>
          ) : (
            <>
              <div>
                <p className="text-sm text-muted">{selected === "" ? "Domain root" : "Organizational unit"}</p>
                <h2 className="text-xl font-semibold">
                  <Ident>{selected === "" ? "plat.local" : selected}</Ident>
                </h2>
                {ou !== undefined && (
                  <dl className="mt-2 grid gap-x-6 gap-y-1 text-sm sm:grid-cols-[auto_minmax(0,1fr)]">
                    <dt className="text-muted">DN</dt>
                    <dd>
                      <Ident>{ou.dn}</Ident>
                    </dd>
                    {ou.description !== "" && (
                      <>
                        <dt className="text-muted">Description</dt>
                        <dd>{ou.description}</dd>
                      </>
                    )}
                    <dt className="text-muted">Holds</dt>
                    <dd className="tabular-nums">
                      {plural(childCount, "OU", "OUs")}, {plural(users.data?.items.length ?? 0, "user", "users")}, {plural(hereGroups.length, "group", "groups")},{" "}
                      {plural(hereComputers.length, "computer", "computers")}
                    </dd>
                  </dl>
                )}
                {remove !== undefined && (
                  <div className="mt-3">
                    <Notice tone="danger">{remove}</Notice>
                  </div>
                )}
              </div>

              <Section title="Users" count={users.data?.items.length}>
                {users.error !== undefined ? (
                  <Notice tone="danger">{users.error.message}</Notice>
                ) : users.data === undefined ? (
                  <Loading what="users" />
                ) : users.data.items.length === 0 ? (
                  <p className="text-sm text-muted">
                    No users sit directly in this OU. Add one with <code className="font-mono">plat directory users add alice --name 'Alice Archer'{selected === "" ? "" : ` --ou ${selected}`}</code>.
                  </p>
                ) : (
                  <table className="w-full text-left text-sm">
                    <caption className="sr-only">Users in {ouLabel(selected)}</caption>
                    <thead className="border-b border-edge/40 text-muted">
                      <tr>
                        <th scope="col" className="py-2 pr-4 font-medium">
                          Account
                        </th>
                        <th scope="col" className="py-2 pr-4 font-medium">
                          Name
                        </th>
                        <th scope="col" className="py-2 font-medium">
                          State
                        </th>
                      </tr>
                    </thead>
                    <tbody>
                      {users.data.items.map((u) => (
                        <tr key={u.id} className="table-row border-b border-edge/20 last:border-0">
                          <td className="py-2 pr-4">
                            <Link href={pages.user(u.account)} className="font-mono underline-offset-2 hover:underline">
                              {u.account}
                            </Link>
                          </td>
                          <td className="py-2 pr-4">{u.displayName}</td>
                          <td className="py-2">
                            <StateBadge user={u} />
                          </td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                )}
              </Section>

              <div className="grid gap-6 xl:grid-cols-2">
                <Section title="Computers" count={computers.data === undefined ? undefined : hereComputers.length}>
                  {computers.data === undefined ? (
                    <Loading what="computers" />
                  ) : hereComputers.length === 0 ? (
                    <p className="text-sm text-muted">
                      No computers joined here. <Link href={pages.computers} className="underline">Join one</Link> into this OU.
                    </p>
                  ) : (
                    <ul className="divide-y divide-edge/20 text-sm">
                      {hereComputers.map((c) => (
                        <li key={c.id} className="flex items-baseline justify-between gap-3 py-2">
                          <Link href={pages.computer(c.name)} className="font-mono underline-offset-2 hover:underline">
                            {c.name}
                          </Link>
                          <span className="text-muted">
                            {c.lastLogon != null ? (
                              <time dateTime={c.lastLogon} title={formatDate(c.lastLogon)}>
                                Last logon {formatAgo(c.lastLogon)}
                              </time>
                            ) : (
                              "No logon yet"
                            )}
                          </span>
                        </li>
                      ))}
                    </ul>
                  )}
                </Section>

                <Section title="Groups" count={groups.data === undefined ? undefined : hereGroups.length}>
                  {groups.data === undefined ? (
                    <Loading what="groups" />
                  ) : hereGroups.length === 0 ? (
                    <p className="text-sm text-muted">
                      No groups sit in this OU. <Link href={pages.groups} className="underline">Add a group</Link> here.
                    </p>
                  ) : (
                    <ul className="divide-y divide-edge/20 text-sm">
                      {hereGroups.map((g) => (
                        <li key={g.id} className="flex items-baseline justify-between gap-3 py-2">
                          <Link href={pages.group(g.name)} className="font-mono underline-offset-2 hover:underline">
                            {g.name}
                          </Link>
                          <span className="truncate text-muted">{g.description}</span>
                        </li>
                      ))}
                    </ul>
                  )}
                </Section>
              </div>

              <Section title="Linked policies" count={policies.data === undefined ? undefined : hereLinks.length}>
                {policies.data === undefined ? (
                  <Loading what="policies" />
                ) : (
                  <>
                    {hereLinks.length === 0 ? (
                      <p className="text-sm text-muted">
                        No policy is linked to this OU. <Link href={pages.policies} className="underline">Link one</Link> to set apps, screen lock or password length here.
                      </p>
                    ) : (
                      <ul className="divide-y divide-edge/20 text-sm">
                        {hereLinks.map((p) => (
                          <li key={p.id} className="flex flex-wrap items-baseline justify-between gap-3 py-2">
                            <Ident>{p.name}</Ident>
                            <span className="text-muted">{p.settings.apps != null ? `Apps: ${appsText(p.settings.apps)}` : "Does not set apps"}</span>
                          </li>
                        ))}
                      </ul>
                    )}
                    {inheritedLinks.length > 0 && (
                      <p className="mt-3 text-sm text-muted">
                        Also applies from above:{" "}
                        {inheritedLinks.map((l, i) => (
                          <span key={`${l.policy.id}@${l.at}`}>
                            {i > 0 && ", "}
                            <Ident>{l.policy.name}</Ident> at <Ident>{ouLabel(l.at)}</Ident>
                          </span>
                        ))}
                        . Deeper links win, setting by setting.
                      </p>
                    )}
                  </>
                )}
              </Section>

              <form className="card space-y-4 p-5" onSubmit={(e) => void addOu(e)} noValidate>
                <h2 className="font-semibold">Add an OU under {ouLabel(selected)}</h2>
                {add.form !== undefined && <Notice tone="danger">{add.form}</Notice>}
                <div className="grid gap-4 sm:grid-cols-2">
                  <Field
                    label="Name"
                    name="ou-name"
                    mono
                    autoComplete="off"
                    value={child}
                    onChange={(e) => setChild(e.target.value)}
                    error={add.fields["path"]}
                    hint={
                      <>
                        Becomes <Ident>{selected === "" ? child.trim() || "name" : `${selected}/${child.trim() || "name"}`}</Ident>. Use a to z, 0 to 9, '.', '_' or '-'.
                      </>
                    }
                  />
                  <Field label="Description" name="ou-description" autoComplete="off" value={description} onChange={(e) => setDescription(e.target.value)} error={add.fields["description"]} hint="Optional, up to 200 characters." />
                </div>
                <button className="btn" disabled={busy !== undefined}>
                  {busy === "add" ? "Adding…" : "Add OU"}
                </button>
              </form>
            </>
          )}
        </div>
      </div>
    </>
  );
}
