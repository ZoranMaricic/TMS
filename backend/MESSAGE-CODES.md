# Message and label codes

The backend is English-only. It never returns ready-made sentences for the UI. Every user-facing text is a
**code** plus **params** (`MessageDto { code, params }`, params = string → string), and the frontend owns the wording (sr / en).
User-entered data (company names, addresses, cities, notes, sales line descriptions, reasons) is returned as entered.

**Param value format** (always strings):

| Type | Format |
| --- | --- |
| Number | `"14"`, `"7200.5"` |
| Money amount | `"1240.00"` (with a separate `currency` param) |
| Date | `"2026-12-01"` |
| Timestamp | `"2026-12-02T07:00:00Z"` (UTC) |
| Enum | camelCase (`service`, `technicalInspection`) |
| List | comma-separated codes (`"cmr,pod"`) |

A param is **omitted** when its value is unknown (e.g. `pallets` for unknown quantity, `seenVersion` when the driver never saw a version).

## 1. Work overview items — `GET /api/work-overview` → `items[]`

Each item has `urgency` (`urgent` | `today` | `watch`), `category` (`plan` | `documents` | `money` | `fleet`),
`message`, optional `due`, `dueAt`, and `action { kind, targetType, targetId, targetNumber }`.

| message.code | params |
| --- | --- |
| `segment_capacity_exceeded` | trip, segment ("B → C"), afterStop ("B"), load, limit, unit = pallets |
| `segment_mass_exceeded` | trip, segment, afterStop, load, limit, unit = kg |
| `resource_conflict` | trip, planState, resourceType (vehicle\|trailer\|driver), resource, conflictKind (trip\|service\|absence), conflictTrip?, from, to |
| `trip_plan_problems` | trip, count, problems (plan problem codes), order? |
| `trip_plan_conflict` | trip, problems |
| `goods_awaiting_planning` | order, lot, pallets?, from, to |
| `driver_plan_not_acknowledged` | trip, driver, seenVersion?, currentVersion |
| `invoice_overdue` | invoice, client, open, total, currency |
| `documents_missing` | order, kinds, legs (leg numbers with something missing), rejected?, deliveredAt |
| `document_pending_review` | kind, order?, trip?, uploadedBy |
| `resource_document_expiring` / `resource_document_expired` | resourceType, resource, document (technicalInspection\|registration\|drivingLicence), validUntil, daysLeft |

| due.code | params |
| --- | --- |
| `due_loading_at` | at |
| `due_loading_window` | from, to? |
| `due_loading_not_scheduled` | — |
| `due_confirm_before_loading` | — |
| `due_changed_at` | at, minutesAgo |
| `due_overdue_days` | dueDate, days |
| `due_days_since_delivery` | days |
| `due_uploaded_at` | at |
| `due_valid_until` | date, daysLeft |

**action.kind** values: `open_plan`, `replace_vehicle`, `replace_driver`, `plan`, `call_driver`, `request_document`,
`review_document`, `record_payment`, `schedule_service`, `open_driver`. The `targetType` values are: `trip`, `order`,
`invoice`, `document`, `vehicle`, `trailer`, `driver`.

## 2. Plan problems — `getTrip.problems[]`, `validateTripPlan`, 409 `plan_conflict` → `problems[]`

Each problem is `{ code, params, stopId?, segment?, resourceType?, resourceId? }`. `trip.conflictCodes[]` holds the codes that put the plan into conflict.

| code | params |
| --- | --- |
| `empty_plan` | — |
| `vehicle_missing` | — |
| `driver_missing` | — |
| `carrier_missing` | — |
| `segment_capacity_exceeded` | segment, load, limit, unit = pallets |
| `segment_mass_exceeded` | segment, load, limit, unit = kg |
| `mass_unknown` | order, lot |
| `pallets_unknown` | order, lot |
| `stop_order_invalid` | order |
| `times_missing` | — |
| `resource_conflict` | resourceType, resource, conflictKind (trip\|service\|absence), conflictTrip?, from?, to? |
| `leg_taken` | order, lot, trip |

`listPlanningLegs.warningCodes[]` contains `mass_unknown` and/or `pallets_unknown`.

## 3. Flow bar — `listMyActiveOrders`, `getOrderFlow`

Each segment is `{ state: done | inProgress | problem | notStarted, message }`. The order also has a `summary` message.

| Segment | message.code | params |
| --- | --- | --- |
| plan | `plan_confirmed` | version |
| plan | `plan_partial` | planned, total |
| plan | `plan_draft_unreserved` | — |
| plan | `plan_conflict` | — |
| plan | `plan_not_started` | — |
| plan | `order_draft` | — |
| execution | `execution_delivered` | at |
| execution | `execution_in_transit` | leg, legs |
| execution | `execution_not_started` | — |
| documents | `documents_complete` | accepted, required (CMR + POD per leg) |
| documents | `documents_partial` | accepted, required, missing, legs |
| documents | `documents_pending_review` | accepted, required, kinds, legs |
| documents | `documents_missing` | accepted, required, kinds, legs |
| documents | `documents_rejected` | accepted, required, kinds, legs |
| documents | `documents_not_started` | accepted, required |
| billing | `billing_paid` | received, total, currency |
| billing | `billing_invoiced` | received, total, currency |
| billing | `billing_advance_received` | received, total, currency |
| billing | `billing_advance_invoiced` | received, total, currency |
| billing | `billing_overdue` | received, total, currency |
| billing | `billing_not_invoiced` | received, total, currency |
| summary | `order_closed` | — |
| summary | `order_delivered_documents_missing` | kinds, legs |
| summary | otherwise the execution message (when in transit) or the plan message | |

## 4. Order history — `getOrderHistory` → `{ code, params, actorName, actorKind }`

`actorKind` is one of `user`, `driver`, `dispatcherManual` (recorded by a dispatcher on behalf of the driver), or `system`.

| code | params |
| --- | --- |
| `order_created` | order |
| `order_created_from_quote` | order, quote, version |
| `order_handed_over` | order |
| `lot_split` | lot, remainingPallets, newLot, newPallets |
| `leg_split` | via, lot, legs |
| `trip_created` | trip |
| `load_removed` | leg, trip |
| `plan_confirmed` | trip, version, reason? (user text) |
| `plan_conflict` | trip, problems |
| `plan_acknowledged` | trip, version, driver |
| `stop_arrived` / `stop_work_done` / `stop_departed` | stopKind (loading\|unloading\|transshipment\|other), city, leg, trip, note? |
| `order_delivered` | order |
| `trip_completed` | trip |
| `document_uploaded` | kind |
| `document_accepted` | kind |
| `document_rejected` | kind, reason (user text) |
| `invoice_issued` | invoiceKind (final\|advance\|proforma), invoice, total, currency |
| `order_cancelled` | order, reason?, removedLegs, legsInTransit |
| `owner_changed` | owner |

## 5. Checklists

Each checklist item is `{ code, ok, params }`.

**Order readiness** (`getOrderReadiness`, `getOrder.readiness`, 422 `order_not_ready`):

| code | params |
| --- | --- |
| `client_and_sales` | salesLines |
| `cargo` | lots, pallets, massKg?, massUnknown |
| `stops` | pickup?, delivery? |
| `team` | team? |
| `pickup_window` | from?, to? |
| `delivery_window` | from?, to? |

**Final invoice preconditions** (`previewFinalInvoice.preconditions`, 422 `final_invoice_preconditions`):

| code | params |
| --- | --- |
| `delivered` | deliveredAt? |
| `documents` | missing, pending, legs |
| `not_finalized` | order |
| `sales_lines` | count |

## 6. Other codes in payloads

| Where | Field | Values |
| --- | --- | --- |
| Invoice lines | `code` + `params` (when `description` is null) | `advance_for_order` / `proforma_for_order` — params: order, route, percent? |
| Invoice lines | `taxRateCode`, `taxKind`, `taxPercent`, `legalBasisCode` | see section 7 |
| Invoices | `taxBreakdown[]` | per rate: taxRateCode, kind, percent, legalBasisCode, net, tax |
| Collection rows (`getInvoicePayments.rows[]`) | `kind` | `advance` (`reference` = advance invoice number) or `payment` (`reference` = payment number) |
| Settlement | `carrierType` | `own`, `subcontracted` |
| Settlement | `costBases[]` | `estimate`, `contracted`, `actual` |
| Settlement | `awaitingIncomingInvoice` | flag |
| Expiring documents | `document` | `technicalInspection`, `registration`, `drivingLicence` |
| Roles | `code` | `dispatcher`, `sales`, `accountant`, `fleet`, `manager`, `driver` |
| Driver trip stop | `kind` | `loading`, `unloading`, `transshipment`, `other` |
| Driver trip goods | `action` | `load`, `unload` |
| Driver trip goods | `handOverToTrip` | trip number for transshipment |
| Sales line units | `unit` | free text; the seed uses `pallet`, `pcs` |

All enums (statuses, kinds, stages) are camelCase strings listed in `openapi.json`.

## 7. Tax

| Item | Values |
| --- | --- |
| `taxKind` | `standard`, `reduced`, `exempt` |
| Default `taxRateCode` | `vat_standard` (20 %, domestic default), `vat_reduced` (10 %), `exempt_international_transport` (0 %, applied automatically to cross-border routes) |
| `legalBasisCode` | `rs_vat_act_art_24_1_7` (Serbian VAT Act, art. 24(1)(7), international transport). New exemptions created by the company need their own code. |

The defaults must be confirmed by the company's accountant.

## 8. Order-to-cash process (saga) — `getOrderProcess`

`state` is one of `started`, `planned`, `delivered`, `documented`, `invoiced`, `paid`, `cancelled`, `cancellationFailed`.
Each entry in `steps[]` is `{ code, status: done | compensated | failed, at, params }`.

| step code | params |
| --- | --- |
| `order_handed_over` | — |
| `plan_confirmed` | trip, version |
| `order_delivered` | at |
| `documents_complete` | accepted |
| `invoice_issued` | invoice, total, currency |
| `order_paid` | — |
| `cancel_requested` | reason?, fromState |
| `transport_released` | removedLegs, legsInTransit, deliveredLegs, changedTrips, releasedTrips |
| `finance_compensated` | cancelledInvoices, releasedPayments, costsIncurred, currency |
| `cancel_compensated` | error (the code that failed), restoredState |

## 9. Other enums added

| Enum | Values |
| --- | --- |
| Revenue allocation rule (`computeRevenueAllocations.rule`) | `equalPerTrip`, `proportionalToCost`, `palletKm` (needs leg `distanceKm`) |
| Document kind | adds `invoicePdf` (generated invoice PDF: `invoiceId`, `language`) |
| Issuer profile `documentLanguage` | `sr`, `en` (default language of printed PDFs). The PDF wording comes from backend resource files (`Pdf/Labels/invoice.{sr,en}.json`) because the PDF is rendered on the server. |

## 10. Order and trip lists

**Order list** (`listOrders`): the `problem` field is a work-overview message (section 1) and `problemUrgency` is one of
`urgent` | `today` | `watch`. The other values:

| Field | Values |
| --- | --- |
| `toCashState` | same values as section 8 |
| `transportMode` | `domestic`, `export`, `import`, `transit` (company country RS) |
| `realization` | `own`, `subcontracted`, `mixed` (null before any trip carries the order) |
| `invoicing` | `notReady`, `awaitingDocuments`, `ready`, `invoiced` |
| `payment` | `notDue`, `partiallyPaid`, `paid`, `overdue`; null when nothing is invoiced yet |
| `dateField` filter | `loading`, `unloading`, `created` |

**Trip list** (`listTrips`): `problem` and `problemUrgency` work the same way. Position messages:

| Field | code | params |
| --- | --- | --- |
| `now` | `trip_now_not_started` | — |
| `now` | `trip_now_at_stop` | place, stopKind, since |
| `now` | `trip_now_driving` | from, to?, since |
| `now` | `trip_now_completed` | at |
| `next` (or null) | `trip_next_stop` | place, stopKind, windowFrom?, windowTo?, plannedArrival?, eta? (eta only for the last stop) |

## 11. Notifications — `listNotifications`

Each item is `{ id, message, category, urgency, at, read, target: { type, id, number } | null }`. `category` is one of
`plan`, `documents`, `money`, `fleet`, `sales`.

| message.code | params | recipients |
| --- | --- | --- |
| `notify_plan_confirmed` | trip, version | order owners |
| `notify_plan_rejected` | trip, problems | dispatchers + order owners |
| `notify_driver_acknowledged` | trip, driver, version | dispatchers + order owners |
| `notify_document_submitted` | kind, order?, uploadedBy, via (driver\|office) | dispatchers, accountants + order owner |
| `notify_payment_received` | payment, invoice, amount, currency | accountants + order owners |
| `notify_invoice_overdue` | invoice, client, open, currency | accountants + order owners (once per invoice) |
| `notify_order_cancelled` | order, reason? | dispatchers + order owner |

## 12. Partner network, code lists, banks, payroll, VAT and excise refunds

Enum values the UI translates:

| field | values |
| --- | --- |
| partner `status` | `pendingCheck`, `approved`, `blocked` |
| partner document `status` | `valid`, `expiring` (≤ 30 days), `expired`, `missing` |
| partner `rating[].code` | `onTime`, `documents`, `trips90`, `validDocuments` |
| document request `status` | `open`, `fulfilled` |
| offer `status` / `declineReason` | `offered`, `accepted`, `declined` / free text, or `offer_superseded`, `partner_blocked` |
| code list `code` | `goodsTypes`, `vehicleBodies`, `costTypes`, `delayReasons`, `documentTypes`, `units`, `borderCrossings`, `currencies`, `packaging`, `equipment` |
| code list `extraLabelCode` | `handling`, `capacity`, `ledgerAccount`, `responsibility`, `requiredFor`, `symbol`, `border`, `exchangeRate` (null: no extra column) |
| bank transaction `status` | `open`, `matched`, `recordedAsCost` |
| suggestion / matched `kind` | `invoice`, `cost`, `payroll` |
| suggestion `confidence` | `high`, `medium`, `low` |
| suggestion `reasons[]` | `referenceMatches`, `amountEqualsOpen`, `partialPayment`, `partyMatches`, `amountMatches` |
| statement `format` | `csv`, `camt053` |
| payroll run `status` | `draft`, `approved`, `paid` |
| VAT refund `status` | `draft`, `submitted`, `approved`, `rejected`, `appeal`, `paid` |
| card transaction `category` | `fuel`, `toll`, `service`, `parking`, `other` |
| excise quarter `status` | `open`, `submitted`, `approved`, `paid` |
| excise `conditions[].code` | `receiptsWithPlate`, `vehiclesN2N3`, `mileageRecords`, `specificationSigned` |
| vehicle `category` | `N1`, `N2`, `N3` |

Payroll warnings (`getPayrollRun.warnings[]`; every one has `params.blocking` = `"true"` | `"false"`; blocking ones stop approval):

| code | params |
| --- | --- |
| `payroll_rates_unconfirmed` | perDiem, rate, blocking |
| `payroll_base_pay_missing` | driver, blocking |
| `payroll_deduction_unconfirmed` | driver, amount, note, blocking |
| `payroll_open_trips` | driver, trips (comma-joined numbers), blocking=false |
| `payroll_days_adjusted` | driver, computed, days, blocking=false |

Excise vehicle warnings (`getExciseRefund.vehicles[].warnings[]`):

| code | params |
| --- | --- |
| `excise_receipts_without_plate` | count |
| `excise_vehicle_not_eligible` | vehicle, category |
| `excise_vehicle_unknown` | vehicle |

Card CSV import errors (`importCardTransactions.errors[]`, and `errors` on 422 `csv_no_valid_rows`): `csv_invalid_value` {row, column}.

New history code: `trip_carrier_assigned` {trip, carrier} (a partner accepted a trip offer).

## 13. Errors (ProblemDetails)

Every error has an English `title` and `detail` (for logs and developers), plus `code`, `params`, `requestId`, `traceId`,
and sometimes structured members (`problems`, `readiness`, `preconditions`, `errors`, `currentVersion`). The UI translates by `code` + `params`.

### Generic codes

| code | status | params |
| --- | --- | --- |
| `not_found` | 404 | entity, id |
| `unknown_tenant` | 404 | — |
| `tenant_deactivated` | 403 | tenant (every `/api` call on the hosts of a deactivated company) |
| `unauthenticated` | 401 | — |
| `invalid_credentials` | 401 | — |
| `forbidden` | 403 | — |
| `account_locked` | 423 | lockedUntil |
| `too_many_requests` | 429 | retryAfterSeconds (also sent as the `Retry-After` header) |
| `platform_key_invalid` | 401 | — (key-based `/platform/*` script API only) |
| `reset_in_progress` | 409 | — (demo reset already running) |
| `driver_not_linked` | 403 | — |
| `antiforgery_invalid` | 400 | — |
| `bad_request` | 400 | — |
| `invalid_json` | 400 | — |
| `idempotency_key_required` | 400 | — |
| `idempotency_key_invalid` | 400 | — |
| `idempotency_key_reused` | 422 | — |
| `request_in_progress` | 409 | — |
| `concurrency_conflict` | 409 | trip?, currentVersion? |
| `duplicate` | 409 | constraint |
| `reservation_overlap` | 409 | resourceType, resource, conflictKind?, conflictTrip?, from?, to? |
| `foreign_key` | 422 | constraint |
| `server_error` | 500 | — |
| `database_error` | 500 | — |

The `entity` values in `not_found` are: order, lot, leg, stop, load, trip, vehicle, trailer, driver, service, absence, invoice,
payment, cost, settlement, document, inquiry, quote, quoteVersion, party, user, taxRate, orderProcess, savedView, preference, notification,
partner, offer, codeList, codeListItem, bankAccount, bankTransaction, payrollRun, payrollLine, vatRefund, cardTransaction,
tenant, platformAdmin, demoReset (demo reset disabled), route (`/api/platform/*` on a host that is not a platform admin host).

The platform admin API (`/api/platform/*`) uses the same generic codes: `invalid_credentials`, `account_locked`,
`too_many_requests`, `unauthenticated`, `antiforgery_invalid`. Its own business codes are `invalid_tenant_key`,
`tenant_key_reserved`, `tenant_exists`, `host_taken`, `invalid_host`, `hosts_required`, `name_required`, `invalid_email`,
`weak_password`, `email_taken` and `current_password_invalid` (see the table below).

### Business rule codes

Status 409 for conflicts and 422 for rule violations. This table is generated from the source.

| code | params |
| --- | --- |
| `advance_already_applied` | invoice |
| `advance_exceeds_sales` | advances, currency, orderTotal |
| `advance_exceeds_total` | — |
| `allocation_exceeds_sales` | allocated, currency, orderTotal |
| `already_accepted` | — |
| `already_confirmed` | trip, version |
| `already_reviewed` | status |
| `appeal_deadline_passed` | deadline |
| `bank_account_exists` | number |
| `bank_account_missing` | — |
| `bank_line_not_incoming` | — |
| `bank_line_not_outgoing` | — |
| `bank_name_required` | — |
| `bank_transaction_closed` | status |
| `carrier_blocked` | party |
| `carrier_not_approved` | party, status |
| `carrier_not_found` | — |
| `city_required` | — |
| `client_blocked` | client |
| `client_mismatch` | — |
| `client_not_found` | — |
| `cmr_policy_invalid` | party, validUntil |
| `code_exists` | code, list |
| `code_inactive` | code, list |
| `code_not_found` | code, list |
| `code_required` | — |
| `cost_required` | — |
| `cost_type_required` | — |
| `csv_empty` | — |
| `csv_invalid_value` | column, row |
| `csv_no_valid_rows` | — |
| `currency_mismatch` | costCurrency, currency, invoiceCurrency, orderCurrency, otherCurrency, settlementCurrency |
| `current_password_invalid` | — |
| `distance_missing` | trip |
| `draft_exists` | — |
| `driver_not_found` | — |
| `driver_role_exclusive` | — |
| `duplicate_trip` | — |
| `email_required` | — |
| `email_taken` | email |
| `exceeds_open_amount` | currency, invoice, openAmount |
| `exceeds_payment` | currency, payment, unallocated |
| `excise_conditions_not_met` | failed |
| `excise_no_receipts` | — |
| `excise_quarter_not_ended` | periodTo |
| `excise_rate_unconfirmed` | rate |
| `excise_wrong_status` | quarter, status, year |
| `exemption_requires_legal_basis` | code |
| `file_empty` | — |
| `file_required` | — |
| `file_too_large` | maxBytes, maxMb |
| `file_type` | contentType |
| `final_invoice_preconditions` | failed, missingDocuments |
| `host_taken` | host |
| `hosts_required` | — |
| `invalid_account_number` | number |
| `invalid_advance` | — |
| `invalid_amount` | amount, max |
| `invalid_code` | code |
| `invalid_country` | country |
| `invalid_currency` | currency |
| `invalid_days` | days |
| `invalid_direct_amount` | currency, orderTotal |
| `invalid_distance` | — |
| `invalid_email` | — |
| `invalid_host` | host |
| `invalid_kind` | kind |
| `invalid_language` | language |
| `invalid_mass` | — |
| `invalid_month` | month |
| `invalid_pallets` | — |
| `invalid_period` | period |
| `invalid_preference_key` | key |
| `invalid_quarter` | quarter |
| `invalid_range` | maxDays |
| `invalid_rate` | rate |
| `invalid_resource` | — |
| `invalid_selection` | max |
| `invalid_split` | max, min |
| `invalid_split_mass` | maxKg |
| `invalid_stop_list` | — |
| `invalid_tax_code` | code |
| `invalid_tax_id` | — |
| `invalid_tax_percent` | percent |
| `invalid_tenant_key` | key |
| `invalid_vehicle_category` | category |
| `invoice_already_paid` | invoice |
| `invoice_fields_required` | — |
| `invoice_not_issued` | invoice |
| `invoice_number_required` | — |
| `kind_required` | — |
| `leg_already_on_trip` | trip |
| `leg_on_other_trip` | trip |
| `leg_on_trip` | — |
| `leg_planned` | — |
| `leg_required` | — |
| `line_description_required` | — |
| `lines_required` | — |
| `load_picked_up` | — |
| `lot_in_transit` | — |
| `lot_on_trip` | — |
| `lot_planned` | — |
| `mass_unknown` | — |
| `name_required` | — |
| `no_trips` | order |
| `not_a_carrier` | party |
| `not_arrived` | — |
| `not_final` | — |
| `not_view_owner` | — |
| `numbering` | — |
| `offer_closed` | status |
| `offer_exists` | party, trip |
| `order_already_finalized` | order |
| `order_already_invoiced` | — |
| `order_cancelled` | order |
| `order_closed` | order |
| `order_completed` | order |
| `order_exists_for_quote` | quote |
| `order_not_active` | order |
| `order_not_draft` | — |
| `order_not_ready` | missing |
| `owner_not_assignable` | userId |
| `pallets_unknown` | lot |
| `partner_already_approved` | party |
| `partner_exists` | party |
| `payroll_bank_account_missing` | drivers |
| `payroll_exists` | period |
| `payroll_has_blocking_warnings` | warnings |
| `payroll_not_approved` | period |
| `payroll_not_draft` | period, status |
| `payroll_period_in_future` | period |
| `plan_conflict` | count |
| `plan_not_confirmed` | — |
| `plan_version_outdated` | currentVersion |
| `previous_stop_open` | — |
| `proforma_not_payable` | — |
| `quote_has_order` | order |
| `reason_required` | — |
| `registration_required` | — |
| `registration_taken` | registration |
| `roles_required` | — |
| `sales_lines_locked` | — |
| `settlement_closed` | trip, version |
| `state_too_large` | maxKb |
| `statement_account_mismatch` | account, statementAccount |
| `statement_empty` | — |
| `statement_format_unsupported` | format |
| `statement_invalid` | — |
| `stop_order_invalid` | order |
| `stop_passed` | — |
| `supplier_not_found` | — |
| `target_required` | — |
| `tax_rate_exists` | code |
| `tax_rate_not_configured` | international |
| `tax_rate_not_found` | code |
| `tenant_exists` | key |
| `tenant_key_reserved` | key |
| `trailer_not_found` | — |
| `trip_completed` | trip |
| `trip_confirmed` | — |
| `trip_in_execution` | trip |
| `trip_not_on_order` | — |
| `type_required` | — |
| `unknown_role` | roles |
| `user_linked` | — |
| `vat_refund_country_unsupported` | country |
| `vat_refund_deadline_passed` | deadline |
| `vat_refund_empty` | — |
| `vat_refund_overlaps` | country |
| `vat_refund_period_crosses_year` | — |
| `vat_refund_period_not_ended` | periodTo |
| `vat_refund_receipt_not_eligible` | receipt |
| `vat_refund_wrong_status` | expected, number, status |
| `vehicle_not_found` | — |
| `version_locked` | status, version |
| `version_not_accepted` | version |
| `version_not_draft` | version |
| `version_not_open` | status, version |
| `weak_password` | minLength |
| `work_not_done` | — |
