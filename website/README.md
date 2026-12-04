# TMS — presentational website

A one-page marketing site for the TMS product. Static HTML/CSS + a small amount
of TypeScript, built with Vite. No framework, no backend.

## Run

```bash
pnpm install
pnpm dev        # http://localhost:5195 (strict port; 5173/5174/5190 are used by other projects)
```

## Build

```bash
pnpm build      # type-check + static output in dist/
pnpm preview    # serve dist/ on http://localhost:5196
```

`dist/` is plain static files and can be hosted anywhere (no server code).

## How it is put together

- `src/i18n/sr.ts`, `src/i18n/en.ts` — **all** visible text. Serbian (Latin) is the
  default; `en.ts` is typed against `sr.ts`, so a missing key fails the build.
- `src/render/page.ts` — renders the page for a language as an HTML string (pure,
  no DOM). The Vite plugin in `vite.config.ts` pre-renders the Serbian page into
  `index.html`, so the built site is readable without JavaScript.
- `src/render/mockups.ts` — HTML/CSS recreations of the product screens from
  `docs/design/*.dc.html` (work overview, order detail, dispatch planner, driver
  app, trip settlement/payments). They are illustrations: hidden from assistive
  tech, nothing focusable, described by a visible caption.
- `src/styles/tokens.css` — design tokens copied from
  `frontend/packages/ui/src/styles/tokens.css` (light + dark). Keep in sync.
- `src/main.ts` — language switch (re-renders, remembers choice in
  `localStorage`, `?lang=en` also works), light/dark/system theme, mobile menu,
  and the demo form (validates, never sends data).

## Accessibility

Skip link, visible 3 px focus ring, semantic landmarks and headings, status
meaning shown with colour **and** symbol/text (✓ ● ! ○), form errors in text
tied to fields, AA contrast in both themes, reduced-motion respected.
