import { createContext, useContext, useEffect, useState, type ReactNode } from "react";

export interface WiringCall {
  label: string;
  plat: string;
  http: { method: "GET" | "POST" | "PUT" | "DELETE"; path: string; body?: unknown };
}

export interface WiringTable {
  database: string;
  table: string;
  note: string;
}

export interface Wiring {
  calls: readonly WiringCall[];
  tables: readonly WiringTable[];
}

const WiringContext = createContext<{ wiring: Wiring | undefined; set: (wiring: Wiring | undefined) => void }>({
  wiring: undefined,
  set: () => undefined,
});

export function WiringProvider({ children }: { children: ReactNode }) {
  const [wiring, set] = useState<Wiring | undefined>(undefined);
  return <WiringContext.Provider value={{ wiring, set }}>{children}</WiringContext.Provider>;
}

export function useWiring(wiring: Wiring): void {
  const { set } = useContext(WiringContext);
  const key = JSON.stringify(wiring);
  useEffect(() => {
    set(JSON.parse(key) as Wiring);
  }, [key, set]);
  useEffect(() => () => set(undefined), [set]);
}

export function useCurrentWiring(): Wiring | undefined {
  return useContext(WiringContext).wiring;
}

export function httpLine(call: WiringCall["http"]): string {
  return `${call.method} ${call.path}`;
}

export function WiringStrip({ wiring, onClose }: { wiring: Wiring | undefined; onClose: () => void }) {
  return (
    <section aria-labelledby="wiring-title" className="border-t border-edge bg-card px-6 py-4">
      <div className="mb-3 flex items-baseline justify-between gap-4">
        <h2 id="wiring-title" className="text-sm font-semibold">
          Wiring behind this page
        </h2>
        <button type="button" className="btn btn-quiet text-sm" onClick={onClose}>
          Close wiring
        </button>
      </div>
      {wiring === undefined ? (
        <p className="text-sm text-muted">This page makes no calls of its own.</p>
      ) : (
        <div className="space-y-5">
          <div className="overflow-x-auto">
            <table className="w-full text-left text-sm">
              <caption className="sr-only">Commands and HTTP calls</caption>
              <thead className="text-muted">
                <tr>
                  <th scope="col" className="py-1 pr-4 font-medium">
                    What
                  </th>
                  <th scope="col" className="py-1 pr-4 font-medium">
                    plat
                  </th>
                  <th scope="col" className="py-1 font-medium">
                    HTTP
                  </th>
                </tr>
              </thead>
              <tbody>
                {wiring.calls.map((call) => (
                  <tr key={call.label} className="border-t border-edge/40 align-top">
                    <th scope="row" className="py-2 pr-4 font-normal whitespace-nowrap">
                      {call.label}
                    </th>
                    <td className="py-2 pr-4">
                      <code className="font-mono text-xs whitespace-nowrap">{call.plat}</code>
                    </td>
                    <td className="py-2">
                      <code className="font-mono text-xs whitespace-nowrap">{httpLine(call.http)}</code>
                      {call.http.body !== undefined && (
                        <code className="mt-1 block font-mono text-xs text-muted">{JSON.stringify(call.http.body)}</code>
                      )}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          <div>
            <h3 className="mb-1 text-sm font-medium text-muted">Tables</h3>
            {wiring.tables.length === 0 ? (
              <p className="text-sm text-muted">No tables: this view is held in the host's memory.</p>
            ) : (
              <ul className="grid gap-3 text-sm md:grid-cols-2">
                {wiring.tables.map((t) => (
                  <li key={`${t.database}.${t.table}`}>
                    <code className="font-mono text-xs">
                      {t.database}.{t.table}
                    </code>
                    <span className="block text-muted">{t.note}</span>
                  </li>
                ))}
              </ul>
            )}
          </div>
        </div>
      )}
    </section>
  );
}
