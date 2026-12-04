/**
 * Inline-able theme bootstrap. The same logic is inlined in each app's index.html <head>
 * (as a classic script, before CSS) so the correct theme is applied before first paint.
 * Keep in sync with THEME_INIT_SNIPPET below; the theme test asserts they match.
 */
export const THEME_STORAGE_KEY = 'tms-theme';

export const THEME_INIT_SNIPPET = `(function(){try{var t=localStorage.getItem('tms-theme')||'system';var d=t==='dark'||(t==='system'&&matchMedia('(prefers-color-scheme: dark)').matches);var r=document.documentElement;r.classList.toggle('dark',d);r.style.colorScheme=d?'dark':'light';var l=localStorage.getItem('tms-lang');if(l)r.lang=l;}catch(e){}})();`;
