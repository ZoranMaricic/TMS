import tailwindcss from '@tailwindcss/vite';
import react from '@vitejs/plugin-react';
import { defineConfig, loadEnv } from 'vite';

export default defineConfig(({ mode }) => {
  const env = loadEnv(mode, process.cwd(), '');
  const target = env.VITE_API_PROXY_TARGET || 'http://localhost:5090';
  return {
    plugins: [react(), tailwindcss()],
    server: {
      port: Number(process.env.PORT) || 5173,
      strictPort: true,
      proxy: { '/api': { target, changeOrigin: false }, '^/platform/tenants': { target, changeOrigin: false } },
    },
    preview: { port: 4173, proxy: { '/api': { target, changeOrigin: false }, '^/platform/tenants': { target, changeOrigin: false } } },
    build: {
      sourcemap: true,
      rolldownOptions: {
        output: {
          codeSplitting: {
            groups: [
              { name: 'react', test: /node_modules[\\/](react|react-dom|react-router|scheduler)[\\/]/ },
              { name: 'radix', test: /node_modules[\\/](@radix-ui|radix-ui)[\\/]/ },
              { name: 'vendor', test: /node_modules[\\/](i18next|react-i18next|@tanstack|zod|react-hook-form|@hookform|tailwind-merge|clsx|class-variance-authority)[\\/]/ },
            ],
          },
        },
      },
    },
  };
});
