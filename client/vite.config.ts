import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';

// El build se publica dentro del proyecto ASP.NET Core (wwwroot), que lo sirve en el mismo origen que la API.
// En Docker se cambia la salida con CELD_CLIENT_OUT.
export default defineConfig({
  plugins: [react()],
  build: {
    outDir: process.env.CELD_CLIENT_OUT ?? '../src/Celd.Api/wwwroot',
    emptyOutDir: true,
  },
  server: {
    port: 5173,
    proxy: {
      // En desarrollo, Vite reenvía la API a ASP.NET Core. Se quita Origin porque el servidor
      // rechaza peticiones que cambian estado desde otro origen (protección CSRF).
      '/api': {
        target: 'http://localhost:5000',
        configure: proxy => proxy.on('proxyReq', req => req.removeHeader('origin')),
      },
      '/health': 'http://localhost:5000',
    },
  },
});
