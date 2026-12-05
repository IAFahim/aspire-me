import type { ModuleManifest } from "../ui/manifest.ts";

const namePattern = /^[a-z][a-z0-9-]*$/;

export function discover(found: Readonly<Record<string, unknown>>): ModuleManifest[] {
  const manifests = new Map<string, ModuleManifest>();
  for (const [file, value] of Object.entries(found)) {
    const manifest = (value as { default?: unknown } | undefined)?.default as ModuleManifest | undefined;
    if (manifest === undefined || typeof manifest.name !== "string" || !namePattern.test(manifest.name)) {
      throw new Error(`${file} must default-export a module manifest with a lower-case name.`);
    }
    const folder = /modules\/([^/]+)\/web\//.exec(file)?.[1];
    if (folder !== undefined && folder.toLowerCase() !== manifest.name) {
      throw new Error(`${file} names its module '${manifest.name}', but its folder is '${folder}'.`);
    }
    if (manifests.has(manifest.name)) throw new Error(`Two web manifests name the module '${manifest.name}'.`);
    manifests.set(manifest.name, manifest);
  }
  return [...manifests.values()].sort((a, b) => a.title.localeCompare(b.title));
}

export const compiledModules: readonly ModuleManifest[] = discover(
  import.meta.glob("../../../../modules/*/web/src/manifest.tsx", { eager: true }),
);
