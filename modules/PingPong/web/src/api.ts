import type { Wiring, WiringTable } from "@plat/ui";

export interface Player {
  name: string;
  count: number;
  lastMessage: string | null;
  lastPingAt: string | null;
}

export interface Pong {
  player: string;
  reply: string;
  count: number;
  at: string;
}

export interface RallyScore {
  player: string;
  hits: number;
  count: number;
  elapsedMilliseconds: number;
}

export interface LeaderboardEntry {
  rank: number;
  player: string;
  count: number;
}

export interface Leaderboard {
  players: LeaderboardEntry[];
}

export const module = "pingpong";
export const watch = { module, topics: ["players", "rally"] } as const;
export const tops = [10, 25, 100] as const;

export const segment = (player: string) => encodeURIComponent(player);
export const playerPath = (player: string) => `/api/pingpong/players/${segment(player)}`;
export const playerPage = (player: string) => `/pingpong/players/${segment(player)}`;

export function pingPath(player: string, message: string): string {
  const trimmed = message.trim();
  return trimmed === "" ? `${playerPath(player)}/ping` : `${playerPath(player)}/ping?message=${encodeURIComponent(trimmed)}`;
}

export function shellQuote(value: string): string {
  return /^[A-Za-z0-9_./:=@-]+$/.test(value) ? value : `'${value.replaceAll("'", `'\\''`)}'`;
}

export function hitsOf(text: string): number {
  const value = Number(text);
  return text.trim() !== "" && Number.isInteger(value) ? value : 0;
}

const storage: WiringTable[] = [
  {
    database: "pingpong",
    table: "OrleansStorage",
    note: "One row per grain: each PlayerGrain's count, last message and last ping, and the LeaderboardGrain's counts. Orleans binary state; in memory when the host runs without a database.",
  },
];

export function leaderboardWiring(top: number): Wiring {
  return {
    calls: [
      { label: "Read the leaderboard", plat: `plat pingpong players list --top ${top}`, http: { method: "GET", path: `/api/pingpong/players?top=${top}` } },
      { label: "The agent's view of it", plat: "plat mcp  (tool pingpong_leaderboard)", http: { method: "GET", path: "/api/pingpong/agent/leaderboard" } },
    ],
    tables: storage,
  };
}

export function playerWiring(player: string, message: string, hits: string): Wiring {
  const trimmed = message.trim();
  const n = hitsOf(hits);
  return {
    calls: [
      { label: "Read the player", plat: `plat pingpong players get ${shellQuote(player)}`, http: { method: "GET", path: playerPath(player) } },
      {
        label: "Send a ping",
        plat: `plat pingpong players ping ${shellQuote(player)}${trimmed === "" ? "" : ` -m ${shellQuote(trimmed)}`}`,
        http: { method: "POST", path: pingPath(player, message) },
      },
      {
        label: "Play a rally",
        plat: `plat pingpong players rally ${shellQuote(player)} --hits ${n}`,
        http: { method: "POST", path: `${playerPath(player)}/rally`, body: { hits: n } },
      },
      { label: "Remove the player", plat: `plat pingpong players remove ${shellQuote(player)}`, http: { method: "DELETE", path: playerPath(player) } },
    ],
    tables: storage,
  };
}
