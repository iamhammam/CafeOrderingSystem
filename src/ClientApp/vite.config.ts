import react from '@vitejs/plugin-react';
import { defineConfig } from 'vitest/config';

// Dev: the React app runs on :5173 and proxies the API and the SignalR hub to the ASP.NET Core app on :5080 (same origin, no CORS).
export default defineConfig({
  plugins: [react()],
  server: {
    port: 5173,
    proxy: {
      '/api': 'http://localhost:5080',
      '/health': 'http://localhost:5080',
      '/hubs': { target: 'http://localhost:5080', ws: true }
    }
  },
  test: { environment: 'node', include: ['src/**/*.test.ts'] }
});
