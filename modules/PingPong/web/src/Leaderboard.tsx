import { useState, type FormEvent } from "react";
import {
  AgentStrip,
  EmptyState,
  Field,
  Link,
  Loading,
  Notice,
  PageHeader,
  formatNumber,
  lampColour,
  navigate,
  useQuery,
  useSearchParam,
  useWiring,
} from "@plat/ui";
import { leaderboardWiring, module, playerPage, tops, watch, type Leaderboard as Board } from "./api.ts";
import { useStableRows } from "./stable.ts";

function topOf(value: string | null): number {
  const n = Number(value);
  return tops.includes(n as (typeof tops)[number]) ? n : tops[0];
}

export function Leaderboard() {
  const [topParam, setTop] = useSearchParam("top");
  const [agent, setAgent] = useSearchParam("a2ui");
  const top = topOf(topParam);
  const board = useQuery<Board>(`/api/pingpong/players?top=${top}`, watch);
  const [pointer, setPointer] = useState(false);
  const [focus, setFocus] = useState(false);
  const rows = useStableRows(board.data?.players ?? [], (r) => r.player, pointer || focus);
  const [name, setName] = useState("");
  useWiring(leaderboardWiring(top));

  const open = (event: FormEvent) => {
    event.preventDefault();
    if (name.trim() !== "") navigate(playerPage(name.trim()));
  };

  return (
    <>
      <PageHeader title="Ping pong" colour={lampColour(module)}>
        <button type="button" className="btn btn-quiet text-sm" aria-pressed={agent === "1"} onClick={() => setAgent(agent === "1" ? null : "1")}>
          {agent === "1" ? "Hide agent view" : "Show agent view"}
        </button>
      </PageHeader>

      <div className="grid gap-8 lg:grid-cols-[minmax(0,2fr)_minmax(16rem,1fr)]">
        <section aria-labelledby="board-title">
          <div className="mb-3 flex flex-wrap items-end justify-between gap-3">
            <h2 id="board-title" className="text-lg font-semibold">
              Leaderboard
            </h2>
            <label className="flex items-center gap-2 text-sm">
              <span className="text-muted">Show</span>
              <select className="input w-auto py-1" value={top} onChange={(e) => setTop(e.target.value === String(tops[0]) ? null : e.target.value)}>
                {tops.map((t) => (
                  <option key={t} value={t}>
                    Top {t}
                  </option>
                ))}
              </select>
            </label>
          </div>
          {board.error !== undefined ? (
            <Notice tone="danger">{board.error.message}</Notice>
          ) : board.data === undefined ? (
            <Loading what="the leaderboard" />
          ) : rows.length === 0 ? (
            <EmptyState title="No one has played yet">
              Type a player name on the right and send a ping, or run <code className="font-mono">plat pingpong players ping alice</code>.
            </EmptyState>
          ) : (
            <table className="card w-full overflow-hidden text-left">
              <caption className="sr-only">Players with the most hits, best first</caption>
              <thead className="border-b border-edge/40 text-sm text-muted">
                <tr>
                  <th scope="col" className="w-16 px-4 py-2 text-right font-medium">
                    Rank
                  </th>
                  <th scope="col" className="px-4 py-2 font-medium">
                    Player
                  </th>
                  <th scope="col" className="px-4 py-2 text-right font-medium">
                    Hits
                  </th>
                </tr>
              </thead>
              <tbody
                onPointerEnter={() => setPointer(true)}
                onPointerLeave={() => setPointer(false)}
                onFocus={() => setFocus(true)}
                onBlur={() => setFocus(false)}
              >
                {rows.map((row) => (
                  <tr key={row.player} className="table-row border-b border-edge/20 last:border-0">
                    <td className="px-4 py-2 text-right text-muted tabular-nums">{formatNumber(row.rank)}</td>
                    <td className="px-4 py-2">
                      <Link href={playerPage(row.player)} className="font-mono underline-offset-2 hover:underline">
                        {row.player}
                      </Link>
                    </td>
                    <td className="px-4 py-2 text-right font-semibold tabular-nums">{formatNumber(row.count)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
        </section>

        <section aria-labelledby="open-title" className="card h-fit p-5">
          <h2 id="open-title" className="mb-3 font-semibold">
            Open a player
          </h2>
          <form onSubmit={open} className="space-y-3">
            <Field label="Player name" name="player" mono autoComplete="off" value={name} onChange={(e) => setName(e.target.value)} hint="Letters, digits, '-', '_' or '.'. A new name starts at zero hits." />
            <button className="btn">Open player</button>
          </form>
        </section>
      </div>

      {agent === "1" && (
        <AgentStrip path="/api/pingpong/agent/leaderboard" surface="a2ui://pingpong/leaderboard" watch={watch} onClose={() => setAgent(null)} />
      )}
    </>
  );
}
