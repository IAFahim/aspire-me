import { fileURLToPath } from "node:url";
import react from "@vitejs/plugin-react";
import tailwindcss from "@tailwindcss/vite";
import { defineConfig } from "vitest/config";

const here = (path: string) => fileURLToPath(new URL(path, import.meta.url));

const host =
  process.env["services__host__https__0"] ??
  process.env["services__host__http__0"] ??
  process.env["HOST_HTTPS"] ??
  process.env["HOST_HTTP"] ??
  process.env["PLAT_URL"] ??
  "http://localhost:5100";

const port = Number(process.env["PORT"] ?? 5173);

export default defineConfig({
  plugins: [react(), tailwindcss()],
  resolve: {
    alias: { "@plat/ui": here("./src/ui/index.ts") },
  },
  server: {
    port,
    strictPort: process.env["PORT"] !== undefined,
    proxy: {
      "/api": {
        target: host,
        changeOrigin: true,
        secure: false,
        configure: (proxy) => {
          proxy.on("proxyReq", (request) => {
            if (request.getHeader("origin") !== undefined) request.setHeader("origin", new URL(host).origin);
          });
        },
      },
    },
  },
  build: {
    outDir: here("../Platform.Host/wwwroot"),
    emptyOutDir: true,
    assetsInlineLimit: 0,
    chunkSizeWarningLimit: 900,
  },
  test: {
    environment: "jsdom",
    dir: here("../.."),
    include: ["src/Platform.Web/src/**/*.test.{ts,tsx}", "modules/*/web/src/**/*.test.{ts,tsx}"],
    setupFiles: [here("./src/test/setup.ts")],
    css: false,
  },
});
