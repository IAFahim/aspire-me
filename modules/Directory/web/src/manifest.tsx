import { defineModule, plural } from "@plat/ui";
import { lockedCount, type Items, type User } from "./api.ts";
import { AuditPage } from "./AuditPage.tsx";
import { ComputerPage, ComputersPage } from "./ComputerPages.tsx";
import { DeskPage } from "./DeskPage.tsx";
import { GroupPage, GroupsPage } from "./GroupPages.tsx";
import { PoliciesPage } from "./PoliciesPage.tsx";
import { TreePage } from "./TreePage.tsx";
import { UserPage } from "./UserPage.tsx";

export default defineModule({
  name: "directory",
  title: "Directory",
  summary: "OUs, users, nested groups, computers and the policies that decide what each desk shows.",
  routes: [
    { path: "", title: "Directory", Page: TreePage },
    { path: "users/:account", title: "User", Page: UserPage },
    { path: "groups", title: "Groups", Page: GroupsPage },
    { path: "groups/:name", title: "Group", Page: GroupPage },
    { path: "computers", title: "Computers", Page: ComputersPage },
    { path: "computers/:name", title: "Computer", Page: ComputerPage },
    { path: "policies", title: "Policies", Page: PoliciesPage },
    { path: "desk", title: "Desk", Page: DeskPage },
    { path: "audit", title: "Audit", Page: AuditPage },
  ],
  lamp: {
    path: "/api/directory/users",
    topics: ["users"],
    count: (data) => lockedCount(data as Items<User>),
    label: (count) => `${plural(count, "account locked", "accounts locked")}`,
  },
});
