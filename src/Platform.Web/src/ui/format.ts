const numbers = new Intl.NumberFormat(undefined);
const dates = new Intl.DateTimeFormat(undefined, { dateStyle: "medium", timeStyle: "medium" });
const relative = new Intl.RelativeTimeFormat(undefined, { numeric: "auto" });

export const formatNumber = (value: number): string => numbers.format(value);

export const formatDate = (value: string | Date): string => dates.format(typeof value === "string" ? new Date(value) : value);

const steps: [Intl.RelativeTimeFormatUnit, number][] = [
  ["second", 60],
  ["minute", 60],
  ["hour", 24],
  ["day", 30],
  ["month", 12],
  ["year", Number.POSITIVE_INFINITY],
];

export function formatAgo(value: string | Date, now: Date = new Date()): string {
  let amount = ((typeof value === "string" ? new Date(value) : value).getTime() - now.getTime()) / 1000;
  for (const [unit, size] of steps) {
    if (Math.abs(amount) < size) return relative.format(Math.round(amount), unit);
    amount /= size;
  }
  return relative.format(Math.round(amount), "year");
}

export const plural = (count: number, one: string, many: string): string =>
  `${formatNumber(count)} ${new Intl.PluralRules(undefined).select(count) === "one" ? one : many}`;
