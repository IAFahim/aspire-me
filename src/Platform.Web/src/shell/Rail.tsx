import { Lamp } from "../ui/components.tsx";
import { lampColour, type ModuleManifest } from "../ui/manifest.ts";
import { Link } from "../ui/router.tsx";
import type { HiddenModule } from "./platform.ts";

export interface Jack {
  name: string;
  title: string;
  manifest: ModuleManifest | undefined;
  hidden: HiddenModule | undefined;
}

export function jacksOf(compiled: readonly ModuleManifest[], visible: readonly string[], hidden: readonly HiddenModule[]): Jack[] {
  const names = new Set<string>([...visible, ...hidden.map((h) => h.module)]);
  const byName = new Map(compiled.map((m) => [m.name, m]));
  return [...names]
    .map((name) => ({
      name,
      title: byName.get(name)?.title ?? name,
      manifest: byName.get(name),
      hidden: hidden.find((h) => h.module === name),
    }))
    .sort((a, b) => Number(a.hidden !== undefined) - Number(b.hidden !== undefined) || a.title.localeCompare(b.title));
}

export function lampLabel(jack: Jack, count: number): string {
  if (count === 0) return "Nothing waiting";
  return jack.manifest?.lamp?.label(count) ?? `${count} waiting`;
}

export function Rail({ jacks, counts, open }: { jacks: readonly Jack[]; counts: Readonly<Record<string, number>>; open: string | undefined }) {
  return (
    <nav aria-label="Modules" className="flex h-full flex-col gap-1 border-r border-edge/40 px-3 py-5">
      <Link href="/" className="mb-5 block rounded px-2 py-1" aria-current={open === undefined ? "page" : undefined}>
        <span className="block font-mono text-xs text-muted">plat</span>
        <span className="block text-lg font-semibold tracking-tight">Switchboard</span>
      </Link>
      <h2 className="px-2 pb-1 text-xs font-medium tracking-wide text-muted">Jacks</h2>
      <ul className="space-y-1">
        {jacks.map((jack) => {
          const count = counts[jack.name] ?? 0;
          if (jack.hidden !== undefined || jack.manifest === undefined) {
            return (
              <li key={jack.name} className="rounded px-2 py-2 opacity-60">
                <span className="flex items-center gap-3">
                  <Lamp count={0} colour={lampColour(jack.name)} label="Not available" />
                  <span>{jack.title}</span>
                </span>
                <span className="mt-1 block pl-9 text-xs text-muted">
                  {jack.hidden?.reason ?? "This build has no pages for it."}
                  {jack.hidden !== undefined && <code className="block font-mono">{jack.hidden.source}</code>}
                </span>
              </li>
            );
          }
          return (
            <li key={jack.name}>
              <Link
                href={`/${jack.name}`}
                aria-current={open === jack.name ? "page" : undefined}
                className={`flex items-center gap-3 rounded px-2 py-2 ${open === jack.name ? "bg-card font-semibold" : "hover:bg-card"}`}
              >
                <Lamp count={count} colour={lampColour(jack.name)} label={lampLabel(jack, count)} />
                <span>{jack.title}</span>
              </Link>
            </li>
          );
        })}
      </ul>
    </nav>
  );
}
