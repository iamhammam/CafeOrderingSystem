import react from '@vitejs/plugin-react';
import { defineConfig } from 'vitest/config';

// Dev: the React app runs on :5173 and proxies the API and the SignalR hub to the ASP.NET Core app on :5080 (same origin, no CORS).
export default defineConfig({
  plugins: [react()],
  server: {
    port: 5173,
    host: '0.0.0.0', // Listen on all interfaces for LAN access
    proxy: {
      '/api': {
        target: 'http://192.168.100.86:5080',
        changeOrigin: true,
      },
      '/health': {
        target: 'http://192.168.100.86:5080',
        changeOrigin: true,
      },
      '/hubs': {
        target: 'http://192.168.100.86:5080',
        ws: true,
        changeOrigin: true
      }
    }
  },
  test: { environment: 'node', include: ['src/**/*.test.ts'] }
});
