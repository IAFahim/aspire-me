import { useCallback, useEffect, useState } from "react";

export interface Timer {
  running: boolean;
  seconds: number;
  start: () => void;
  stop: () => number;
  reset: () => void;
}

interface State {
  since: number | undefined;
  banked: number;
}

const elapsed = (state: State, now: number) => state.banked + (state.since === undefined ? 0 : (now - state.since) / 1000);

export function useTimer(now: () => number = Date.now): Timer {
  const [state, setState] = useState<State>({ since: undefined, banked: 0 });
  const [, setTick] = useState(0);
  const running = state.since !== undefined;

  useEffect(() => {
    if (!running) return;
    const id = setInterval(() => setTick((t) => t + 1), 1000);
    return () => clearInterval(id);
  }, [running]);

  const start = useCallback(() => setState((s) => (s.since === undefined ? { ...s, since: now() } : s)), [now]);
  const stop = useCallback(() => {
    const total = Math.round(elapsed(state, now()));
    setState({ since: undefined, banked: total });
    return total;
  }, [state, now]);
  const reset = useCallback(() => setState({ since: undefined, banked: 0 }), []);

  return { running, seconds: Math.floor(elapsed(state, now())), start, stop, reset };
}

export function useNow(every: number): Date {
  const [now, setNow] = useState(() => new Date());
  useEffect(() => {
    const id = setInterval(() => setNow(new Date()), every);
    return () => clearInterval(id);
  }, [every]);
  return now;
}
