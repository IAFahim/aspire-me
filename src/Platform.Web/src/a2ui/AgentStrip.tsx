import { lazy, Suspense } from "react";
import { useQuery, type Watch } from "../ui/hooks.tsx";
import { Loading } from "../ui/components.tsx";
import type { A2uiMessages } from "./A2uiView.tsx";

const A2uiView = lazy(async () => ({ default: (await import("./A2uiView.tsx")).A2uiView }));

export function AgentStrip({ path, surface, watch, onClose }: { path: string; surface: string; watch?: Watch; onClose: () => void }) {
  const query = useQuery<A2uiMessages>(path, watch);
  return (
    <section aria-labelledby="agent-title" className="card mt-6 p-5">
      <div className="mb-3 flex flex-wrap items-baseline justify-between gap-3">
        <div>
          <h2 id="agent-title" className="font-semibold">
            What an agent sees
          </h2>
          <p className="text-sm text-muted">
            The A2UI surface <code className="font-mono text-xs">{surface}</code>, drawn from{" "}
            <code className="font-mono text-xs">GET {path}</code>.
          </p>
        </div>
        <button type="button" className="btn btn-quiet text-sm" onClick={onClose}>
          Close agent view
        </button>
      </div>
      {query.data !== undefined ? (
        <Suspense fallback={<Loading what="the agent renderer" />}>
          <A2uiView messages={query.data} />
        </Suspense>
      ) : query.error !== undefined ? (
        <p className="text-sm text-danger">{query.error.message}</p>
      ) : (
        <Loading what="the agent view" />
      )}
    </section>
  );
}
