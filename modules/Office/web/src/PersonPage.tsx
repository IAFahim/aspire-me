import { EmptyState, Link, Loading, Notice, ProblemError, formatAgo, formatDate, useQuery, useWiring } from "@plat/ui";
import {
  assetsPath,
  daysLabel,
  formatDays,
  formatOn,
  kindLabel,
  leavePath,
  personPath,
  personWiring,
  roles,
  statusLabel,
  useMe,
  watchPerson,
  type Assets,
  type Leaves,
  type Person,
} from "./api.ts";
import { Muted, OfficeHeader } from "./parts.tsx";

export function PersonPage({ params }: { params: Readonly<Record<string, string>> }) {
  const account = params["account"] ?? "";
  const me = useMe();
  const person = useQuery<Person>(personPath(account), watchPerson);
  const leaves = useQuery<Leaves>(leavePath({ account }), watchPerson);
  const assets = useQuery<Assets>(assetsPath, watchPerson);
  useWiring(personWiring(account));

  const missing = person.error instanceof ProblemError && (person.error.status === 404 || person.error.status === 400);
  const p = person.data;
  const held = (assets.data?.items ?? []).filter((a) => a.holder === account);
  const own = (leaves.data?.items ?? []).slice().reverse();

  return (
    <>
      <OfficeHeader
        eyebrow={
          <Link href="/office" className="underline-offset-2 hover:underline">
            People
          </Link>
        }
        title={p?.displayName ?? <span className="font-mono">{account}</span>}
      >
        {p !== undefined && me.can(roles.admin) && (
          <Link href={`/office?change=${encodeURIComponent(account)}`} className="btn btn-quiet text-sm">
            Change details
          </Link>
        )}
      </OfficeHeader>

      {missing ? (
        <EmptyState title={`No person with the account ${account}`}>
          Go back to <Link href="/office" className="underline">people</Link> and pick someone, or add them there.
        </EmptyState>
      ) : person.error !== undefined ? (
        <Notice tone="danger">{person.error.message}</Notice>
      ) : p === undefined ? (
        <Loading what="the person" />
      ) : (
        <>
          <dl className="mb-8 grid gap-4 sm:grid-cols-2 lg:grid-cols-4">
            <div className="card p-5">
              <dt className="text-sm text-muted">Account</dt>
              <dd className="mt-1 font-mono">{p.account}</dd>
            </div>
            <div className="card p-5">
              <dt className="text-sm text-muted">Team</dt>
              <dd className="mt-1">{p.team}</dd>
            </div>
            <div className="card p-5">
              <dt className="text-sm text-muted">Email</dt>
              <dd className="mt-1 break-all">
                <a href={`mailto:${p.email}`} className="underline-offset-2 hover:underline">
                  {p.email}
                </a>
              </dd>
            </div>
            <div className="card p-5">
              <dt className="text-sm text-muted">Added</dt>
              <dd className="mt-1">
                <time dateTime={p.createdAt} title={formatDate(p.createdAt)}>
                  {formatAgo(p.createdAt)}
                </time>
              </dd>
            </div>
          </dl>

          <div className="grid gap-8 lg:grid-cols-[minmax(0,3fr)_minmax(16rem,2fr)]">
            <section aria-labelledby="their-leave">
              <h2 id="their-leave" className="mb-3 text-lg font-semibold">
                Leave
              </h2>
              {leaves.error !== undefined ? (
                <Notice tone="danger">{leaves.error.message}</Notice>
              ) : leaves.data === undefined ? (
                <Loading what="their leave" />
              ) : own.length === 0 ? (
                <EmptyState title="No leave requests">
                  Ask for leave on the <Link href="/office/leave" className="underline">leave page</Link>.
                </EmptyState>
              ) : (
                <div className="card overflow-x-auto">
                  <table className="w-full text-left">
                    <caption className="sr-only">Leave requests by {p.displayName}, newest first</caption>
                    <thead className="border-b border-edge/40 text-sm text-muted">
                      <tr>
                        <th scope="col" className="px-4 py-2 font-medium">
                          Days
                        </th>
                        <th scope="col" className="px-4 py-2 font-medium">
                          Kind
                        </th>
                        <th scope="col" className="px-4 py-2 font-medium">
                          Status
                        </th>
                      </tr>
                    </thead>
                    <tbody>
                      {own.map((l) => (
                        <tr key={l.id} className="border-b border-edge/20 align-top last:border-0">
                          <td className="px-4 py-2 tabular-nums">
                            {formatDays(l.from, l.to)}
                            <span className="block text-sm text-muted">
                              {daysLabel(l.from, l.to)}
                              {l.note !== null && <> · {l.note}</>}
                            </span>
                          </td>
                          <td className="px-4 py-2">{kindLabel[l.kind] ?? l.kind}</td>
                          <td className="px-4 py-2">
                            {statusLabel[l.status] ?? l.status}
                            {l.decidedBy !== null && (
                              <span className="block text-sm text-muted">
                                by <span className="font-mono">{l.decidedBy}</span>
                              </span>
                            )}
                          </td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              )}
            </section>

            <section aria-labelledby="their-assets">
              <h2 id="their-assets" className="mb-3 text-lg font-semibold">
                Assets they hold
              </h2>
              {assets.error !== undefined ? (
                <Notice tone="danger">{assets.error.message}</Notice>
              ) : assets.data === undefined ? (
                <Loading what="assets" />
              ) : held.length === 0 ? (
                <EmptyState title="Nothing assigned">
                  Assign a laptop or phone on the <Link href="/office/assets" className="underline">assets page</Link>.
                </EmptyState>
              ) : (
                <ul className="card divide-y divide-edge/20">
                  {held.map((a) => (
                    <li key={a.tag} className="flex items-baseline justify-between gap-3 px-4 py-3">
                      <span>
                        <Link href={`/office/assets?history=${encodeURIComponent(a.tag)}`} className="font-mono underline-offset-2 hover:underline">
                          {a.tag}
                        </Link>{" "}
                        <Muted>{kindLabel[a.kind] ?? a.kind}</Muted>
                      </span>
                      {a.since !== null && (
                        <time dateTime={a.since} title={formatDate(a.since)} className="text-sm text-muted">
                          since {formatOn(a.since)}
                        </time>
                      )}
                    </li>
                  ))}
                </ul>
              )}
            </section>
          </div>
        </>
      )}
    </>
  );
}
