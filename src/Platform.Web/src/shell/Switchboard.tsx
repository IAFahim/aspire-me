import { EmptyState, Lamp, PageHeader } from "../ui/components.tsx";
import { lampColour } from "../ui/manifest.ts";
import { Link } from "../ui/router.tsx";
import { useWiring } from "../ui/wiring.tsx";
import { lampLabel, type Jack } from "./Rail.tsx";

export function Switchboard({ jacks, counts }: { jacks: readonly Jack[]; counts: Readonly<Record<string, number>> }) {
  useWiring({
    calls: [
      { label: "Who you are and what you see", plat: "plat status", http: { method: "GET", path: "/api/platform" } },
      { label: "Live changes that light the lamps", plat: "plat events", http: { method: "GET", path: "/api/events" } },
    ],
    tables: [],
  });
  const usable = jacks.filter((j) => j.hidden === undefined && j.manifest !== undefined);
  const dimmed = jacks.filter((j) => j.hidden !== undefined || j.manifest === undefined);
  return (
    <>
      <PageHeader title="Switchboard" />
      <p className="mb-6 max-w-prose text-muted">A lamp lights when its module has something waiting for you. Open a jack to see what.</p>
      {usable.length === 0 ? (
        <EmptyState title="No modules are plugged in for you">
          Ask the operator to add a module to <code className="font-mono">Platform:Modules</code> on the host, or to your <code className="font-mono">apps</code> policy.
          Run <code className="font-mono">plat status</code> to see why each one is hidden.
        </EmptyState>
      ) : (
        <ul className="grid gap-4 sm:grid-cols-2 xl:grid-cols-3">
          {usable.map((jack) => {
            const count = counts[jack.name];
            return (
              <li key={jack.name}>
                <Link href={`/${jack.name}`} className="card flex h-full items-start gap-4 p-5 hover:border-edge">
                  <Lamp size="lg" count={count} colour={lampColour(jack.name)} label={lampLabel(jack, count ?? 0)} />
                  <span>
                    <span className="block text-lg font-semibold">{jack.title}</span>
                    <span className="block text-sm text-muted">{jack.manifest?.summary}</span>
                    <span className="mt-2 block text-sm">{count === undefined && jack.manifest?.lamp !== undefined ? "Checking…" : lampLabel(jack, count ?? 0)}</span>
                  </span>
                </Link>
              </li>
            );
          })}
        </ul>
      )}
      {dimmed.length > 0 && (
        <section className="mt-10" aria-labelledby="dimmed-title">
          <h2 id="dimmed-title" className="mb-3 text-sm font-medium text-muted">
            Not plugged in for you
          </h2>
          <ul className="grid gap-3 sm:grid-cols-2 xl:grid-cols-3">
            {dimmed.map((jack) => (
              <li key={jack.name} className="card p-4 opacity-70">
                <span className="block font-semibold">{jack.title}</span>
                <span className="block text-sm text-muted">{jack.hidden?.reason ?? "This build has no pages for it."}</span>
                {jack.hidden !== undefined && <code className="mt-1 block font-mono text-xs text-muted">{jack.hidden.source}</code>}
              </li>
            ))}
          </ul>
        </section>
      )}
    </>
  );
}
