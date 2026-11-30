import { defineConfig, loadEnv } from 'vite';
import react from '@vitejs/plugin-react';

// The dev server proxies /api and /openapi to Api.CliSiTef, so the browser never needs CORS.
// Override the target with VITE_API_TARGET (e.g. in .env.local).
export default defineConfig(({ mode }) => {
  const env = loadEnv(mode, process.cwd(), '');
  const target = env.VITE_API_TARGET || 'http://127.0.0.1:5080';

  return {
    plugins: [react()],
    server: {
      host: '127.0.0.1',
      port: 5173,
      proxy: {
        '/api': { target, changeOrigin: true },
        '/openapi': { target, changeOrigin: true },
        '/swagger': { target, changeOrigin: true }
      }
    }
  };
});
