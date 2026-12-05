import { EmptyState, Link, Loading, Notice, ProblemError, formatDate, useQuery, useSearchParam, useWiring } from "@plat/ui";
import { auditWiring, paths, watchAll, type AuditLog } from "./api.ts";
import { Header, Ident } from "./parts.tsx";

const limits = [50, 200, 1000] as const;

function limitOf(value: string | null): number {
  const n = Number(value);
  return limits.includes(n as (typeof limits)[number]) ? n : limits[0];
}

export function AuditPage() {
  const [limitParam, setLimit] = useSearchParam("limit");
  const [failedParam, setFailed] = useSearchParam("failed");
  const limit = limitOf(limitParam);
  const failedOnly = failedParam === "1";
  const log = useQuery<AuditLog>(paths.audit(limit), watchAll);
  useWiring(auditWiring(limit));
  const forbidden = log.error instanceof ProblemError && log.error.status === 403;
  const entries = (log.data?.entries ?? []).filter((e) => !failedOnly || !e.ok);

  return (
    <>
      <Header title="Audit" />
      <div className="mb-4 flex flex-wrap items-end justify-between gap-3">
        <p className="max-w-prose text-sm text-muted">Sign-ins, logons, joins, agent tokens and every change, newest first. Failed attempts are marked.</p>
        <div className="flex flex-wrap items-center gap-4 text-sm">
          <label className="flex items-center gap-2">
            <input type="checkbox" checked={failedOnly} onChange={(e) => setFailed(e.target.checked ? "1" : null)} />
            Only failures
          </label>
          <label className="flex items-center gap-2">
            <span className="text-muted">Show</span>
            <select className="input w-auto py-1" value={limit} onChange={(e) => setLimit(e.target.value === String(limits[0]) ? null : e.target.value)}>
              {limits.map((l) => (
                <option key={l} value={l}>
                  Newest {l}
                </option>
              ))}
            </select>
          </label>
        </div>
      </div>
      {forbidden ? (
        <Notice tone="danger">The audit log is for directory admins. Ask for the role directory.admin, or sign in with the operator key.</Notice>
      ) : log.error !== undefined ? (
        <Notice tone="danger">{log.error.message}</Notice>
      ) : log.data === undefined ? (
        <Loading what="the audit log" />
      ) : entries.length === 0 ? (
        <EmptyState title={failedOnly ? "No failures in these events" : "Nothing has happened yet"}>
          {failedOnly ? (
            <>
              Clear <em>Only failures</em> to see everything.
            </>
          ) : (
            <>
              Changes show here as they are made. Start in the <Link href="/directory" className="underline">tree</Link>.
            </>
          )}
        </EmptyState>
      ) : (
        <div className="card overflow-x-auto">
          <table className="w-full text-left text-sm">
            <caption className="sr-only">Audit events, newest first</caption>
            <thead className="border-b border-edge/40 text-muted">
              <tr>
                <th scope="col" className="px-4 py-2 font-medium">
                  When
                </th>
                <th scope="col" className="px-4 py-2 font-medium">
                  Actor
                </th>
                <th scope="col" className="px-4 py-2 font-medium">
                  Action
                </th>
                <th scope="col" className="px-4 py-2 font-medium">
                  Subject
                </th>
                <th scope="col" className="px-4 py-2 font-medium">
                  Result
                </th>
              </tr>
            </thead>
            <tbody>
              {entries.map((e) => (
                <tr key={e.id} className="table-row border-b border-edge/20 last:border-0">
                  <td className="px-4 py-2 whitespace-nowrap tabular-nums">
                    <time dateTime={e.at}>{formatDate(e.at)}</time>
                  </td>
                  <td className="px-4 py-2">
                    <Ident>{e.actor}</Ident>
                  </td>
                  <td className="px-4 py-2">
                    <Ident>{e.action}</Ident>
                  </td>
                  <td className="px-4 py-2">
                    <Ident>{e.subject}</Ident>
                  </td>
                  <td className={`px-4 py-2 ${e.ok ? "text-muted" : "font-semibold text-danger"}`}>{e.ok ? "OK" : "Failed"}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </>
  );
}
