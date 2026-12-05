import { defineModule, plural } from "@plat/ui";
import { pendingPath, type Leaves } from "./api.ts";
import { AssetsPage } from "./AssetsPage.tsx";
import { LeavePage } from "./LeavePage.tsx";
import { PeoplePage } from "./PeoplePage.tsx";
import { PersonPage } from "./PersonPage.tsx";

export default defineModule({
  name: "office",
  title: "Office",
  summary: "People, leave and the laptops and phones they hold.",
  routes: [
    { path: "", title: "People", Page: PeoplePage },
    { path: "people/:account", title: "Person", Page: PersonPage },
    { path: "leave", title: "Leave", Page: LeavePage },
    { path: "assets", title: "Assets", Page: AssetsPage },
  ],
  lamp: {
    path: pendingPath,
    topics: ["leave"],
    count: (data) => (data as Leaves).items.length,
    label: (count) => `${plural(count, "leave request", "leave requests")} waiting`,
  },
});
