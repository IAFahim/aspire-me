import { defineModule, plural } from "@plat/ui";
import type { Leaderboard as Board } from "./api.ts";
import { Leaderboard } from "./Leaderboard.tsx";
import { PlayerPage } from "./PlayerPage.tsx";

export default defineModule({
  name: "pingpong",
  title: "Ping pong",
  summary: "Players ping, the server pongs and counts the hits.",
  routes: [
    { path: "", title: "Ping pong", Page: Leaderboard },
    { path: "players/:player", title: "Player", Page: PlayerPage },
  ],
  lamp: {
    path: "/api/pingpong/players?top=1000",
    topics: ["players", "rally"],
    count: (data) => (data as Board).players.reduce((sum, p) => sum + p.count, 0),
    unseen: true,
    label: (count) => `${plural(count, "new hit", "new hits")} since you last looked`,
  },
});
