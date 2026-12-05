import type { ComponentType } from "react";

export interface ModuleRoute {
  path: string;
  title: string;
  Page: ComponentType<{ params: Readonly<Record<string, string>> }>;
}

export interface LampQuery {
  path: string;
  topics: readonly string[];
  count: (data: unknown) => number;
  unseen?: boolean;
  label: (count: number) => string;
}

export interface ModuleManifest {
  name: string;
  title: string;
  summary: string;
  routes: readonly ModuleRoute[];
  lamp?: LampQuery;
}

export const lampColour = (module: string): string => `var(--color-lamp-${module}, var(--color-ink))`;

export function defineModule(manifest: ModuleManifest): ModuleManifest {
  return manifest;
}
