# TMS frontend

pnpm monorepo for the TMS office app, the driver PWA and the platform admin app. Design source: `../docs/design/elevacija/*.dc.html`
("Elevacija": `Elevacija.dc.html` for Today / Orders / Trips, `MainElevacija.dc.html` for the whole app);
the earlier `../docs/design/*.dc.html` still describe the detail screens. UX rules: `../docs/arhitektura.md`.

```
apps/office          React office app (Today, Orders, Trips + 10 detail screens) · http://localhost:5173
apps/driver          Driver PWA (3 screens + trip timeline) · http://localhost:5174
apps/admin           Platform admin (admin.svercer.com): companies, demo reset, platform admins · http://localhost:5175
packages/ui          design tokens (light + dark), i18n setup, theme, shared components
packages/api-client  fetch layer, TanStack Query hooks, MSW mocks, orval output (src/generated)
e2e                  Playwright smoke tests (all apps × sr/en × light/dark), mock API
e2e-live             Playwright flows against the real backend
```

Stack: React 19, Vite 8, TypeScript, Tailwind 4, shadcn-style components on Radix, TanStack Query/Table,
React Hook Form + Zod, React Router 7, react-i18next, MSW 3, orval, vite-plugin-pwa, Vitest, Playwright.

## Run

Requires Node ≥ 22.12 and pnpm (`corepack enable pnpm`).

```bash
pnpm install
```

```bash
pnpm dev            # all apps, with mocks (MSW in the browser)
```

```bash
pnpm dev:office     # or one app
```

| Command | What it does |
| --- | --- |
| `pnpm build` | typechecks every package and builds all apps (`apps/*/dist`) |
| `pnpm test` | Vitest unit/component tests (jsdom + MSW in Node) |
| `pnpm test:e2e` | Playwright tests in mock mode (both apps × sr/en × light/dark); own dev servers on 5273/5274/5275; screenshots in `screenshots/` |
| `pnpm test:e2e:live` | Playwright flows against the **real** backend on :5090 with every write (see “Live-API end-to-end tests”); own dev servers on 5283/5284/5285 |
| `pnpm lint` | ESLint, zero warnings allowed |
| `pnpm api:generate` | regenerates `packages/api-client/src/generated` from `../backend/openapi.json` with orval |

If a port is taken, `PORT=5180 pnpm dev:office` (the Vite config reads `PORT`).

## Platform admin app (apps/admin)

Served at `admin.svercer.com` (production: `:8083` in `Caddyfile.static`, `X-Robots-Tag: noindex`). Platform admins have
their own accounts and cookie session (`/api/platform/auth/*`), separate from company users; the API answers
`/api/platform/*` only on the admin host.

* **Companies**: list with search (name, key, address), create (name, key checked live against the server's rules, first
  admin with a typed or generated password shown once), detail (edit name and hosts, deactivate / activate with
  confirmation, copy links). New companies get `{key}.<suffix>` (office) and `{key}-driver.<suffix>` (driver), where the
  suffix comes from `GET /api/platform/auth/me` (`svercer.com` in production, `localhost` locally). The first visit to a
  new address takes a few seconds while HTTPS is issued.
* **Demo company**: reset with a typed confirmation (hidden when the server has demo reset off).
* **Platform admins**: list, add, change your own password (also in the profile menu, with language, theme, sign out).

```bash
pnpm dev:admin      # http://localhost:5175, mock sign-in admin@svercer.example / Platforma-2026! (MSW only)
```

```bash
VITE_API_MOCKS=false pnpm dev:admin   # real API via the /api proxy; local seed admin: see ../backend/README.md
```

A company deactivated here gets 403 `tenant_deactivated` on its hosts; the office and driver apps then show a
“Company deactivated” notice instead of the sign-in form.

## Mocks vs real API

One switch: `VITE_API_MOCKS` (in `apps/*/.env.development` / `.env.production`).

* `true` (default) — MSW intercepts `/api/*` in the browser with realistic data from the designs
  (Primer firma d.o.o., N-2026-0184, T-0415, BG-123-AA, F-2026-0104 …). The mock database lives in
  `packages/api-client/src/mocks/db.ts`; it is in memory and resets on reload.
* `false` — requests go to the backend through the Vite proxy (`/api` → `http://localhost:5090`, override with
  `VITE_API_PROXY_TARGET`). The app first calls `GET /api/auth/antiforgery`, sends `X-XSRF-TOKEN` from the
  `XSRF-TOKEN` cookie on every write, and shows a sign-in form on 401 (demo users: `../backend/seed/demo-users.json`).

```bash
VITE_API_MOCKS=false pnpm dev:driver
```

### Real API status

`../backend/openapi.json` exists and `pnpm api:generate` produces typed functions + hooks in
`packages/api-client/src/generated` (all go through `orvalFetch` in `src/http.ts`, so they share cookie auth,
antiforgery, `Accept-Language`, `Idempotency-Key` and ProblemDetails → `ApiError`).

Screens use view models from `packages/api-client/src/types.ts`. In real mode every hook calls an adapter
(`src/real/adapters.ts` for auth, overview and driver; `src/real/office.ts` for the other office screens) that maps
the generated DTOs to those view models, resolving business numbers to ids via the `/by-number/` lookups.

The backend is English-only and sends every UI text as `{ code, params }` (`../backend/MESSAGE-CODES.md`). The
view models keep that shape (`Msg`), the MSW mocks emit the same codes, and the office app translates them with
`useMessage()` (`apps/office/src/lib/useMessage.ts`), which also formats dates, money, enum codes and lists inside
params. Translations live under `work`, `due`, `action`, `tripnow`, `notify`, `flowmsg`, `historymsg`, `actor`, `problem`,
`precondition`, `line`, `taxRule` and `enum` in the office locale files, and errors under `common:errors.<code>`.
Only user-entered data (names, addresses, notes, sales line descriptions, reasons) is shown as entered.
To support a new code: add it to both locale files under the matching group.

| Screen / feature | Backend operations | Live e2e |
| --- | --- | --- |
| Sign-in, me | `getAntiforgeryToken`, `login`, `getMe` (+ token refresh/retry on `antiforgery_invalid`; 423 `account_locked` / 429 `too_many_requests` explained) | yes |
| Sign-out (office) | `POST /api/auth/logout` from the profile menu (click the user card at the bottom of the sidebar; works collapsed and by keyboard). Clears the query cache and the notification read-state, then the sign-in form shows (also in mock mode) | yes |
| Danas (Today) | `getWorkOverview`, `listTrips` (date), `getWeeklyResults`, `getMonthSummary` | read |
| Nalozi (Orders list) | `listOrders` (enriched fields + filters, `pageSize`), `listAssignableUsers`, `bulkChangeOrderOwner` | filters, bulk owner |
| Ture (Trips list) | `listTrips` (`now`/`next`, `orderNumbers`, `problem`, `carrierType`) | read |
| Saved views, prefs | `listSavedViews`, `createSavedView`, `updateSavedView`, `deleteSavedView` + `getPreference`/`savePreference` (column choice and widths) | save + share |
| Notifications | `listNotifications`, `markNotificationRead`, `markAllNotificationsRead` | server feed |
| Ponuda | `listInquiries`, `getInquiry`, `getQuote`, `createQuoteVersion`, `sendQuoteVersion`, `acceptQuoteVersion`, `listQuotes`, `createOrderFromQuote` | send → accept → order |
| Novi nalog / N | `createOrder` (`{}` = blank draft), `getOrderByNumber`, `updateOrder` (client, currency, sales lines), `addOrderLot`, `updateLot`, `handOverOrder`, `listParties` | both paths |
| Nalog | `getOrderByNumber`, `getOrderFlow`, `getOrderHistory`, `getOrderFinance`, `listDocuments`, `acceptDocument`/`rejectDocument`, `getOrderDocumentStatus` (CMR/POD per leg), `updateLeg` (km), `getOrderProcess`, `cancelOrder` (saga) | yes |
| Raspodela prodaje | `listRevenueAllocations`, `computeRevenueAllocations` (preview / apply), `setRevenueAllocations` (manual) | preview + apply |
| Dispečing | `listPlanningLegs`, `listTrips`, `getTrip`, `getResourceSchedule`, `assignLegToTrip`, `removeTripLoad`, `createTrip`, `splitLot`, `reorderTripStops`, `updateTrip`, `confirmTripPlan` (409 `problems[]`) | conflict + success |
| Obračun | `listSettlements`, `getSettlement`, `listCosts`, `recordCost`, `uploadDocument` (incomingInvoice) + `linkSettlementIncomingInvoice` (cost, number, amount, currency, reason), `closeSettlement` | cost + carrier invoice |
| Faktura | `previewFinalInvoice` (tax breakdown, optional `taxRateCode`), `issueFinalInvoice` | yes |
| Naplata | `getInvoiceByNumber`, `getInvoicePayments`, `getInvoicePdf` (sr/en), `listPayments`, `recordPayment`, `allocatePayment` | yes (+ PDF 200 in both languages) |
| Podešavanja → firma | `getIssuerProfile`/`updateIssuerProfile` (PDF language), `listTaxRates`/`createTaxRate`/`updateTaxRate` | yes |
| Platform admin (`apps/admin`) | `/api/platform/auth/*`, `/api/platform/tenants` (+ `/{key}`, `/{key}/activate`, `/{key}/deactivate`), `/api/platform/admins`, `/api/platform/demo/reset` | sign in, create, sign in on the new host, deactivate |
| Driver PWA | `listMyTrips`, `getMyTrip`, `acknowledgeMyTripPlan`, `recordMyStopEvent`, `uploadMyTripDocument` | ack, 3 events, POD retry with same key |

### Live-API end-to-end tests

`e2e-live/` drives both apps in real mode (`VITE_API_MOCKS=false`) through every write: quote → order → hand over, blank
order (N) → cancel (saga), planner conflict → split lot / move lot / swap vehicle → confirm, driver acknowledge + events
+ POD upload retried with the same Idempotency-Key, document review, cost, carrier invoice, tax lines + PDF, payment,
revenue allocation, tax rates, company profile, and the platform admin flow (sign in → create company → its admin signs in
on `{key}.localhost` → deactivate → the host shows “Company deactivated”). Users and the password come from
`../backend/seed/demo-users.json`; the platform admin defaults to the local seed `platform@primer.example`
(`TMS_PLATFORM_ADMIN_EMAIL` / `TMS_PLATFORM_ADMIN_PASSWORD`). The reset below still uses the platform key
(`TMS_PLATFORM_KEY`, default `dev-platform-key`). Each run of `e2e-live/admin.spec.ts` leaves a deactivated `e2e-…` company.

The flows change demo data (T-0415 gets confirmed, F-2026-0104 is issued …), so a repeat run needs a fresh seed.
`TMS_E2E_RESET=1` makes `e2e-live/global-setup.ts` call the backend's dev/test endpoint
`POST /platform/demo/reset` (header `X-Platform-Key`; reseeds the demo company only, the API keeps running) before the
flows. The same reset as a script: `../backend/scripts/reset-demo.sh`.

```bash
TMS_E2E_RESET=1 pnpm test:e2e:live
```

Without `TMS_E2E_RESET` the suite runs against the current state and warns.

### Mock scenarios (edge states)

In the browser console (mock mode):

```js
__tmsMock.conflictNextSave()        // next "Save draft" on the new-order screen returns 409 (conflict banner + compare)
__tmsMock.failNextDriverRequest()   // next driver event/upload fails as a network error ("Nije poslato")
__tmsMock.latency(2000)             // slow responses: skeletons, "Proveravam…"
__tmsMock.reset()                   // reset the mock database
```

`/orders/N-0000` returns a 500 with a request id (error state); `/fleet` shows the no-permission state for the
demo dispatcher; the dispatch planner returns a 409 with the per-segment conflicts until you fix them.

## Office lists (Orders, Trips): views, filters, columns, bulk, notifications

* **Quick views** (tabs with counts) are in the URL (`?quick=problem`), so they can be linked.
* **Saved views** store search, filters, the quick view and columns. They come from `/api/me/views?screen=orders|trips`,
  so they follow the user across browsers and can be **shared with the team** (`shared`, owner-only edit, `version`
  for concurrency). If that endpoint is missing (404/405), views are kept in `localStorage['tms-views-<screen>']`
  and sharing is disabled with an explanation. The open view is in the URL (`?view=<id>`).
* **Advanced filters** (status, client, owner, transport mode, realization, invoicing, payment, date field + period)
  are sent to `listOrders` (`ownerUserId`, `dateField`, `from`/`to`, `hasProblem`, `pageSize=200`). Against an older
  backend without the enriched fields, only status and client are offered and the rest is hidden.
* **Columns**: the chooser (show, hide, reorder, reset) and the drag-to-resize headers (←/→ on the focused handle,
  Shift for bigger steps) are per user: saved to the server preference `columns.<screen>`
  (`/api/me/preferences/{key}`) so they follow the user, with a local copy in `localStorage['tms-columns-<screen>']`
  for the first paint and for backends without preferences. When the table is wider than the page it scrolls
  horizontally.
* **Bulk**: select rows, then **Export CSV** (semicolon-separated, UTF-8 with BOM for Excel) or **Change owner**
  (`POST /api/orders/bulk/owner`, picker from `/api/users/assignable`; needs the `orders.assign` permission, and
  partial failures are reported).
* **Side detail**: a row click (or the order/trip id button) opens a drawer with phase steps, the next step, route,
  execution, cargo and sales; `/trips?trip=T-0415` opens one directly.
* **Notifications** (the bell in the rail): `/api/me/notifications` with mark-read / mark-all-read, grouped Today /
  Earlier, All / Unread. Without that endpoint the feed is derived from the open work items, and read state is
  kept in `localStorage['tms-notifications-read']` (the panel says so).
* **Today**: the attention list (5, then "show all"), a KPI strip (`/api/reporting/month-summary?month=YYYY-MM`,
  falling back to workflow counters), today's trips and weekly revenue vs cost (`/api/reporting/weekly-results`,
  hatched bars mean planned costs; also given as an accessible table).
* Backend message codes used here: `trip_now_*`, `trip_next_stop`, `notify_*` (MESSAGE-CODES.md §10–11). Variants
  whose optional params change the sentence (no next city, ETA vs planned time, document without an order) are
  chosen in `apps/office/src/lib/status.ts` → `displayMsg`.
* The rail can be collapsed to icons (`localStorage['tms-rail']`); its badges show the open work items and plan conflicts.

## Office modules: partner network, code lists, banks, payroll, VAT refund, excise refund

These six screens come from the elevacija design update of 2026-12-04 (`docs/design/elevacija/MainElevacija.dc.html`).
The sidebar places them like this: the **Partners** group has *Partner network*; **Finance** has *Banks*, *Payroll*,
*Foreign VAT refund* and *Excise refund* under *Settlements and invoices*; *Code lists* sits next to *Settings* at the
bottom of the rail.

| Screen | Path | API (same routes in mock and real mode) | Read / write permission |
| --- | --- | --- | --- |
| Partner network | `/partners` (`?status`, `?carrier=<id>`) | `/api/partners[/kpis, /invite, /{id}[/approve, /block, /send-to-check, /document-requests, /offers[/{offerId}/accept, /decline]]]`, `PUT /api/partners/{id}` | office / `partners.manage` |
| Code lists | `/code-lists` (`?list=<code>`) | `/api/code-lists`, `/api/code-lists/{list}/items` (live in the backend) | office / `users.manage` |
| Banks | `/finance/banks` (`?account`, `?tab`, `?tx`) | `/api/finance/bank-accounts`, `/bank-transactions[/kpis, /{id}/match, /match-cost, /match-payroll, /record-cost]`, `POST /bank-statements` | `finance.read` / `finance.write` |
| Payroll | `/finance/payroll` (`?month=YYYY-MM`) | `/api/finance/payroll/runs[/{id}[/lines/{lineId}, /recalculate, /approve, /mark-paid, /export, /payment-order]]`, `/payroll/settings` | `finance.read` / `finance.write` |
| Foreign VAT refund | `/finance/vat-refunds` (`?state`, `?refund=<number>`) | `/api/finance/vat-refunds[/kpis, /{id}[/add-card-receipts, /lines/{id}, /submit, /decision, /appeal, /mark-paid]]`, `POST /api/finance/card-transactions/import` | `finance.read` / `finance.write` |
| Excise refund | `/finance/excise` (`?quarter=YYYY-Qn`) | `/api/finance/excise-refunds[/{year}/{quarter}[/confirm, /submit, /decision, /mark-paid, /specification]]`, `/excise-settings` | `finance.read` / `finance.write` |

* The routes and wire shapes match `backend/openapi.json` (regenerated 2026-12-04) and the codes in
  `backend/MESSAGE-CODES.md` §12–13. Wire types are in `packages/api-client/src/moduleDtos.ts`; `queries/moduleAdapters.ts` maps them to the view
  models in `moduleTypes.ts` that the screens use, so a rename on the server is a change in one place. Hooks are in
  `queries/modules.ts`, mock data and routes in `mocks/modules.ts`.
* Payroll and excise totals come from the server (computed from the lines only if missing). The KPI strips of
  Partner network, Banks and VAT refund come from the server's `/kpis` routes. The partner and VAT detail responses
  wrap the list item (`partner`, `request`); the adapters flatten them.
* Partner network: *Edit* in the drawer footer opens a dialog for contact, phone, email, fleet, CMR policy (valid-to
  date and note) and licence valid-to date (`PUT /api/partners/{id}` with `version`). An open trip offer has
  *Mark accepted* and *Mark declined* buttons, for when the carrier answers by phone or email; decline takes an optional
  reason.
* Foreign VAT refund: *Import card receipts* uploads the fuel/toll card CSV (multipart `file`; columns `date, provider,
  country, description, category, vehicle, liters, gross, vat, vatRate, currency, plateOnReceipt`). The dialog shows
  how many rows were imported and how many were already there, and lists skipped rows (`modmsg.csv_invalid_value`).
* **Not on the server yet:** when a module route answers 404, 405 or 501, the screen shows the empty state "This module
  isn't available on the server yet" instead of an error (`QueryGate` in `components/module/ModuleKit.tsx`). The live
  e2e flows in `e2e-live/modules.spec.ts` skip with the same reason.
* Sidebar entries for Banks, Payroll, VAT refund and Excise need `finance.read`. Action buttons only appear with the
  write permission. The server enforces the same rules.
* Defaults the accountant still has to confirm (payroll per diem and EUR rate, excise rate) show an info note with a
  *Confirm* button (`PUT …/payroll/settings` then `recalculate`; `PUT …/excise-settings`). Payroll warnings with
  `params.blocking = "true"` are marked "(blocks approval)"; while `canApprove` is false the Approve button is replaced by
  a hint, and an unconfirmed deduction has a *Confirm* button in its row. Excise *Submit* appears only once the quarter
  has ended (`quarterEnded`); a submitted quarter gets *Record decision*.
* Payroll and excise warnings are message codes under `modmsg.*`; carrier notes and VAT notes/rejection reasons are text
  as entered. Bank match reasons are codes under `banks.reason.*`, excise conditions under `excise.check.*`.
  Errors are under `common:errors.*`; for `excise_conditions_not_met` the toast names the failed conditions.
* Downloads (payroll CSV and payment order, excise specification CSV) use `downloadFile()`, which fetches with the
  session cookie and saves a blob, so MSW can serve them in mock mode.
* Accessibility: filter chips use `aria-pressed`; the code-list toggles are `role="switch"` with the item name in the
  label; tables have captions, row headers and total rows; amounts say *incoming* or *outgoing* for screen readers; VAT
  steps use `aria-current="step"`; the excise conditions say "met" or "not met yet" in words, next to the icon; the
  icon-only "remove receipt" button has the receipt in its accessible name.
* Tests: `apps/office/src/pages/modules/modules.test.tsx` (unit), `e2e/modules.spec.ts` (mock flows, plus screenshots
  `19-*` to `24-*` in sr/en × light/dark), `e2e-live/modules.spec.ts` (live, one flow per module; reruns without a
  demo reset work, except that banks skips once no suggested line is left).

## Languages (sr-Latn default, en)

* Shared strings: `packages/ui/src/i18n/locales/{sr-Latn,en}.json` (namespace `common`).
* App strings: `apps/office/src/locales/*.json` (namespace `office`), `apps/driver/src/locales/*.json` (`driver`).
* The choice is stored in `localStorage['tms-lang']`, sets `<html lang>`, and drives number/date/money formatting
  (`packages/ui/src/lib/format.ts`: `1.240,00 EUR` in sr, `EUR 1,240.00` in en).

Adding or changing a string:

1. Add the key to **both** locale files of the right namespace. Serbian plurals use `_one`, `_few`, `_other`
   (`1 paleta`, `2 palete`, `5 paleta`); English uses `_one`, `_other`.
2. Use it with `t('section.key', { params })`. Never hard-code UI text.
3. `pnpm test` fails if a key used in code is missing in either language, or if the two files have different keys
   (`apps/*/src/i18n.test.ts`).

Adding a language: add the code to `SUPPORTED_LANGUAGES` in `packages/ui/src/i18n/index.ts`, add a JSON file per
namespace, and map it in `toLocale`/`intlLocale` in `format.ts`.

Data entered by users (addresses, driver instructions, party names) is shown as entered and isn't translated.

## Theme (light / dark / system)

Tokens are CSS variables in `packages/ui/src/styles/tokens.css` (`:root` = the Elevacija palette: stone neutrals,
indigo accent, slate rail, rose / amber / sky / emerald status colours, Inter + JetBrains Mono for ids;
`.dark` = dark palette). The driver PWA uses the same tokens, mapped to Tailwind colours (`bg-surface`, `text-muted`, `bg-status-problem` …).
The choice is stored in `localStorage['tms-theme']`; an inline script in each `index.html` applies it before first
paint (no flash). `packages/ui/src/styles/contrast.test.ts` checks WCAG AA contrast for both palettes (text 4.5:1,
UI and chart parts 3:1), including the hatched draft pattern, status bars and the payment chart.

## Patterns implemented

* 4-segment flow bar (plan · execution · documents · billing) with legend; every state has a symbol and words
  (✓ ● ! ◐ ○ ▨), not only colour.
* Exceptions inbox with urgent / today / watch text labels and one action per row; category filters.
* Dispatch planner in 3 columns (cargo → trips → resources), drag-and-drop **and** a "Dodeli turi ▾" menu, segment
  capacity chart (with an accessible table), hatched "Nacrt · nije rezervisano" vs confirmed, confirm with `P`
  (300 ms "Proveravam…", 10 s "Proveri rezultat" retrying with the same Idempotency-Key), 409 shows the server's
  conflicts and keeps the draft.
* Conflict banner that keeps the user's input, with "load new version and compare" and a field-by-field compare.
* Amounts with source (Procena / Ugovoreno / Stvarno) and a breakdown popover ("300 + 900 + 40 = 1.240").
* History side panel; Ctrl+K / `/` global search; `N` new order; skip link; visible focus; `aria-disabled` +
  `aria-describedby` for blocked actions ("Issue final invoice" → "POD missing for leg 2").
* Empty, skeleton, error (with request id + copy) and no-permission states.
* Driver PWA: one task per screen, big bottom action, ≥ 48 px targets, offline banner with write actions disabled,
  Idempotency-Key kept per action and reused on retry, camera upload for CMR/POD/receipt/damage, no prices
  (enforced by `apps/driver/src/noPrices.test.ts`). The service worker caches only the app shell, never API calls,
  and is registered only when mocks are off (MSW and the PWA worker can't share a scope).
