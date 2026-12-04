import tailwindcss from '@tailwindcss/vite';
import react from '@vitejs/plugin-react';
import { defineConfig, loadEnv } from 'vite';
import { VitePWA } from 'vite-plugin-pwa';

export default defineConfig(({ mode }) => {
  const env = loadEnv(mode, process.cwd(), '');
  const target = env.VITE_API_PROXY_TARGET || 'http://localhost:5090';
  return {
    plugins: [
      react(),
      tailwindcss(),
      VitePWA({
        // Registered manually in main.tsx and only when mocks are off: MSW and the PWA worker
        // can't both control the same scope.
        injectRegister: null,
        registerType: 'autoUpdate',
        includeAssets: ['icon.svg'],
        manifest: {
          name: 'TMS Driver',
          short_name: 'TMS Driver',
          description: 'Trips, stops and documents for drivers',
          lang: 'en',
          start_url: '/',
          display: 'standalone',
          orientation: 'portrait',
          background_color: '#f5f5f4',
          theme_color: '#0f172a',
          icons: [
            { src: 'icon.svg', sizes: 'any', type: 'image/svg+xml', purpose: 'any' },
            { src: 'icon.svg', sizes: 'any', type: 'image/svg+xml', purpose: 'maskable' },
          ],
        },
        workbox: {
          // App shell only. API calls are never cached or queued: no hidden offline queue (T17/T28).
          globPatterns: ['**/*.{js,css,html,svg,woff2}'],
          globIgnores: ['**/mockServiceWorker.js'],
          navigateFallback: '/index.html',
          navigateFallbackDenylist: [/^\/api\//],
        },
        devOptions: { enabled: false },
      }),
    ],
    server: {
      port: Number(process.env.PORT) || 5174,
      strictPort: true,
      proxy: { '/api': { target, changeOrigin: false } },
    },
    preview: { port: 4174, proxy: { '/api': { target, changeOrigin: false } } },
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
