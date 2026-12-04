import { defineConfig, type Plugin } from 'vite';
import { DEFAULT_LANG, messages } from './src/i18n/index.ts';
import { renderPage } from './src/render/page.ts';

/**
 * Pre-renders the page markup into index.html (dev and build) so the static
 * dist/ is fully readable without JavaScript. The client re-renders only when
 * the visitor picks a different language.
 */
function prerenderPage(): Plugin {
  return {
    name: 'tms-prerender-page',
    transformIndexHtml(html) {
      const m = messages[DEFAULT_LANG];
      return html
        .replace('<!--lang-->', m.meta.htmlLang)
        .replace('<!--title-->', m.meta.title)
        .replace('<!--description-->', m.meta.description)
        .replace('<!--app-->', renderPage(DEFAULT_LANG));
    },
  };
}

export default defineConfig({
  plugins: [prerenderPage()],
  server: { port: 5195, strictPort: true },
  preview: { port: 5196, strictPort: true },
});
