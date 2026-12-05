import { useId } from "react";
import { EmptyState, Link, Loading, Notice, ProblemError, formatNumber, plural, useQuery, useSearchParam, useWiring } from "@plat/ui";
import { clock, isDay, panelPath, panelWiring, utcDay, watchCalls, type Panel as PanelData } from "./api.ts";
import { TelesalesHeader, formatDay, formatPercent } from "./shared.tsx";

const hours = Array.from({ length: 24 }, (_, h) => h);
const hh = (h: number) => String(h).padStart(2, "0");

export function shiftDay(day: string, by: number): string {
  const date = new Date(`${day}T00:00:00Z`);
  date.setUTCDate(date.getUTCDate() + by);
  return date.toISOString().slice(0, 10);
}

export function niceMax(value: number): number {
  if (value <= 4) return 4;
  const step = 10 ** Math.floor(Math.log10(value));
  for (const m of [1, 2, 2.5, 5, 10]) if (m * step >= value) return m * step;
  return 10 * step;
}

export function HourChart({ perHour }: { perHour: readonly number[] }) {
  const titleId = useId();
  const descId = useId();
  const max = niceMax(Math.max(0, ...perHour));
  const width = 720;
  const height = 180;
  const left = 32;
  const bottom = 24;
  const top = 18;
  const plot = height - bottom - top;
  const slot = (width - left) / 24;
  const busiest = perHour.reduce((best, n, h) => (n > (perHour[best] ?? 0) ? h : best), 0);
  const total = perHour.reduce((a, b) => a + b, 0);
  const y = (n: number) => top + plot - (n / max) * plot;
  return (
    <figure className="m-0">
      <svg viewBox={`0 0 ${width} ${height}`} className="h-auto w-full text-ink" role="img" aria-labelledby={`${titleId} ${descId}`}>
        <title id={titleId}>Calls per hour, UTC</title>
        <desc id={descId}>
          {total === 0 ? "No calls this day." : `${plural(total, "call", "calls")} in all. The busiest hour is ${hh(busiest)}:00 with ${plural(perHour[busiest] ?? 0, "call", "calls")}.`}
        </desc>
        {[0, max / 2, max].map((tick) => (
          <g key={tick}>
            <line x1={left} x2={width} y1={y(tick)} y2={y(tick)} stroke="currentColor" strokeOpacity={tick === 0 ? 0.6 : 0.15} />
            <text x={left - 6} y={y(tick)} dy="0.32em" textAnchor="end" fontSize="11" fill="currentColor" fillOpacity={0.7} className="tabular-nums">
              {formatNumber(tick)}
            </text>
          </g>
        ))}
        {hours.map((h) => {
          const n = perHour[h] ?? 0;
          const x = left + h * slot + slot * 0.15;
          const w = slot * 0.7;
          return (
            <g key={h}>
              {n > 0 && <rect x={x} y={y(n)} width={w} height={top + plot - y(n)} fill="currentColor" rx={1.5} />}
              {n > 0 && (
                <text x={x + w / 2} y={y(n) - 4} textAnchor="middle" fontSize="11" fill="currentColor" className="tabular-nums">
                  {formatNumber(n)}
                </text>
              )}
              {h % 3 === 0 && (
                <text x={x + w / 2} y={height - 6} textAnchor="middle" fontSize="11" fill="currentColor" fillOpacity={0.7} className="tabular-nums">
                  {hh(h)}
                </text>
              )}
            </g>
          );
        })}
      </svg>
    </figure>
  );
}

function Stat({ label, value }: { label: string; value: string }) {
  return (
    <div className="card p-4">
      <dt className="text-sm text-muted">{label}</dt>
      <dd className="text-3xl font-semibold tabular-nums">{value}</dd>
    </div>
  );
}

export function Panel() {
  const [dayParam, setDay] = useSearchParam("day");
  const day = isDay(dayParam) ? dayParam : null;
  const panel = useQuery<PanelData>(panelPath(day), watchCalls);
  useWiring(panelWiring(day));
  const shown = panel.data?.day ?? day ?? utcDay();
  const today = utcDay();
  const go = (next: string) => setDay(next === today ? null : next, false);
  const data = panel.data;

  return (
    <>
      <TelesalesHeader title="Panel" />
      <div className="mb-6 flex flex-wrap items-end gap-3">
        <div className="field">
          <label htmlFor="panel-day" className="mb-1 block text-sm font-medium">
            Day (UTC)
          </label>
          <input id="panel-day" type="date" className="input w-auto" value={shown} max={today} onChange={(e) => (isDay(e.target.value) ? go(e.target.value) : undefined)} />
        </div>
        <button type="button" className="btn btn-quiet text-sm" onClick={() => go(shiftDay(shown, -1))}>
          Day before
        </button>
        <button type="button" className="btn btn-quiet text-sm" onClick={() => go(shiftDay(shown, 1))} disabled={shown >= today}>
          Day after
        </button>
        <button type="button" className="btn btn-quiet text-sm" onClick={() => go(today)} disabled={shown === today}>
          Today
        </button>
        <p className="pb-2 text-sm text-muted">{formatDay(shown)}</p>
      </div>

      {dayParam !== null && day === null && (
        <div className="mb-4">
          <Notice tone="danger">“{dayParam}” is not a day. Showing today; pick a day as yyyy-mm-dd.</Notice>
        </div>
      )}

      {panel.error !== undefined ? (
        <Notice tone="danger">{panel.error instanceof ProblemError ? panel.error.message : `The host did not answer: ${panel.error.message}`}</Notice>
      ) : data === undefined ? (
        <Loading what="the panel" />
      ) : (
        <div className="space-y-8">
          <dl className="grid grid-cols-2 gap-4 md:grid-cols-3 xl:grid-cols-6">
            <Stat label="Calls" value={formatNumber(data.calls)} />
            <Stat label="Connects" value={formatNumber(data.connects)} />
            <Stat label="Wins" value={formatNumber(data.wins)} />
            <Stat label="Conversion" value={formatPercent(data.conversion)} />
            <Stat label="Callbacks due" value={formatNumber(data.callbacksDue)} />
            <Stat label="Talk time (m:ss)" value={clock(data.talkSeconds)} />
          </dl>
          <p className="-mt-4 text-sm text-muted">Connects are calls that were answered. Conversion is wins divided by connects.</p>

          <section aria-labelledby="agents-title">
            <h2 id="agents-title" className="mb-3 text-lg font-semibold">
              Agents
            </h2>
            {data.agents.length === 0 ? (
              <EmptyState title="No calls that day">
                Agents show up here once they log a call. Open the <Link className="underline" href="/telesales">
                  agent desk
                </Link> to take a lead.
              </EmptyState>
            ) : (
              <table className="card w-full text-left text-sm">
                <caption className="sr-only">Calls per agent on {formatDay(shown)}</caption>
                <thead className="border-b border-edge/40 text-muted">
                  <tr>
                    <th scope="col" className="px-4 py-2 font-medium">
                      Agent
                    </th>
                    {["Calls", "Connects", "Wins", "Talk time (m:ss)", "Conversion"].map((h) => (
                      <th key={h} scope="col" className="px-4 py-2 text-right font-medium">
                        {h}
                      </th>
                    ))}
                  </tr>
                </thead>
                <tbody>
                  {data.agents.map((a) => (
                    <tr key={a.agent} className="table-row border-b border-edge/20 last:border-0">
                      <th scope="row" className="px-4 py-2 font-mono font-normal">
                        {a.agent}
                      </th>
                      <td className="px-4 py-2 text-right tabular-nums">{formatNumber(a.calls)}</td>
                      <td className="px-4 py-2 text-right tabular-nums">{formatNumber(a.connects)}</td>
                      <td className="px-4 py-2 text-right tabular-nums">{formatNumber(a.wins)}</td>
                      <td className="px-4 py-2 text-right tabular-nums">{clock(a.talkSeconds)}</td>
                      <td className="px-4 py-2 text-right tabular-nums">{formatPercent(a.conversion)}</td>
                    </tr>
                  ))}
                </tbody>
                <tfoot className="border-t border-edge/40 font-semibold">
                  <tr>
                    <th scope="row" className="px-4 py-2 text-left">
                      All agents
                    </th>
                    <td className="px-4 py-2 text-right tabular-nums">{formatNumber(data.calls)}</td>
                    <td className="px-4 py-2 text-right tabular-nums">{formatNumber(data.connects)}</td>
                    <td className="px-4 py-2 text-right tabular-nums">{formatNumber(data.wins)}</td>
                    <td className="px-4 py-2 text-right tabular-nums">{clock(data.talkSeconds)}</td>
                    <td className="px-4 py-2 text-right tabular-nums">{formatPercent(data.conversion)}</td>
                  </tr>
                </tfoot>
              </table>
            )}
          </section>

          <section aria-labelledby="hours-title" className="card p-5">
            <h2 id="hours-title" className="mb-3 text-lg font-semibold">
              Calls per hour <span className="text-sm font-normal text-muted">(UTC)</span>
            </h2>
            <HourChart perHour={data.perHour} />
            <details className="mt-3 text-sm">
              <summary className="cursor-pointer text-muted">Calls per hour as a table</summary>
              <table className="mt-2 text-left">
                <caption className="sr-only">Calls per hour, UTC</caption>
                <thead className="text-muted">
                  <tr>
                    <th scope="col" className="pr-6 font-medium">
                      Hour
                    </th>
                    <th scope="col" className="text-right font-medium">
                      Calls
                    </th>
                  </tr>
                </thead>
                <tbody>
                  {hours.map((h) => (
                    <tr key={h}>
                      <td className="pr-6 tabular-nums">
                        {hh(h)}:00–{hh(h)}:59
                      </td>
                      <td className="text-right tabular-nums">{formatNumber(data.perHour[h] ?? 0)}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </details>
          </section>
        </div>
      )}
    </>
  );
}
