import { useCallback, useEffect, useState } from "react";
import { EmptyState, Loading, Notice, ProblemError, get, plural, useWatch, useWiring } from "@plat/ui";
import { auditPath, auditWiring, watchLeads, type AuditEntry, type AuditList } from "./api.ts";
import { TelesalesHeader, When } from "./shared.tsx";

export const auditPage = 500;
export const auditShown = 100;
const maxPages = 40;

const actionText: Readonly<Record<string, string>> = {
  next: "Took the next lead",
  card: "Read the lead card",
  "log-call": "Logged a call",
};

interface Recent {
  rows: AuditEntry[] | undefined;
  total: number;
  complete: boolean;
  error: Error | undefined;
}

export async function readRecent(signal: AbortSignal): Promise<Omit<Recent, "error">> {
  let after: string | null = null;
  let kept: AuditEntry[] = [];
  let total = 0;
  for (let page = 0; page < maxPages; page++) {
    const list: AuditList = await get<AuditList>(auditPath(after, auditPage), signal);
    total += list.entries.length;
    kept = [...kept, ...list.entries].slice(-auditShown);
    if (list.next === null) return { rows: kept.reverse(), total, complete: true };
    after = list.next;
  }
  return { rows: kept.reverse(), total, complete: false };
}

function useRecentAudit(): Recent {
  const [state, setState] = useState<Recent>({ rows: undefined, total: 0, complete: true, error: undefined });
  const [version, setVersion] = useState(0);
  const refetch = useCallback(() => setVersion((v) => v + 1), []);
  useWatch(watchLeads, refetch);
  useEffect(() => {
    const abort = new AbortController();
    readRecent(abort.signal).then(
      (found) => setState({ ...found, error: undefined }),
      (error: unknown) => {
        if (!abort.signal.aborted) setState((s) => ({ ...s, error: error instanceof Error ? error : new Error(String(error)) }));
      },
    );
    return () => abort.abort();
  }, [version]);
  return state;
}

export function Audit() {
  const audit = useRecentAudit();
  useWiring(auditWiring(auditPage));
  const forbidden = audit.error instanceof ProblemError && audit.error.status === 403;

  return (
    <>
      <TelesalesHeader title="Audit" />
      <p className="mb-4 max-w-prose text-sm text-muted">
        One row each time someone took a lead, read a card or logged a call as another agent. Rows cannot be changed or deleted, not even by the module's own database login.
      </p>
      {forbidden ? (
        <Notice tone="danger">{audit.error?.message} Ask the operator for the role, or run <code className="font-mono">plat telesales audit</code> as someone who holds it.</Notice>
      ) : audit.error !== undefined ? (
        <Notice tone="danger">{audit.error.message}</Notice>
      ) : audit.rows === undefined ? (
        <Loading what="the audit" />
      ) : audit.rows.length === 0 ? (
        <EmptyState title="No one has acted as another agent">
          Rows appear when a team lead works as someone else on the agent desk, or runs <code className="font-mono">plat telesales leads next --agent alice</code>.
        </EmptyState>
      ) : (
        <>
          <p className="mb-2 text-sm text-muted">
            {audit.total > audit.rows.length
              ? `The newest ${audit.rows.length} of ${plural(audit.total, "row", "rows")}${audit.complete ? "" : " read so far"}, newest first.`
              : `${plural(audit.rows.length, "row", "rows")}, newest first.`}
          </p>
          <div className="card overflow-x-auto">
            <table className="w-full text-left text-sm">
              <caption className="sr-only">Acting-as audit, newest first</caption>
              <thead className="border-b border-edge/40 text-muted">
                <tr>
                  {["When", "Who", "As", "What", "Lead"].map((h) => (
                    <th key={h} scope="col" className="px-4 py-2 font-medium">
                      {h}
                    </th>
                  ))}
                </tr>
              </thead>
              <tbody>
                {audit.rows.map((e) => (
                  <tr key={e.id} className="table-row border-b border-edge/20 last:border-0">
                    <td className="px-4 py-2 whitespace-nowrap">
                      <When at={e.at} />
                    </td>
                    <td className="px-4 py-2 font-mono">{e.actor}</td>
                    <td className="px-4 py-2 font-mono">{e.asAgent}</td>
                    <td className="px-4 py-2">{actionText[e.action] ?? e.action}</td>
                    <td className="px-4 py-2 font-mono text-xs">{e.subject ?? <span className="font-sans text-sm text-muted">None waiting</span>}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </>
      )}
    </>
  );
}
