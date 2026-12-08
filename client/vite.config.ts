import { defineConfig } from "vite";
import react from "@vitejs/plugin-react";

// In development the API runs on :5080 (dotnet run) and Vite proxies to it,
// so the browser only ever talks to one origin, exactly as in production.
const api = "http://localhost:5080";

export default defineConfig({
  plugins: [react()],
  server: {
    port: 5173,
    proxy: {
      "/api": api,
      "/config.json": api,
    },
  },
  build: {
    outDir: "dist",
    sourcemap: false,
    // MSAL alone is ~400 KB; one bundle is fine for an internal tool.
    chunkSizeWarningLimit: 700,
  },
});
