import { useRef } from "react";

export function stableOrder<T>(previous: readonly string[], rows: readonly T[], key: (row: T) => string): T[] {
  const byKey = new Map(rows.map((row) => [key(row), row]));
  const kept = previous.flatMap((k) => {
    const row = byKey.get(k);
    return row === undefined ? [] : [row];
  });
  const known = new Set(previous);
  return [...kept, ...rows.filter((row) => !known.has(key(row)))];
}

export function useStableRows<T>(rows: readonly T[], key: (row: T) => string, frozen: boolean): T[] {
  const order = useRef<string[]>([]);
  const shown = frozen ? stableOrder(order.current, rows, key) : [...rows];
  order.current = shown.map(key);
  return shown;
}
