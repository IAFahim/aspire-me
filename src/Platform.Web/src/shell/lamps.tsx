import { useEffect, useState } from "react";
import { useQuery } from "../ui/hooks.tsx";
import type { ModuleManifest } from "../ui/manifest.ts";

const seenKey = (module: string) => `plat.seen.${module}`;

function readSeen(module: string): number {
  try {
    return Number(localStorage.getItem(seenKey(module)) ?? "0") || 0;
  } catch {
    return 0;
  }
}

function writeSeen(module: string, value: number): void {
  try {
    localStorage.setItem(seenKey(module), String(value));
  } catch {
    return;
  }
}

export function lampValue(raw: number, seen: number, unseen: boolean): number {
  return unseen ? Math.max(0, raw - seen) : Math.max(0, raw);
}

function LampWatcher({ manifest, open, report }: { manifest: ModuleManifest; open: boolean; report: (name: string, count: number) => void }) {
  const lamp = manifest.lamp;
  const query = useQuery<unknown>(lamp?.path ?? null, lamp === undefined ? undefined : { module: manifest.name, topics: lamp.topics });
  const raw = query.data === undefined || lamp === undefined ? undefined : lamp.count(query.data);
  const [seen, setSeen] = useState(() => readSeen(manifest.name));
  useEffect(() => {
    if (raw === undefined || lamp?.unseen !== true) return;
    if (open || raw < seen) {
      writeSeen(manifest.name, raw);
      setSeen(raw);
    }
  }, [raw, open, seen, lamp?.unseen, manifest.name]);
  useEffect(() => {
    if (raw !== undefined) report(manifest.name, lampValue(raw, open ? raw : seen, lamp?.unseen === true));
  }, [raw, seen, open, lamp?.unseen, manifest.name, report]);
  return null;
}

export function LampWatchers({ modules, open, report }: { modules: readonly ModuleManifest[]; open: string | undefined; report: (name: string, count: number) => void }) {
  return (
    <>
      {modules.map((m) => (
        <LampWatcher key={m.name} manifest={m} open={open === m.name} report={report} />
      ))}
    </>
  );
}
