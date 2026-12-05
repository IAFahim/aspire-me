import { useMemo } from "react";
import { A2uiSurface, type ReactCatalogComponent } from "@a2ui/react";
import { MessageProcessor, type SurfaceModel } from "@a2ui/web_core";
import { basicCatalog } from "@a2ui/web_core/catalogs/basic/v1";

export type A2uiMessages = readonly Record<string, unknown>[];

export function surfacesOf(messages: A2uiMessages): SurfaceModel<ReactCatalogComponent>[] {
  const processor = new MessageProcessor<ReactCatalogComponent>([basicCatalog as never]);
  processor.processMessages(messages as never);
  return Array.from(processor.model.surfacesMap.values());
}

export function A2uiView({ messages }: { messages: A2uiMessages }) {
  const result = useMemo(() => {
    try {
      return { surfaces: surfacesOf(messages), error: undefined };
    } catch (error) {
      return { surfaces: [], error: error instanceof Error ? error.message : String(error) };
    }
  }, [messages]);
  if (result.error !== undefined) {
    return <p className="text-sm text-danger">The agent view could not be drawn: {result.error}</p>;
  }
  return (
    <div className="a2ui-host">
      {result.surfaces.map((surface) => (
        <A2uiSurface key={surface.id} surface={surface} />
      ))}
    </div>
  );
}
