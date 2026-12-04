# TMS — backend

.NET 10 modular monolith (Inflow pattern) on PostgreSQL 17, built from `../docs/arhitektura.md` and the 11 screens in `../docs/design/`.
One database per company (tenant), one schema per module, UUIDv7 keys, outbox/inbox per module, cookie auth + antiforgery, OpenAPI.

**All code is English**: identifiers, tables and columns, enum values, routes, operationIds, OpenAPI descriptions, logs and
error details. Serbian exists only as UI translations on the frontend. Wherever the UI shows a sentence, the API returns a
**message code + params** instead. The full list of codes is in [`MESSAGE-CODES.md`](MESSAGE-CODES.md). The demo *data*
(company names, cities, addresses, notes) is realistic Serbian, because it is data, not code.

## Run it

### Everything in Docker (one command)

```bash
docker compose up -d --build
```

Run it from the TMS root (`docker-compose.yml` lives there). It starts:

| Service | URL |
| --- | --- |
| API | http://localhost:5090 (redirects to Swagger) |
| Swagger UI | http://localhost:5090/swagger |
| ReDoc | http://localhost:5090/redoc |
| OpenAPI JSON | http://localhost:5090/openapi/v1.json |
| PostgreSQL 17 | `localhost:5440`, user `tms` / password `tms` |

The platform admin key in compose is `dev-platform-key` (override with `TMS_PLATFORM_KEY`).
Override ports with `TMS_API_PORT` / `TMS_PG_PORT` (5432 and 5080 were taken on the dev machine, hence 5440/5090).
On startup the API creates `tms_platform` (tenant registry), registers the demo tenant for hosts `localhost`, `127.0.0.1`
and `firma.tms.example`, creates `tms_demo`, applies every module's migrations and loads the demo seed (only into empty tables).

To start from scratch: `docker compose down -v`. To reseed only the demo company while the API keeps running:

```bash
backend/scripts/reset-demo.sh
```

### API from source, database in Docker

```bash
docker compose up -d postgres
```

```bash
dotnet run --project src/Bootstrapper/Tms.Bootstrapper
```

Run the second command from `backend/`. The API listens on http://localhost:5090. Connection settings are in
`src/Bootstrapper/Tms.Bootstrapper/appsettings.json` (`Tenancy:*`).

## Demo users

All demo users have the password **`Demo123!`**. The only place where credentials are defined is
[`seed/demo-users.json`](seed/demo-users.json).

| E-mail | Name | Role |
| --- | --- | --- |
| ana.markovic@primer.example | Ana Marković | `dispatcher` |
| stefan.jovanovic@primer.example | Stefan Jovanović | `sales` |
| jelena.ilic@primer.example | Jelena Ilić | `accountant` |
| marko.stanic@primer.example | Marko Stanić | `fleet` |
| milan.djordjevic@primer.example | Milan Đorđević | `manager` (read-only + user admin) |
| milos.petrovic@primer.example | Miloš Petrović | `driver` (fleet driver M. Petrović) |
| dragan.nikolic@primer.example | Dragan Nikolić | `driver` (fleet driver D. Nikolić) |

The platform admin for the admin app (`/api/platform/*`, not a company user) is **platform@primer.example** / `Demo123!`.
It is created at startup from `Platform:BootstrapAdmin` in `appsettings.Development.json` (Development and compose only).

## Demo data (matches the design screens; 1 Dec 2026 = the seeding day)

Company **Primer firma d.o.o.** (host `localhost`).

| What | Data |
| --- | --- |
| Inquiry and quote | U-0093 → P-0211 (v1 rejected, v2 accepted: 1.200 + 40 = 1.240 EUR, 50% advance) |
| N-2026-0184 | Beograd → Niš → Plovdiv, 12 pal / 7.200 kg, lot L-1 in two legs: T-0410 (own, BG-123-AA, done), T-0412 (Prevoznik Delta, plan v4, in progress). CMR accepted, POD missing. PF-0044, AF-0031 paid 620 EUR. Costs 200 actual + 720 contracted + 20 estimate, revenue split 300 + 900 + 40. |
| N-2026-0187 / 0190 | on draft trip **T-0415** (BG-123-AA, cap. 13 pal): segment B → C 14/13, mass of 0190 unknown, vehicle has a service 2.12. 08–12 → 3 plan problems |
| N-2026-0191 | lot split 8 + 4 from 12; L-1 on T-0409 (plan v4, driver saw v3), L-2 unplanned |
| N-2026-0179 | Novi Sad → Sofija, delivered 28.11. (T-0398), POD missing |
| T-0416 | draft subcontracted trip Beograd → Sofija (9.–10.12.), no carrier yet and no loads: send partner offers for it |
| Overdue | F-2026-0098 (620 of 1.240 open), F-2026-0101 (900), F-2026-0102 (620) → 3 · 2.140 EUR |
| Fleet | BG-123-AA (inspection in 9 days), NS-456-BB, trailer P-07, drivers M. Petrović and D. Nikolić (day off 2.12.) |
| Counters | next final invoice number F-2026-0104, next order N-2026-0192, trip T-0417 |

The demo IDs are stable (see `src/Shared/Tms.Shared.Infrastructure/Seed/Demo.cs`), e.g. N-2026-0184 = `01937a00-0000-7000-8000-000000000501`.

## API conventions (for the frontend)

* **Tenant** comes from the `Host` header (`tenant_domains` in `tms_platform`). Unknown host → `404` with `code: unknown_tenant`.
* **Auth**: `GET /api/auth/antiforgery` → `{ token }` (also cookie `XSRF-TOKEN`). Send `X-XSRF-TOKEN: <token>` on every
  POST/PUT/PATCH/DELETE. `POST /api/auth/login` sets the host-only `tms_session` cookie and returns a **new** `antiforgeryToken`.
  `GET /api/auth/me` returns roles, `permissions` (policy names) and `driverId`. 401/403 are ProblemDetails, never redirects.
* **CORS** with credentials for `http://localhost:5173` and `http://localhost:5174` (`Cors:Origins`).
* **Money**: `{ "amount": "1240.00", "currency": "EUR" }`, a decimal string, stored as `numeric(18,2)` + currency.
  Quantities are numbers; `null` means unknown, never 0.
* **Time**: `timestamptz`, ISO-8601 UTC in the API; every stop has an IANA time zone.
* **Messages**: user-facing texts are `{ code, params }` (work-overview items, flow-bar segments, history, plan problems,
  checklists, generated invoice lines). The frontend translates them. See [`MESSAGE-CODES.md`](MESSAGE-CODES.md).
* **Errors**: RFC 7807 ProblemDetails with an English `title`/`detail` and a stable `code` + `params` (for translation),
  `requestId`, `traceId` (and `problems` / `readiness` / `preconditions` / `errors` where relevant); `X-Request-Id` on every response.
* **Optimistic concurrency**: `version` (PostgreSQL `xmin`) on aggregates. A stale `version` gets `409 concurrency_conflict`.
* **Idempotency**: `Idempotency-Key` header, stored in `infra.idempotency_requests` per user. Same key + same request →
  the stored response is replayed (`Idempotent-Replayed: true`); same key + different request → 422; still running → 409.
  It is required on driver writes and optional on plan confirmation, order and invoice creation, payments and uploads. Only 2xx
  responses are stored, so a failed call can be retried with the same key.
* **Enums** are camelCase strings.

### OpenAPI → `openapi.json`

`dotnet build` (of the Bootstrapper or the whole solution) regenerates [`openapi.json`](openapi.json) next to this README
(`Microsoft.Extensions.ApiDescription.Server`, OpenAPI 3.0.4, so orval reads it without problems). Every operation has a
camelCase `operationId` (e.g. `confirmTripPlan`, `getWorkOverview`). Build-time generation does not touch the database.

## Tests

```bash
dotnet test
```

Docker must be running (the integration tests start `postgres:17` with Testcontainers).

* `tests/Tms.UnitTests` (37 tests) covers domain invariants: capacity per segment (design scenario B → C 14/13),
  unknown mass ≠ 0, the plan state machine and versions, the order of stop events, lot and leg split, half-open
  reservation overlap, one final invoice per order, an advance applied only once, a payment allocation never above the
  open amount nor above what is left on the payment, incoming invoice reconciliation, closed settlements staying immutable, tax rules (domestic VAT per line, exemption with legal
  basis, override, validation), and invoice PDF rendering in sr/en with resource-file labels.
* `tests/Tms.IntegrationTests` (29 tests, real Postgres) covers the unknown host → 404, login/roles/permissions,
  antiforgery, the OpenAPI document, `xmin` → 409, the work overview, the 409 with problems on T-0415, the DB `EXCLUDE`
  constraint, **two concurrent plan confirmations on one vehicle (one wins)**, driver acknowledgement and idempotent stop
  events, the full order-to-cash flow (trip completed → settlement via outbox → POD → **two concurrent final invoices
  (one wins)** → advance applied once → payments), **concurrent allocations never exceeding the open amount**,
  quote versions → order, plus one test per second-pass feature: tax defaults and a domestic VAT preview on a direct (blank) order,
  the invoice PDF generated via the outbox (sr and en), the carrier invoice on a settlement, **cancellation of a started order
  through the saga** (legs off trips, reservations released, advance voided, payment freed, 409 for invoiced orders),
  **platform provisioning of a new company** (own DB, restricted role without DDL, first admin, isolated login),
  lockout + login rate limit (429), per-leg document status, the revenue rules (pallet-km preview, equal split applied,
  manual override), relative demo dates, the work overview served from the read-model tables, the demo reset, and the office list
  features (enriched/paged/filtered order list, trip now/next, saved views, preferences, bulk owner change, notifications, weekly results).

## Solution layout

```text
src/
  Bootstrapper/Tms.Bootstrapper/       Program.cs: loads modules, middleware, OpenAPI/Swagger/ReDoc, provisioning
  Shared/Tms.Shared.Abstractions/      IModule, IModuleClient, IEvent, IUnitOfWork, Money/MoneyDto, roles/policies, exceptions
  Shared/Tms.Shared.Infrastructure/    tenancy (platform DB, host → tenant), TenantDbSession + UnitOfWork (shared connection/transaction),
                                       ModuleDbContext (schema, outbox/inbox), OutboxDispatcher, ModuleClient, idempotency,
                                       ProblemDetails, cookie auth + antiforgery, number series, demo IDs
  Modules/
    Access/      Core | Api                          users, roles, login/logout/me
    Parties/     Core | Api                          clients, carriers, suppliers
    Sales/       Core | Api                          inquiries, quotes with locked versions, accept → order
    Transport/   Core | Application | Infrastructure | Api   orders, lots, legs, trips, stops, loads, plan states, driver API
    Fleet/       Core | Application | Infrastructure | Api   vehicles, trailers, drivers, reservations (EXCLUDE), services, absences
    Finance/     Core | Application | Infrastructure | Api   costs, revenue split, settlements, invoices, numbering, payments
    Documents/   Core | Api                          uploads (bytea), review, CMR/POD status per order
    Reporting/   Core | Api                          read models (event-fed): work overview, KPIs, 4-segment flow bar; Ctrl+K search
  Saga/Tms.Modules.Saga/                         OrderToCash process + order cancellation (O13)
tests/Tms.UnitTests, tests/Tms.IntegrationTests
seed/demo-users.json
tms.http                                         sample requests
```

Modules never reference each other. Cross-module calls go through `IModuleClient` by path (`fleet/reservations/reserve`,
`transport/orders/billing-info`, `documents/orders/status`, ...). Each side keeps its own copy of the contract, and the
request is copied through JSON. Events go through the module's outbox (`transport.outbox_messages`, ...). The hosted
dispatcher polls every tenant DB, sets the tenant context, and delivers each event to its handlers. Each handler runs in
its own transaction together with its inbox row (`finance.inbox_messages`), so redelivery has no double effect.

Events that are wired up: `TripCompleted` → Finance opens the trip settlement. `DocumentUploaded`, `DocumentReviewed` and
`InvoiceIssued` → Transport writes the order history. `TripPlanConfirmed`, `OrderHandedOver`, `OrderDelivered` and
`PaymentAllocated` are published with no subscriber yet.

## Integrity rules and where they live

| Rule (handbook ref) | Implementation |
| --- | --- |
| Tenant from host (T01–T03) | `TenantResolutionMiddleware` + `tms_platform.tenant_domains`; session cookie carries a tenant claim that is validated per request |
| Plan confirmation is atomic (T12, T13) | `PlanningService.ConfirmAsync`: one transaction (`IUnitOfWork`) that locks the trip `FOR UPDATE`, re-validates, reserves in Fleet through `IModuleClient` on the same connection, makes loads current and writes the version snapshot and the outbox event |
| No overlapping reservations | `fleet.reservations.period tstzrange [)` + `EXCLUDE USING gist (resource_id WITH =, period WITH &&) WHERE status='Confirmed'` (migration `ReservationExclusion`) + an app-level check under a savepoint (→ 409 / plan conflict) |
| One current assignment per leg (T11) | partial unique index `ux_trip_loads_current_leg ON transport.trip_loads(leg_id) WHERE is_current` |
| One final invoice per order (T19) | `finance.order_finalizations` PK `order_id` + per-order advisory lock |
| Numbering without MAX+1 (T20) | `{schema}.number_series` row `SELECT … FOR UPDATE` in the business transaction |
| Concurrent payment allocation (T21) | payment and invoice rows `FOR UPDATE`, sum checked in `Payment.Allocate` before commit |
| Advance applied once | unique `finance.advance_applications(advance_invoice_id)` + `FinalInvoicePolicy.ApplyAdvance` |
| Optimistic version (T15) | `xmin` as EF row version → 409 |
| Idempotent driver actions (T17, T28) | `Idempotency-Key` middleware + natural idempotency of stop events |

## Migrations

Each module has its own migrations (in `Migrations/` of its Core or Infrastructure project) and its own history table
`{schema}.__ef_migrations_history`. Startup applies them for every tenant. To add one (example: Transport):

```bash
dotnet tool restore
```

```bash
dotnet ef migrations add <Name> --project src/Modules/Transport/Tms.Modules.Transport.Infrastructure --startup-project src/Modules/Transport/Tms.Modules.Transport.Infrastructure --output-dir Migrations
```

Design-time factories do not need a database. Generating a SQL script with `dotnet ef ... script` uses `TMS_DESIGN_CONNECTION`.

## Configuration

| Key | Meaning |
| --- | --- |
| `Tenancy:AdminConnectionString` | server connection that creates databases (platform + tenants) |
| `Tenancy:TenantConnectionTemplate` | connection string used for tenant DBs (the database name is filled in per tenant) |
| `Tenancy:DemoTenant*`, `EnsureDemoTenant`, `MigrateOnStartup` | demo tenant registration and startup migrations |
| `Seed:DemoUsersFile` | path to `demo-users.json` (default: searched upwards from the app folder) |
| `Security:Antiforgery:Enabled` | leave `true`; it can be switched off only for local experiments |
| `Outbox:Enabled` | hosted outbox dispatcher |
| `Cors:Origins` | SPA origins allowed with credentials |
| `DataProtection:KeysPath` | persistent cookie keys (a volume in compose) |
| `Modules:{name}:Enabled` / `module.{name}.json` | disable a module (Inflow convention) |
| `Tenancy:UseRestrictedRole` | runtime connections use `tms_app_<tenant>` (default true) |
| `Platform:AdminKey` | key for the script API `/platform/tenants` and `/platform/demo/reset` (empty = disabled; `dev-platform-key` in Development and compose) |
| `Platform:AllowDemoReset` | enables the demo reset, both `POST /platform/demo/reset` and `POST /api/platform/demo/reset` (true in Development and compose) |
| `Platform:AdminHosts` | hosts that serve the platform admin API `/api/platform/*` (404 on any other host; empty = disabled). Development and compose: `localhost`, `127.0.0.1`, `admin.localhost`; production `admin.svercer.com` |
| `Platform:TenantHostSuffix` | default hosts of a new company: `{key}.{suffix}` and `{key}-driver.{suffix}` (empty = hosts are required). Development: `localhost`; production `svercer.com` |
| `Platform:BootstrapAdmin:Email`, `:Password`, `:DisplayName` | creates the first platform admin at startup when none exists (only the e-mail is logged) |
| `Security:LoginRateLimit:PermitPerMinute` | login attempts per host + IP per minute (10) |
| `Security:Lockout:MaxFailedAttempts`, `Security:Lockout:Minutes` | account lockout (5 attempts, 15 minutes) |
| `Reporting:MaxStalenessSeconds`, `Reporting:RefreshMinutes`, `Reporting:BackgroundRefresh` | read-model freshness (300 s, 5 min, on) |
| `ReverseProxy:Enabled` | behind a reverse proxy (Caddy): trust `X-Forwarded-For` / `X-Forwarded-Proto` (known networks cleared). Default false; `true` in production |
| `ApiDocs:Enabled` | serves OpenAPI, Swagger UI, ReDoc and the `/` redirect. Default true; `false` in production |

## Features added in the second pass

| Feature | How it works | API |
| --- | --- | --- |
| **Tax rules** | Per company: `finance.tax_rates` (standard, reduced, exempt + legal-basis code). Defaults: `vat_standard` 20 % (domestic default), `vat_reduced` 10 %, `exempt_international_transport` 0 % with `rs_vat_act_art_24_1_7` (applied automatically when the route crosses a border). Tax is applied per invoice line and summed; advance invoices are taxed too (amount = net). **An accountant must confirm the default rules before production use.** | `listTaxRates`, `createTaxRate`, `updateTaxRate`; `taxRateCode` override on `issueFinalInvoice`, `issueAdvanceInvoice`, `previewFinalInvoice` |
| **Invoice PDFs** | `InvoiceIssued` → outbox → Documents renders the PDF with QuestPDF (Community license) in the company's `documentLanguage` and stores it (kind `invoicePdf`). Wording comes from resource files `Pdf/Labels/invoice.{sr,en}.json`; there is no Serbian text in code. Another language is rendered on request. The Docker image installs DejaVu fonts. | `getInvoicePdf` `GET /api/invoices/{id}/pdf?language=sr\|en`; `getIssuerProfile` / `updateIssuerProfile` |
| **OrderToCash saga** | `saga.order_to_cash` follows each order through events (handed over → planned → delivered → documented → invoiced → paid). **Cancellation of a started job (O13):** check finance (409 when the order is on a final invoice) → transport removes legs not yet loaded (confirmed trips go back to draft; trips left empty release their reservations; goods already on a vehicle are reported as `legsInTransit`) → finance voids advance/proforma invoices and returns their payments to the client's free credit. All steps run on the shared tenant transaction, so a failing step rolls back (compensates) the earlier ones and the attempt is recorded as `cancellationFailed`. | `cancelOrder` `POST /api/orders/{id}/cancel`, `getOrderProcess` |
| **Company provisioning** | Platform API (outside tenants, header `X-Platform-Key` = `Platform:AdminKey`; disabled when empty). It creates the database, creates role `tms_app_<key>` (LOGIN, no DDL: USAGE + DML grants, default privileges), runs migrations **as the owner**, runs the initializers (tax defaults, issuer profile), registers the hosts and creates the first admin (role `manager`). At runtime every tenant connection uses its restricted role (`Tenancy:UseRestrictedRole`); the demo tenant uses `tms_app_demo`. | `listPlatformTenants`, `createPlatformTenant` (`/platform/tenants`) |
| **Login protection** | ASP.NET rate limiter on `login`: fixed window per host + IP (`Security:LoginRateLimit:PermitPerMinute`, default 10) → 429 `too_many_requests`. Lockout after `Security:Lockout:MaxFailedAttempts` (5) failures for `Minutes` (15) → 423 `account_locked`. A password reset unlocks the account. | `login` |
| **Reporting read models** | Tables `reporting.order_flows`, `reporting.work_items`, `reporting.projection_markers`. They are refreshed by integration events through the inbox (`OrderFlowChanged`, `TripPlanConfirmed`, `OrderDelivered`, `OrderCancelled`, `Document*`, `InvoiceIssued`, `PaymentAllocated`, `FleetScheduleChanged`...), periodically (`Reporting:RefreshMinutes`, for time-based items), and on read when older than `Reporting:MaxStalenessSeconds`. Reads never call other modules (search stays live). | unchanged routes |
| **Documents per leg** | CMR and POD are required for **every leg**. A document stores `legIds`: the driver's stop decides it automatically; office uploads pass `legId` when the order has several legs (422 `leg_required` otherwise). | `getOrderDocumentStatus`, `uploadDocument` (`legId`), `listDocuments?legId=` |
| **Revenue allocation rule** | Split the order's sales across its trips by `equalPerTrip`, `proportionalToCost` or `palletKm` (Σ pallets × leg `distanceKm`), keeping `directAmount` on the order; preview or apply. Manual override stays available. | `computeRevenueAllocations`, `setRevenueAllocations`, `updateLeg` (`distanceKm`) |
| **Carrier invoice on a settlement** | File-drop flow: upload (kind `incomingInvoice`, `tripId`), then call the settlement endpoint with `documentId` and, now or later, `invoiceNumber` + `amount` + `currency`. It links the open cost of the trip (basis → actual, reconciliation reason when the amount differs) or creates an actual cost. | `linkSettlementIncomingInvoice` |
| **Direct order** | `createOrder` with an empty body creates a blank draft (the N shortcut); client, currency, lines, stops and lots are filled in later. | `createOrder`, `updateOrder` (`clientId`, `currency`), `addOrderLot`, `deleteLot` |
| **Demo reset (dev/test)** | Drops, migrates and reseeds `tms_demo` on the running API (≈1–2 s); other companies are untouched. Enabled by `Platform:AllowDemoReset` (on in Development and compose, off by default), protected by `X-Platform-Key`. Sessions must sign in again afterwards. | `resetDemoTenant` `POST /platform/demo/reset`, or `backend/scripts/reset-demo.sh [api-url]` |
| **Relative demo dates** | The seed shifts all demo dates by (seeding day − 1 Dec 2026), so "loading tomorrow" or "3 days overdue" stay true. | — |

## Office list features (third pass)

| Feature | How it works | API |
| --- | --- | --- |
| **Order list** | Each row adds owner, order-to-cash state, trip numbers, documents done/total (CMR+POD per leg), the most urgent open problem (from the work-overview read model), distance, origin/destination country, transport mode, realization (own/subcontracted/mixed), invoicing and payment state. Filters: client, owner, process state, mode, realization, invoicing, payment, date field + range, hasProblem; paged with the total in `X-Total-Count`. Own fields are filtered in SQL; cross-module fields are filtered in memory over the 2,000 newest matching orders. | `listOrders` |
| **Trip list** | Adds order numbers, the most urgent problem, `now` (not started / at stop / driving / completed) and `next` (next stop with window, planned arrival, ETA); filters `carrierType`, `hasProblem`. | `listTrips` |
| **Saved views** | Per user, optionally shared with the owner's team; the state is opaque JSON from the UI (≤ 64 KB). Only the owner can change or delete a view. | `listSavedViews`, `createSavedView`, `updateSavedView`, `deleteSavedView` (`/api/me/views`) |
| **UI preferences** | Per user, key → JSON (404 when unset). | `getPreference`, `savePreference` (`/api/me/preferences/{key}`) |
| **Notifications** | Raised from events (plan confirmed/rejected, driver acknowledgement, document submitted, payment received, order cancelled) and newly overdue invoices; sent to roles and to the orders' owners; de-duplicated per user. | `listNotifications`, `markNotificationRead`, `markAllNotificationsRead` |
| **Order owner** | New orders are owned by their creator (from a quote: the salesperson). Bulk change requires the `orders.assign` permission (sales, dispatcher, manager); the owner must be an active office user. | `bulkChangeOrderOwner`, `listAssignableUsers` |
| **Results** | Weekly results by trip start week (revenue = revenue allocated to trips, cost = trip costs, `costIsActual`); month summary with expected result, margin, closed settlements and today's receivables. Requires `finance.read`. | `getWeeklyResults`, `getMonthSummary` |

## Partner network, code lists and accounting modules (fourth pass)

| Feature | How it works | API |
| --- | --- | --- |
| **Partner network** | Carriers are Parties with a profile: status `pendingCheck` / `approved` / `blocked` (kept in step with the generic block flag), contact, fleet, CMR policy (valid until, note), licence, partner since. Trips, on-time %, documents % and lanes (first → last stop country, price min–max) are computed from **completed subcontracted trips of the last 90 days** (on time = last stop done by its window end; documents = trip has CMR + POD; price = accepted offer, else the trip cost in Finance). Documents with validity (types from the `documentTypes` list; D10 CMR policy, D11 licence, D12 registration are required), document requests (fulfilled automatically), trip offers. Accepting an offer assigns the trip to the carrier. Only **approved** carriers can be offered or newly assigned a trip (422 `carrier_not_approved`, also on `updateTrip`); approval needs a valid CMR policy (422 `cmr_policy_invalid`). Write permission `partners.manage` (dispatcher, manager). | `listPartners`, `getPartnerKpis`, `getPartner`, `invitePartner`, `updatePartner`, `approvePartner`, `blockPartner`, `sendPartnerToCheck`, `addPartnerDocument`, `requestPartnerDocuments`, `offerTripToPartner`, `acceptPartnerOffer`, `declinePartnerOffer` |
| **Code lists** | New module `Catalog` (schema `catalog`). Ten fixed lists (`goodsTypes`, `vehicleBodies`, `costTypes`, `delayReasons`, `documentTypes`, `units`, `borderCrossings`, `currencies`, `packaging`, `equipment`); items have code, name, one optional extra value, active flag and a usage count (asked from the modules that use the list). Every company starts with the default items. Wired fields: cost `costTypeCode`, lot `goodsTypeCode` / `packagingCode`, stop event `delayReasonCode`, bank line cost type, partner document types. New values must exist and be active (422 `code_not_found` / `code_inactive`); old records keep inactive codes. Write permission `users.manage` (manager). | `listCodeLists`, `listCodeListItems`, `createCodeListItem`, `updateCodeListItem` |
| **Banks** | Company accounts with balance and last statement. **Statement import formats:** ISO 20022 **camt.053** XML (the export of Serbian e-banking) and **CSV** (header `date, counterparty, counterpartyAccount, reference, description, amount, currency`, optional `bankReference`; `,` or `;`; amounts `1234.56` or `1.234,56`, negative = outgoing; dates `yyyy-MM-dd` or `dd.MM.yyyy`). Halcom/Asseco proprietary XML and PDF statements are **not** supported. A line is imported once per account (bank reference or a hash). Suggestions: incoming → open invoice by reference / exact or partial amount / party; outgoing → cost (supplier invoice number, amount, party) or approved payroll (amount, period); confidence high ≥ 80, medium ≥ 50, low ≥ 30. Matching an invoice creates the Finance payment (full amount) and allocates up to the open amount. Record as cost: on an order (normal actual cost) or as an overhead cost kept on the bank line. | `listBankAccounts`, `createBankAccount`, `importBankStatement`, `listBankTransactions`, `getBankKpis`, `matchBankTransactionInvoice`, `matchBankTransactionCost`, `matchBankTransactionPayroll`, `recordBankTransactionCost` |
| **Payroll** | Monthly run per active Fleet driver: base pay (per employee, RSD) + per diems (days abroad × EUR rate, paid in RSD at the configured rate) + overtime − deductions. **Days abroad** = distinct days between leaving the last domestic stop and returning, from completed own trips (`transport/drivers/days-abroad`); a manual change is kept and flagged. Warnings: rates not confirmed, missing base pay, unconfirmed deduction (blocking), open trips, adjusted days. Approve → export CSV for the accountant, bulk payment order CSV (payment code 240). Rates per company, defaults 45 €/day and 117.1520 RSD/EUR with `confirmedByAccountant: false`. | `listPayrollRuns`, `createPayrollRun`, `getPayrollRun`, `updatePayrollLine`, `recalculatePayrollRun`, `approvePayrollRun`, `markPayrollRunPaid`, `exportPayrollRun`, `getPayrollPaymentOrder`, `get/updatePayrollSettings`, `get/updatePayrollEmployee` |
| **Foreign VAT refund** | Requests per EU country and ended period of one calendar year (standard rate per country), receipts from fuel/toll **card CSV import** (`date, provider, country, description, category, vehicle, liters, gross, vat, vatRate, currency, plateOnReceipt`; VAT computed from the rate when empty; duplicates skipped). Status draft → submitted → approved / rejected → appeal (60 days) → approved → paid. Deadline **30 June of the following year** (2026 requests by 30.06.2027). | `listVatRefunds`, `getVatRefundKpis`, `getVatRefund`, `createVatRefund`, `updateVatRefund`, `addVatRefundReceipts`, `removeVatRefundLine`, `submitVatRefund`, `recordVatRefundDecision`, `appealVatRefund`, `markVatRefundPaid`, `listCardTransactions`, `importCardTransactions` |
| **Excise refund** | Quarterly; per vehicle from domestic fuel card receipts: litres, receipts, eligible litres (N2/N3 vehicles, receipts with the plate) × rate. Conditions: receipts with plate, vehicles N2/N3 (checked), mileage records kept, specification signed (confirmed by the accountant). Submit after the quarter ends (409 `excise_quarter_not_ended`), by the end of the next month; the vehicle rows are frozen at submission. Rate per company, default 11.25 RSD/l with `confirmedByAccountant: false` (submission requires confirmation). Vehicles got a `category` (N1/N2/N3). | `listExciseRefunds`, `getExciseRefund`, `confirmExciseConditions`, `submitExciseRefund`, `recordExciseDecision`, `markExciseRefundPaid`, `getExciseSpecification`, `get/updateExciseSettings` |

Demo data for these modules (relative to the seeding day): nine carriers from the design with ~110 completed subcontracted
trips of the last 90 days (no goods attached; CMR/POD for most) and their accepted offers; six more drivers and vehicles
with own international trips in the previous month; payroll for the previous month (draft, one unconfirmed deduction) and
the month before (paid, matched with the salaries line on the RSD statement); two Banca Intesa accounts with open and
resolved lines; VAT requests HU (previous quarter, draft) and HR/AT/SI/HU (first half-year: submitted, approved, paid,
rejected with an open appeal window); excise: current quarter open (148 domestic fuel receipts, 3 without the plate),
previous quarter submitted, the one before paid.

## Platform admin (fifth pass)

The admin app (admin.svercer.com) manages companies without SSH. The routes and shapes are in `openapi.json` under the tag
"Platform admin".

| Feature | How it works | API |
| --- | --- | --- |
| **Platform admins** | Stored in `tms_platform.platform_admins`, separate from company users. Same password hasher, password rule (min. 8), lockout (`Security:Lockout:*`) and `login` rate limit as company sign-in. Cookie `tms_platform` (HttpOnly, SameSite=Strict, Secure=SameAsRequest, 12 h sliding) under its own auth scheme. The default scheme picks it by path for `/api/platform/*`; everything else uses the company cookie `tms_session`. Company policies accept only the company cookie and the platform policy only the platform cookie, so neither authorizes the other. A session ends when its admin is gone or after a password change (security stamp). Antiforgery is the same as for the company API. | `platformLogin`, `platformLogout`, `getPlatformMe`, `getPlatformAntiforgeryToken`, `changePlatformPassword`, `listPlatformAdmins`, `createPlatformAdmin` |
| **Companies** | List and detail show hosts, status, creation and deactivation dates, database name, demo flag and user counts (read from the company DB). Create: key 2–30 characters of `a-z0-9-`. Reserved keys are `admin, app, driver, www, api, mail, ftp` and `*-driver`. Hosts default to `{key}.{suffix}` and `{key}-driver.{suffix}`, and are unique across companies and the admin hosts. The database is `tms_{key, - → _}` and the role `tms_app_{same}`; then migrations and the first admin (role `manager`). PATCH renames and/or replaces the hosts. **Deactivate** keeps the data: its hosts answer 403 `tenant_deactivated` on every `/api` call (no sign-in), background workers skip it and TLS stops being issued. **Activate** applies pending migrations first. The host cache is cleared on every change. | `listPlatformAdminTenants`, `getPlatformAdminTenant`, `createPlatformAdminTenant`, `updatePlatformAdminTenant`, `deactivatePlatformAdminTenant`, `activatePlatformAdminTenant` |
| **Host binding** | `/api/platform/*` is not a company API. It skips tenant resolution and is served only on `Platform:AdminHosts`; other hosts get 404 `not_found`. | — |
| **Demo reset** | The same reset as the script endpoint, for a signed-in platform admin (404 unless `Platform:AllowDemoReset`). | `platformAdminResetDemo` |
| **TLS ask** | `GET /platform/tls/allowed?domain=` for Caddy on-demand certificates. It returns 200 for an admin host, a demo host or a host of an active company, and 404 otherwise. No auth: Caddy calls it inside the Docker network through the API container's alias (`http://tms-api:8080/platform/tls/allowed` in production) and never routes `/platform/*` publicly. Host lookups are cached (60 s hit, 5 s miss). | `tlsAllowed` |

Everything above also runs under a non-superuser owner role (`RestrictedOwnerTests`). The key-based `/platform/*` script
endpoints are unchanged; they still accept `_` in keys.

## Not done / deviations

* **Saga compensation is transactional.** All modules share one tenant database, so the cancellation steps are compensated
  by rolling back the shared transaction. Goods already loaded are not reversed automatically; they are reported for
  operational handling. There is no credit-note flow, so invoiced orders cannot be cancelled.
* There is no backup/restore tooling. Companies and platform admins cannot be deleted (only deactivated / not at all).
* There is no e-mail sending of invoices.
* **Draft trips** keep the last confirmed reservations until they are confirmed again. After a confirmed plan is edited
  (back to draft), the driver API shows the current trip data, not the last confirmed snapshot.
* **Documents** are stored in PostgreSQL (`bytea`, max 20 MB, JPEG/PNG/HEIC/WebP/PDF). No image processing.
* The API is language-neutral (codes + params), so `Accept-Language` is not used. Invoice PDFs are the only server-rendered text.
* The default legal-basis code and tax rates are a proposal; **an accountant has to confirm them**. The same holds for the
  payroll per diem and EUR/RSD rate, the excise rate per litre and the VAT refund deadline rule.
* Partner invitations are recorded but no e-mail is sent; accepting an offer does not create a Finance cost (record it on the settlement).
* Bank statements: camt.053 and CSV only (no Halcom/Asseco XML, no PDF). Overhead costs booked from a bank line stay on the line (they are not Finance order costs).
* The excise specification lists the card receipts present in the system; quarters seeded as already submitted carry only their frozen totals.
