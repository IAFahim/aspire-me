import { useState } from "react";
import { useHintEvents, useReducedMotion } from "@plat/ui";
import { module } from "./api.ts";

export function RallyTable({ player }: { player: string }) {
  const [runs, setRuns] = useState(0);
  const reduced = useReducedMotion();
  useHintEvents((hint) => {
    if (hint.module === module && hint.topic === "rally" && hint.subject === player) setRuns((r) => r + 1);
  });
  return (
    <div className="rally-table" role="img" aria-label={runs === 0 ? "The table, waiting for a rally" : `The table: ${runs} ${runs === 1 ? "rally" : "rallies"} played while you watched`}>
      <span key={runs} className="rally-ball" data-run={runs > 0 && !reduced ? runs : undefined} />
    </div>
  );
}
