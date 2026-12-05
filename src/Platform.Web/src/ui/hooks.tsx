import { createContext, useCallback, useContext, useEffect, useRef, useState, useSyncExternalStore, type ReactNode } from "react";
import { get } from "./api.ts";
import { ProblemError } from "./problem.ts";
import type { Hint, RealtimeHub, StreamState } from "./realtime.ts";

const HubContext = createContext<RealtimeHub | null>(null);

export function HubProvider({ hub, children }: { hub: RealtimeHub; children: ReactNode }) {
  return <HubContext.Provider value={hub}>{children}</HubContext.Provider>;
}

export function useHub(): RealtimeHub | null {
  return useContext(HubContext);
}

export function useStreamState(): StreamState {
  const hub = useHub();
  return useSyncExternalStore(
    (listener) => hub?.onState(listener) ?? (() => undefined),
    () => hub?.state ?? "stopped",
    () => "stopped",
  );
}

export interface Watch {
  module: string;
  topics: readonly string[];
}

export function useWatch(watch: Watch | undefined, onChange: (hints: Hint[]) => void): void {
  const hub = useHub();
  const latest = useRef(onChange);
  latest.current = onChange;
  const module = watch?.module;
  const topics = watch?.topics.join("|");
  useEffect(() => {
    if (hub === null || module === undefined || topics === undefined) return;
    const stops = topics.split("|").map((topic) => hub.onChange(module, topic, (hints) => latest.current(hints)));
    return () => stops.forEach((stop) => stop());
  }, [hub, module, topics]);
}

export function useHintEvents(listener: (hint: Hint) => void): void {
  const hub = useHub();
  const latest = useRef(listener);
  latest.current = listener;
  useEffect(() => hub?.onEvent((hint) => latest.current(hint)), [hub]);
}

export interface Query<T> {
  data: T | undefined;
  error: ProblemError | Error | undefined;
  loading: boolean;
  refetch: () => void;
}

export function useQuery<T>(path: string | null, watch?: Watch): Query<T> {
  const [state, setState] = useState<{ path: string | null; data: T | undefined; error: ProblemError | Error | undefined; loading: boolean }>(
    { path, data: undefined, error: undefined, loading: path !== null },
  );
  const [version, setVersion] = useState(0);
  const queued = useRef(false);
  const refetch = useCallback(() => {
    if (queued.current) return;
    queued.current = true;
    queueMicrotask(() => {
      queued.current = false;
      setVersion((v) => v + 1);
    });
  }, []);

  useWatch(watch, refetch);

  useEffect(() => {
    if (path === null) return;
    const abort = new AbortController();
    setState((s) => (s.path === path ? { ...s, loading: s.data === undefined } : { path, data: undefined, error: undefined, loading: true }));
    get<T>(path, abort.signal).then(
      (data) => setState({ path, data, error: undefined, loading: false }),
      (error: unknown) => {
        if (abort.signal.aborted) return;
        setState((s) => ({ ...s, path, error: error instanceof Error ? error : new Error(String(error)), loading: false }));
      },
    );
    return () => abort.abort();
  }, [path, version]);

  const current = state.path === path;
  return {
    data: current ? state.data : undefined,
    error: current ? state.error : undefined,
    loading: path !== null && (!current || state.loading),
    refetch,
  };
}

export function useReducedMotion(): boolean {
  return useSyncExternalStore(
    (listener) => {
      const media = window.matchMedia?.("(prefers-reduced-motion: reduce)");
      media?.addEventListener("change", listener);
      return () => media?.removeEventListener("change", listener);
    },
    () => window.matchMedia?.("(prefers-reduced-motion: reduce)").matches ?? false,
    () => false,
  );
}
