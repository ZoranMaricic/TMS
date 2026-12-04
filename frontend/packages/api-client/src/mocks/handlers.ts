import { delay, http, HttpResponse, type JsonBodyType } from 'msw';
import type {
  ExceptionItem,
  Invoice,
  OrderDraftInput,
  Overview,
  PlanProblem,
  ProblemDetails,
  SearchResponse,
  SearchResult,
  StopEventType,
  RevenueAllocation,
  TaxRate,
} from '../types';

const PARTIES = [
  { id: 'p-klijent', name: '[Klijent]', city: 'Beograd', blocked: false },
  { id: 'p-beta', name: 'Beta Trade d.o.o.', city: 'Novi Sad', blocked: false },
  { id: 'p-gama', name: 'Gama Logistik d.o.o.', city: 'Pančevo', blocked: false },
];
import { addLotToTrip, bg, buildPlan, db, driverCards, eur, nextTripNumber, overviewExceptionsFromPlan, planDate, removeLotFromTrips } from './db';

import { mockConfig } from './config';
import { listHandlers } from './listHandlers';
import { moduleHandlers } from './modules';
export { mockConfig };

let reqCounter = 4100;
const requestId = () => `req_${Date.now().toString(36)}_${(reqCounter++).toString(36)}`;

const wait = () => (mockConfig.latency ? delay(mockConfig.latency) : Promise.resolve());

function ok(body: JsonBodyType, status = 200) {
  return HttpResponse.json(body, { status, headers: { 'X-Request-Id': requestId() } });
}

function problem(status: number, p: Omit<ProblemDetails, 'status'>) {
  const id = requestId();
  return HttpResponse.json({ type: `https://tms.example/problems/${p.code ?? status}`, status, requestId: id, ...p } as JsonBodyType, {
    status,
    headers: { 'Content-Type': 'application/problem+json', 'X-Request-Id': id },
  });
}

/** Replays the stored response for a repeated Idempotency-Key (T17, T28). */
async function idempotent(request: Request, run: () => Promise<Response> | Response): Promise<Response> {
  const key = request.headers.get('Idempotency-Key');
  if (key && db.idempotency.has(key)) {
    const prev = db.idempotency.get(key)!;
    return HttpResponse.json(prev.body as JsonBodyType, { status: prev.status, headers: { 'Idempotent-Replayed': 'true', 'X-Request-Id': requestId() } });
  }
  const res = await run();
  // never store simulated network errors (Response.error() has type 'error' and no body)
  if (key && res.type !== 'error' && res.status > 0 && res.status < 500) db.idempotency.set(key, { status: res.status, body: await res.clone().json() });
  return res;
}

function mockFlag(name: string): boolean {
  try {
    if (typeof localStorage === 'undefined') return false;
    const v = localStorage.getItem(name);
    if (v) localStorage.removeItem(name);
    return v === '1';
  } catch {
    return false;
  }
}

// ---------------------------------------------------------------- overview
const msg = (code: string, params: Record<string, string> = {}) => ({ code, params });

function buildOverview(): Overview {
  buildPlan(planDate());
  const planEx: ExceptionItem[] = overviewExceptionsFromPlan().flatMap(({ trip, problem: p }): ExceptionItem[] => {
    if (p.code === 'segment_capacity_exceeded')
      return [
        {
          id: `ex-cap-${trip.id}`,
          urgency: 'urgent',
          category: 'plan',
          message: msg('segment_capacity_exceeded', { ...p.params, trip: trip.number, afterStop: (p.params.segment ?? '').split(' ')[0]! }),
          due: msg('due_loading_at', { at: '2026-12-02T07:00:00Z' }),
          action: { kind: 'open_plan', targetType: 'trip', targetNumber: trip.number },
        },
      ];
    if (p.code === 'resource_conflict')
      return [
        {
          id: `ex-res-${trip.id}`,
          urgency: 'urgent',
          category: 'plan',
          message: msg('resource_conflict', { ...p.params, trip: trip.number, planState: 'draft' }),
          due: msg('due_confirm_before_loading'),
          action: { kind: 'replace_vehicle', targetType: 'trip', targetNumber: trip.number },
        },
      ];
    return [];
  });
  const unplanned = db.plan.lots.filter((l) => !l.tripId || db.plan.trips.find((t) => t.id === l.tripId)?.status === 'draft');
  const f0098 = db.invoices['F-2026-0098']!;
  const exceptions: ExceptionItem[] = [
    ...planEx,
    {
      id: 'ex-unplanned-0187',
      urgency: 'today',
      category: 'plan',
      message: msg('goods_awaiting_planning', { order: 'N-2026-0187', lot: 'L-1', pallets: '8', from: 'Beograd', to: 'Niš' }),
      due: msg('due_loading_window', { from: '2026-12-02T07:00:00Z', to: '2026-12-02T09:00:00Z' }),
      action: { kind: 'plan', targetType: 'order', targetNumber: 'N-2026-0187' },
    },
    {
      id: 'ex-ack-0409',
      urgency: 'today',
      category: 'plan',
      message: msg('driver_plan_not_acknowledged', { trip: 'T-0409', driver: 'M. Petrović', seenVersion: '3', currentVersion: '4' }),
      due: msg('due_changed_at', { at: '2026-12-01T10:20:00Z', minutesAgo: '40' }),
      action: { kind: 'call_driver', targetType: 'trip', targetNumber: 'T-0409' },
    },
    {
      id: 'ex-pod-0179',
      urgency: 'watch',
      category: 'documents',
      message: msg('documents_missing', { order: 'N-2026-0179', kinds: 'pod', legs: '1', deliveredAt: '2026-11-28T12:20:00Z' }),
      due: msg('due_days_since_delivery', { days: '3' }),
      action: { kind: 'request_document', targetType: 'order', targetNumber: 'N-2026-0179' },
    },
    ...(Number(f0098.open.amount) > 0
      ? [
          {
            id: 'ex-inv-0098',
            urgency: 'watch',
            category: 'money',
            message: msg('invoice_overdue', { invoice: 'F-2026-0098', client: '[Klijent]', open: f0098.open.amount, total: '1240.00', currency: 'EUR' }),
            due: msg('due_overdue_days', { dueDate: '2026-11-28', days: '3' }),
            action: { kind: 'record_payment', targetType: 'invoice', targetNumber: 'F-2026-0098' },
          } satisfies ExceptionItem,
        ]
      : []),
    {
      id: 'ex-insp-bg123',
      urgency: 'watch',
      category: 'fleet',
      message: msg('resource_document_expiring', { resourceType: 'vehicle', resource: 'BG-123-AA', document: 'technicalInspection', validUntil: '2026-12-10', daysLeft: '9' }),
      due: msg('due_valid_until', { date: '2026-12-10', daysLeft: '9' }),
      action: { kind: 'schedule_service', targetType: 'vehicle', targetNumber: 'BG-123-AA' },
    },
  ];
  const draftPlanned = db.plan.trips.find((t) => t.stops.some((s) => s.lotId === 'L-0187'));
  const confirmed0187 = draftPlanned?.status === 'confirmed';
  const o84 = db.orders['N-2026-0184']!;
  const o79 = db.orders['N-2026-0179']!;
  return {
    generatedAt: new Date().toISOString(),
    team: db.me.team,
    kpis: {
      unplannedLots: { count: unplanned.length + 2, loadingTomorrow: 2 },
      planConflicts: { count: planEx.length },
      missingDocuments: { orders: 4 },
      overdueInvoices: { count: 3, open: eur('2140.00') },
    },
    exceptions,
    myOrders: [
      {
        number: 'N-2026-0184',
        route: ['Beograd', 'Plovdiv'],
        flow: { plan: 'done', execution: 'progress', documents: 'problem', billing: 'partial' },
        messages: o84.flowMessages,
        summary: o84.flowMessages.execution,
      },
      {
        number: 'N-2026-0179',
        route: ['Novi Sad', 'Sofija'],
        flow: { plan: 'done', execution: 'done', documents: 'problem', billing: 'notStarted' },
        messages: o79.flowMessages,
        summary: msg('order_delivered_documents_missing', { kinds: 'pod', legs: '1' }),
      },
      {
        number: 'N-2026-0187',
        route: ['Beograd', 'Niš'],
        flow: { plan: confirmed0187 ? 'done' : 'draft', execution: 'notStarted', documents: 'notStarted', billing: 'notStarted' },
        messages: {
          plan: confirmed0187 ? msg('plan_confirmed', { version: String(draftPlanned!.version) }) : msg('plan_draft_unreserved'),
          execution: msg('execution_not_started'),
          documents: msg('documents_not_started', { accepted: '0', required: '2' }),
          billing: msg('billing_not_invoiced', { received: '0.00', total: '560.00', currency: 'EUR' }),
        },
        summary: confirmed0187 ? msg('plan_confirmed', { version: String(draftPlanned!.version) }) : msg('plan_draft_unreserved'),
      },
    ],
  };
}

// ---------------------------------------------------------------- search
const searchIndex: SearchResult[] = [
  { type: 'order', id: 'N-2026-0184', title: 'N-2026-0184', subtitle: '[Klijent] · Beograd → Plovdiv' },
  { type: 'order', id: 'N-2026-0179', title: 'N-2026-0179', subtitle: '[Klijent] · Novi Sad → Sofija' },
  { type: 'order', id: 'N-2026-0187', title: 'N-2026-0187', subtitle: '[Klijent] · Beograd → Niš' },
  { type: 'trip', id: 'T-0415', title: 'T-0415', subtitle: 'BG-123-AA · M. Petrović' },
  { type: 'trip', id: 'T-0412', title: 'T-0412', subtitle: 'Niš → Plovdiv · [Prevoznik]' },
  { type: 'trip', id: 'T-0416', title: 'T-0416', subtitle: 'KG-789-CC · S. Ilić' },
  { type: 'vehicle', id: 'BG-123-AA', title: 'BG-123-AA', subtitle: '13 pal · 24 t' },
  { type: 'vehicle', id: 'NS-456-BB', title: 'NS-456-BB', subtitle: '13 pal · 24 t' },
  { type: 'party', id: 'p-klijent', title: '[Klijent]', subtitle: 'Beograd · PIB [PIB]' },
  { type: 'party', id: 'p-prevoznik', title: '[Prevoznik]', subtitle: 'Niš' },
  { type: 'invoice', id: 'F-2026-0104', title: 'F-2026-0104', subtitle: '[Klijent] · 1.240,00 EUR' },
  { type: 'invoice', id: 'F-2026-0098', title: 'F-2026-0098', subtitle: '[Klijent] · 1.240,00 EUR' },
];

function search(q: string): SearchResponse {
  const norm = (s: string) => s.toLowerCase().normalize('NFD').replace(/[̀-ͯ]/g, '').replace(/[\s-]/g, '');
  const nq = norm(q);
  const hits = searchIndex.filter((r) => norm(`${r.title} ${r.subtitle}`).includes(nq));
  const types = ['order', 'trip', 'vehicle', 'party', 'invoice'] as const;
  return { query: q, groups: types.map((type) => ({ type, items: hits.filter((h) => h.type === type) })).filter((g) => g.items.length) };
}

// ---------------------------------------------------------------- handlers
export const handlers = [
  // ---- office
  http.get('/api/auth/me', async () => {
    await wait();
    if (db.signedOut) return problem(401, { title: 'Not signed in', code: 'unauthorized' });
    return ok(db.me);
  }),
  http.get('/api/auth/antiforgery', () => new HttpResponse(null, { status: 204 })),
  http.post('/api/auth/login', async ({ request }) => {
    const b = (await request.json().catch(() => ({}))) as { email?: string; password?: string };
    if (!b.email || !b.password) return problem(401, { title: 'Invalid credentials', code: 'invalid_credentials' });
    db.signedOut = false;
    return new HttpResponse(null, { status: 204 });
  }),
  http.post('/api/auth/logout', () => {
    db.signedOut = true;
    return new HttpResponse(null, { status: 204 });
  }),

  http.get('/api/workspace/overview', async () => {
    await wait();
    return ok(buildOverview());
  }),

  http.get('/api/search', async ({ request }) => {
    await delay(mockConfig.latency ? 120 : 0);
    const q = new URL(request.url).searchParams.get('q') ?? '';
    return ok(search(q));
  }),

  http.get('/api/sales/inquiries/:number', async ({ params }) => {
    await wait();
    if (params.number !== db.inquiry.number) return problem(404, { title: 'Inquiry not found', code: 'not_found' });
    return ok(db.inquiry);
  }),

  http.post('/api/sales/inquiries/:number/quote/versions', async ({ request }) => {
    await wait();
    const { fromVersion } = (await request.json()) as { fromVersion: number };
    const base = db.inquiry.quote.versions.find((v) => v.version === fromVersion);
    if (!base) return problem(422, { title: 'Version does not exist', code: 'validation' });
    const next = Math.max(...db.inquiry.quote.versions.map((v) => v.version)) + 1;
    db.inquiry.quote.versions.push({ ...structuredClone(base), version: next, status: 'draft', decidedAt: undefined });
    return ok(db.inquiry);
  }),

  http.get('/api/sales/quotes/:quote/versions/:version/pdf', ({ params }) => {
    const text = `Quote ${String(params.quote)} v${String(params.version)} - mock PDF`;
    const pdf = `%PDF-1.4\n1 0 obj<</Type/Catalog/Pages 2 0 R>>endobj\n2 0 obj<</Type/Pages/Kids[3 0 R]/Count 1>>endobj\n3 0 obj<</Type/Page/Parent 2 0 R/MediaBox[0 0 595 842]/Contents 4 0 R/Resources<</Font<</F1 5 0 R>>>>>>endobj\n4 0 obj<</Length ${text.length + 30}>>stream\nBT /F1 18 Tf 72 760 Td (${text}) Tj ET\nendstream endobj\n5 0 obj<</Type/Font/Subtype/Type1/BaseFont/Helvetica>>endobj\ntrailer<</Root 1 0 R>>\n%%EOF`;
    return new HttpResponse(pdf, { headers: { 'Content-Type': 'application/pdf' } });
  }),

  http.post('/api/sales/inquiries/:number/quote/versions/:version/:action', async ({ params }) => {
    await wait();
    const v = db.inquiry.quote.versions.find((x) => x.version === Number(params.version));
    if (!v) return problem(404, { title: 'Quote version not found', code: 'not_found', params: { entity: 'quoteVersion' } });
    if (params.action === 'send') {
      if (v.status !== 'draft') return problem(422, { title: 'Version is not a draft', code: 'version_not_draft', params: { version: String(v.version) } });
      v.status = 'sent';
    } else {
      if (v.status !== 'sent') return problem(422, { title: 'Version is not open', code: 'version_not_open', params: { status: v.status, version: String(v.version) } });
      if (db.inquiry.createdOrder) return problem(409, { title: 'Quote already has an order', code: 'quote_has_order', params: { order: db.inquiry.createdOrder } });
      db.inquiry.quote.versions.forEach((x) => x.status === 'accepted' && (x.status = 'rejected'));
      v.status = 'accepted';
      v.decidedAt = new Date().toISOString();
    }
    return ok(db.inquiry);
  }),

  http.post('/api/dispatch/lots/:id/split', async ({ params, request }) => {
    await wait();
    const { pallets } = (await request.json()) as { pallets: number };
    const lot = db.plan.lots.find((l) => l.id === params.id);
    if (!lot) return problem(404, { title: 'Lot not found', code: 'not_found', params: { entity: 'lot' } });
    if (!(pallets > 0 && pallets < lot.pallets)) return problem(422, { title: 'Invalid split', code: 'invalid_split', params: { min: '1', max: String(lot.pallets - 1) } });
    const ratio = pallets / lot.pallets;
    const newLot = { ...lot, id: `${lot.id}-s${db.plan.lots.length}`, pallets, weightKg: lot.weightKg ? String(Math.round(Number(lot.weightKg) * ratio)) : null, splitFrom: lot.pallets, tripId: null };
    lot.weightKg = lot.weightKg ? String(Number(lot.weightKg) - Number(newLot.weightKg)) : null;
    lot.splitFrom = lot.pallets;
    lot.pallets -= pallets;
    db.plan.lots.push(newLot);
    return ok(buildPlan(planDate()));
  }),

  http.post('/api/finance/settlements/:trip/costs', async ({ request }) => {
    await wait();
    const v = (await request.json()) as { description: string; amount: string; basis: 'estimate' | 'contracted' | 'actual' };
    if (!v.description.trim()) return problem(422, { title: 'Description required', code: 'line_description_required' });
    if (!(Number(v.amount) > 0)) return problem(422, { title: 'Invalid amount', code: 'invalid_amount', params: { amount: v.amount } });
    const s = db.settlement;
    const cost = { id: `c${s.costs.length + 1}`, description: v.description, source: v.basis, amount: eur(Number(v.amount).toFixed(2)), allocated: eur(Number(v.amount).toFixed(2)), directToOrder: false };
    const total = Number(s.totalAllocated.amount) + Number(v.amount);
    db.settlement = { ...s, costs: [...s.costs, cost], totalAllocated: eur(total.toFixed(2)), costBasis: { ...s.costBasis, money: eur(total.toFixed(2)) }, contribution: eur((Number(s.allocatedSales.money.amount) - total).toFixed(2)) };
    return ok(db.settlement);
  }),

  http.get('/api/orders/:number/documents', async ({ params }) => {
    await wait();
    return ok(db.documents[String(params.number)] ?? []);
  }),

  http.post('/api/documents/:id/:action', async ({ params, request }) => {
    await wait();
    const body = (await request.json()) as { reason: string | null };
    const all = Object.entries(db.documents).flatMap(([order, docs]) => docs.map((d) => ({ order, d })));
    const hit = all.find((x) => x.d.id === params.id);
    if (!hit) return problem(404, { title: 'Document not found', code: 'not_found', params: { entity: 'document' } });
    if (hit.d.status !== 'submitted') return problem(409, { title: 'Already reviewed', code: 'already_reviewed', params: { status: hit.d.status } });
    hit.d.status = params.action === 'accept' ? 'accepted' : 'rejected';
    hit.d.rejectionReason = params.action === 'accept' ? null : (body.reason ?? '');
    const order = db.orders[hit.order];
    if (order) {
      const docs = db.documents[hit.order]!;
      const accepted = docs.filter((d) => d.status === 'accepted');
      order.flow.documents.accepted = accepted.length;
      const missing = ['cmr', 'pod'].filter((k) => !accepted.some((d) => d.kind === k));
      order.flow.documents.state = missing.length ? 'problem' : 'done';
      order.flowMessages.documents = missing.length
        ? { code: 'documents_missing', params: { accepted: String(accepted.length), required: '2', kinds: missing.join(','), legs: String(order.legs.length) } }
        : { code: 'documents_complete', params: { accepted: String(accepted.length), required: '2' } };
      if (!missing.length) order.invoiceBlockers = order.invoiceBlockers.filter((b) => b.code !== 'missingPod');
    }
    return new HttpResponse(null, { status: 204 });
  }),

  http.get('/api/documents/:id/content', () => new HttpResponse('mock document', { headers: { 'Content-Type': 'text/plain' } })),

  http.post('/api/finance/invoices/:number/payments', async ({ params, request }) => {
    await wait();
    const v = (await request.json()) as { amount: string; receivedOn: string; reference: string };
    const inv = db.invoices[String(params.number)];
    if (!inv) return problem(404, { title: 'Invoice not found', code: 'not_found', params: { entity: 'invoice' } });
    if (!(Number(v.amount) > 0)) return problem(422, { title: 'Invalid amount', code: 'invalid_amount', params: { amount: v.amount } });
    inv.unallocatedPayments.push({ id: `U-0${480 + inv.unallocatedPayments.length}`, amount: eur(Number(v.amount).toFixed(2)), client: inv.client, date: `${v.receivedOn}T10:00:00Z` });
    return ok(inv);
  }),

  http.post('/api/orders', ({ request }) =>
    idempotent(request, async () => {
      await wait();
      const body = (await request.json().catch(() => ({}))) as { fromQuote?: string };
      if (body.fromQuote) {
        db.inquiry.createdOrder = 'N-2026-0184';
        return ok({ number: 'N-2026-0184' }, 201);
      }
      // blank draft (N shortcut)
      const number = `N-2026-0${db.nextOrder++}`;
      db.drafts[number] = {
        number,
        version: 1,
        status: 'draft',
        savedAt: new Date().toISOString(),
        quote: { number: '—', version: 0 },
        client: null,
        currency: 'EUR',
        clientReference: '',
        team: db.me.team,
        salesLocked: false,
        salesLines: [],
        salesTotal: eur('0.00'),
        shipments: [{ description: '', pallets: null, weightKg: null, ldm: null }],
        loading: { place: '', window: null },
        unloading: { place: '', window: null },
      };
      return ok({ number }, 201);
    }),
  ),

  http.get('/api/orders/:number/draft', async ({ params }) => {
    await wait();
    const d = db.drafts[String(params.number)];
    if (!d) return problem(404, { title: 'Draft not found', code: 'not_found', params: { entity: 'order' } });
    return ok(d);
  }),

  http.put('/api/orders/:number/draft', async ({ params, request }) => {
    await wait();
    const n = String(params.number);
    const cur = db.drafts[n];
    if (!cur) return problem(404, { title: 'Draft not found', code: 'not_found', params: { entity: 'order' } });
    const input = (await request.json()) as OrderDraftInput;
    // Dev aid: localStorage.setItem('tms-mock-conflict','1') makes the next save conflict.
    if (mockFlag('tms-mock-conflict')) db.drafts[n] = { ...cur, version: cur.version + 1, clientReference: '[REF]-B', savedAt: new Date().toISOString() };
    const d = db.drafts[n]!;
    if (input.version !== d.version)
      return problem(409, {
        title: 'Order was changed in the meantime',
        detail: 'A newer version of the draft was saved.',
        code: 'concurrency_conflict',
        params: { currentVersion: String(d.version) },
        currentVersion: d.version,
        changedBy: 'S. Jovanović',
      });
    const client = input.clientId !== undefined ? (input.clientId ? (PARTIES.find((p) => p.id === input.clientId) ?? null) : null) : d.client;
    const currency = input.currency ?? d.currency;
    const salesLines = !d.salesLocked && input.salesLines ? input.salesLines.map((l) => ({ kind: 'other' as const, description: l.description, amount: { amount: Number(l.amount).toFixed(2), currency } })) : d.salesLines;
    const total = salesLines.reduce((n, l) => n + Number(l.amount.amount), 0);
    db.drafts[n] = {
      ...d,
      clientReference: input.clientReference,
      team: input.team,
      shipments: input.shipments,
      loading: input.loading,
      unloading: input.unloading,
      client: client ? { id: client.id, name: client.name } : null,
      currency,
      salesLines,
      salesTotal: d.salesLocked ? d.salesTotal : eur(total.toFixed(2)),
      version: d.version + 1,
      savedAt: new Date().toISOString(),
    };
    return ok(db.drafts[n]);
  }),

  http.post('/api/orders/:number/handover', ({ params, request }) =>
    idempotent(request, async () => {
      await wait();
      const d = db.drafts[String(params.number)];
      if (!d) return problem(404, { title: 'Order not found', code: 'not_found', params: { entity: 'order' } });
      const missing = [
        !d.client || !d.salesLines.length ? 'client_and_sales' : null,
        !d.shipments[0]?.pallets ? 'cargo' : null,
        !d.loading.place || !d.unloading.place ? 'stops' : null,
        !d.loading.window ? 'pickup_window' : null,
        !d.unloading.window ? 'delivery_window' : null,
      ].filter(Boolean);
      if (missing.length) return problem(422, { title: 'Order is not ready for handover', code: 'order_not_ready', params: { missing: missing.join(',') } });
      return ok({ number: d.number });
    }),
  ),

  http.get('/api/parties', async ({ request }) => {
    await wait();
    const q = (new URL(request.url).searchParams.get('search') ?? '').toLowerCase();
    return ok(PARTIES.filter((p) => p.name.toLowerCase().includes(q)));
  }),

  http.get('/api/orders/:number/document-status', async ({ params }) => {
    await wait();
    const o = db.orders[String(params.number)];
    if (!o) return problem(404, { title: 'Order not found', code: 'not_found', params: { entity: 'order' } });
    const docs = db.documents[o.number] ?? [];
    return ok(
      o.legs.map((l) => {
        const of = (st: string) => docs.filter((d) => d.status === st && d.tripNumber === l.tripNumber).map((d) => d.kind);
        const accepted = of('accepted');
        const pending = of('submitted');
        const rejected = of('rejected');
        return { legId: l.id ?? `leg-${l.index}`, seq: l.index, lotCode: o.cargo.lot, delivered: l.status === 'done', accepted, pending, rejected, missing: ['cmr', 'pod'].filter((k) => !accepted.includes(k as never) && !pending.includes(k as never)) };
      }),
    );
  }),

  http.get('/api/orders/:number/process', async ({ params }) => {
    await wait();
    return ok(db.processes[String(params.number)] ?? { state: 'started', cancellationReason: null, steps: [{ code: 'order_handed_over', status: 'done', at: new Date().toISOString(), params: {} }] });
  }),

  http.post('/api/orders/:number/cancel', ({ params, request }) =>
    idempotent(request, async () => {
      await wait();
      const n = String(params.number);
      const o = db.orders[n];
      if (!o) return problem(404, { title: 'Order not found', code: 'not_found', params: { entity: 'order' } });
      if (o.status === 'closed') return problem(409, { title: 'Order is closed', code: 'order_closed', params: { order: n } });
      const { reason } = (await request.json()) as { reason: string };
      const prev = db.processes[n] ?? { state: 'started', cancellationReason: null, steps: [] };
      const inTransit = o.legs.filter((l) => l.status === 'inProgress').length;
      const now = new Date().toISOString();
      db.processes[n] = {
        state: 'cancelled',
        cancellationReason: reason || null,
        steps: [
          ...prev.steps,
          { code: 'cancel_requested', status: 'done', at: now, params: { ...(reason ? { reason } : {}), fromState: prev.state } },
          { code: 'transport_released', status: 'done', at: now, params: { removedLegs: String(o.legs.filter((l) => l.status === 'planned').length), legsInTransit: String(inTransit), deliveredLegs: String(o.legs.filter((l) => l.status === 'done').length), changedTrips: '0', releasedTrips: '0' } },
          { code: 'finance_compensated', status: 'done', at: now, params: { cancelledInvoices: '0', releasedPayments: '0', costsIncurred: '0.00', currency: 'EUR' } },
        ],
      };
      o.status = 'closed';
      o.history = [{ id: `h-cancel-${now}`, code: 'order_cancelled', params: { order: n, ...(reason ? { reason } : {}), removedLegs: '0', legsInTransit: String(inTransit) }, actorName: db.me.user.name, actorKind: 'user', at: now }, ...o.history];
      return ok(db.processes[n]);
    }),
  ),

  http.get('/api/orders/:number/revenue', async ({ params }) => {
    await wait();
    return ok(db.revenue[String(params.number)] ?? []);
  }),

  http.post('/api/orders/:number/revenue/compute', async ({ params, request }) => {
    await wait();
    const n = String(params.number);
    const o = db.orders[n];
    if (!o) return problem(404, { title: 'Order not found', code: 'not_found', params: { entity: 'order' } });
    const v = (await request.json()) as { rule: string; directAmount: string | null; apply: boolean };
    const total = Number(o.flow.billing.total.amount);
    const direct = Number(v.directAmount ?? 0);
    if (direct < 0 || direct > total) return problem(422, { title: 'Invalid direct amount', code: 'invalid_direct_amount', params: { currency: 'EUR', orderTotal: total.toFixed(2) } });
    const weights =
      v.rule === 'palletKm'
        ? o.legs.map((l) => (db.legDistances[l.id ?? ''] ?? l.distanceKm ?? 0) * o.cargo.pallets)
        : v.rule === 'proportionalToCost'
          ? o.legs.map((l) => (l.carrier.type === 'subcontracted' ? 720 : 200))
          : o.legs.map(() => 1);
    if (v.rule === 'palletKm' && weights.some((w) => !w)) return problem(422, { title: 'Distance missing', code: 'distance_missing', params: { trip: o.legs.find((_, i) => !weights[i])!.tripNumber } });
    const sum = weights.reduce((a, b) => a + b, 0);
    const rest = total - direct;
    const rows: RevenueAllocation[] = o.legs.map((l, i) => ({ tripId: l.tripNumber, tripNumber: l.tripNumber, amount: eur(((rest * weights[i]!) / sum).toFixed(2)) }));
    const diff = rest - rows.reduce((a, r) => a + Number(r.amount.amount), 0);
    if (rows.length) rows[rows.length - 1]!.amount = eur((Number(rows[rows.length - 1]!.amount.amount) + diff).toFixed(2));
    if (direct) rows.push({ tripId: null, tripNumber: null, amount: eur(direct.toFixed(2)) });
    if (v.apply) db.revenue[n] = rows;
    return ok(rows);
  }),

  http.put('/api/orders/:number/revenue', async ({ params, request }) => {
    await wait();
    const n = String(params.number);
    const o = db.orders[n];
    if (!o) return problem(404, { title: 'Order not found', code: 'not_found', params: { entity: 'order' } });
    const { allocations } = (await request.json()) as { allocations: { tripId: string | null; amount: string }[] };
    const sum = allocations.reduce((a, r) => a + Number(r.amount), 0);
    if (sum > Number(o.flow.billing.total.amount) + 0.001)
      return problem(422, { title: 'Allocation exceeds sales', code: 'allocation_exceeds_sales', params: { allocated: sum.toFixed(2), currency: 'EUR', orderTotal: o.flow.billing.total.amount } });
    db.revenue[n] = allocations.map((r) => ({ tripId: r.tripId, tripNumber: r.tripId, amount: eur(Number(r.amount).toFixed(2)) }));
    return ok(db.revenue[n]);
  }),

  http.put('/api/legs/:id', async ({ params, request }) => {
    await wait();
    const { distanceKm } = (await request.json()) as { distanceKm: number | null };
    if (distanceKm != null && !(distanceKm > 0)) return problem(422, { title: 'Invalid distance', code: 'invalid_distance' });
    db.legDistances[String(params.id)] = distanceKm;
    for (const o of Object.values(db.orders)) for (const l of o.legs) if (l.id === params.id) l.distanceKm = distanceKm;
    return new HttpResponse(null, { status: 204 });
  }),

  http.get('/api/finance/tax-rates', async () => {
    await wait();
    return ok(db.taxRates);
  }),

  http.post('/api/finance/tax-rates', async ({ request }) => {
    await wait();
    const r = (await request.json()) as TaxRate;
    if (!/^[a-z0-9_]+$/.test(r.code)) return problem(422, { title: 'Invalid code', code: 'invalid_tax_code', params: { code: r.code } });
    if (db.taxRates.some((x) => x.code === r.code)) return problem(409, { title: 'Exists', code: 'tax_rate_exists', params: { code: r.code } });
    if (r.kind === 'exempt' && !r.legalBasisCode) return problem(422, { title: 'Legal basis required', code: 'exemption_requires_legal_basis', params: { code: r.code } });
    db.taxRates.push({ ...r, version: 1 });
    return ok({ ...r, version: 1 }, 201);
  }),

  http.put('/api/finance/tax-rates/:code', async ({ params, request }) => {
    await wait();
    const r = (await request.json()) as TaxRate;
    const i = db.taxRates.findIndex((x) => x.code === params.code);
    if (i < 0) return problem(404, { title: 'Not found', code: 'tax_rate_not_found', params: { code: String(params.code) } });
    if (r.kind === 'exempt' && !r.legalBasisCode) return problem(422, { title: 'Legal basis required', code: 'exemption_requires_legal_basis', params: { code: r.code } });
    db.taxRates[i] = { ...r, version: db.taxRates[i]!.version + 1 };
    return ok(db.taxRates[i]);
  }),

  http.get('/api/finance/issuer-profile', async () => {
    await wait();
    return ok(db.issuer);
  }),

  http.put('/api/finance/issuer-profile', async ({ request }) => {
    await wait();
    db.issuer = (await request.json()) as typeof db.issuer;
    return ok(db.issuer);
  }),

  http.get('/api/invoices/:id/pdf', ({ params, request }) => {
    const lang = new URL(request.url).searchParams.get('language') ?? 'sr';
    const text = `Invoice ${String(params.id)} (${lang}) - mock PDF`;
    const pdf = `%PDF-1.4\n1 0 obj<</Type/Catalog/Pages 2 0 R>>endobj\n2 0 obj<</Type/Pages/Kids[3 0 R]/Count 1>>endobj\n3 0 obj<</Type/Page/Parent 2 0 R/MediaBox[0 0 595 842]/Contents 4 0 R/Resources<</Font<</F1 5 0 R>>>>>>endobj\n4 0 obj<</Length ${text.length + 30}>>stream\nBT /F1 18 Tf 72 760 Td (${text}) Tj ET\nendstream endobj\n5 0 obj<</Type/Font/Subtype/Type1/BaseFont/Helvetica>>endobj\ntrailer<</Root 1 0 R>>\n%%EOF`;
    return new HttpResponse(pdf, { headers: { 'Content-Type': 'application/pdf' } });
  }),

  http.get('/platform/tenants', async ({ request }) => {
    await wait();
    if (request.headers.get('X-Platform-Key') !== 'dev-platform-key') return problem(401, { title: 'Invalid platform key', code: 'platform_key_invalid' });
    return ok(db.tenants);
  }),

  http.post('/platform/tenants', async ({ request }) => {
    await wait();
    if (request.headers.get('X-Platform-Key') !== 'dev-platform-key') return problem(401, { title: 'Invalid platform key', code: 'platform_key_invalid' });
    const v = (await request.json()) as { key: string; name: string; hosts: string[] };
    if (!/^[a-z0-9_]{2,32}$/.test(v.key)) return problem(422, { title: 'Invalid key', code: 'invalid_tenant_key', params: { key: v.key } });
    if (!v.hosts.length) return problem(422, { title: 'Hosts required', code: 'hosts_required' });
    if (db.tenants.some((t) => t.key === v.key)) return problem(409, { title: 'Tenant exists', code: 'tenant_exists', params: { key: v.key } });
    const taken = v.hosts.find((h) => db.tenants.some((t) => t.hosts.includes(h)));
    if (taken) return problem(409, { title: 'Host taken', code: 'host_taken', params: { host: taken } });
    const t = { id: `t-${v.key}`, key: v.key, name: v.name, databaseName: `tms_${v.key.replace(/-/g, '_')}`, hosts: v.hosts };
    db.tenants.push(t);
    return ok(t, 201);
  }),

  http.get('/api/orders/:number', async ({ params }) => {
    await wait();
    const n = String(params.number);
    if (n === 'N-0000') return problem(500, { title: 'Internal Server Error', detail: 'Unexpected error while reading the order.', code: 'server_error' });
    const order = db.orders[n];
    if (!order) return problem(404, { title: 'Order not found', code: 'not_found' });
    return ok(order);
  }),

  // ---- dispatch
  http.get('/api/dispatch/plan', async ({ request }) => {
    await wait();
    const date = new URL(request.url).searchParams.get('date') ?? planDate();
    if (date !== planDate()) return ok({ date, updatedAt: new Date().toISOString(), dayStart: bg(date, '06:00'), dayEnd: bg(date, '20:00'), lots: [], trips: [], resources: [] });
    return ok(buildPlan(date));
  }),

  http.post('/api/dispatch/trips/:tripId/lots', async ({ params, request }) => {
    await wait();
    const { lotId } = (await request.json()) as { lotId: string };
    const trip = db.plan.trips.find((t) => t.id === params.tripId);
    const lot = db.plan.lots.find((l) => l.id === lotId);
    if (!trip || !lot) return problem(404, { title: 'Trip or lot not found', code: 'not_found' });
    if (trip.status !== 'draft') return problem(409, { title: 'A confirmed trip cannot change silently', code: 'trip_confirmed' });
    addLotToTrip(lot, trip);
    return ok(buildPlan(planDate()));
  }),

  http.post('/api/dispatch/trips', async ({ request }) => {
    await wait();
    const { lotId } = (await request.json()) as { lotId: string };
    const lot = db.plan.lots.find((l) => l.id === lotId);
    if (!lot) return problem(404, { title: 'Lot not found', code: 'not_found' });
    const number = nextTripNumber();
    const trip = {
      id: number,
      number,
      status: 'draft' as const,
      version: 1,
      vehicle: null,
      driver: null,
      carrier: null,
      capacityPallets: 13,
      route: [],
      pallets: 0,
      eta: null,
      window: null,
      driverAcknowledged: false,
      stops: [],
      problems: [],
    };
    db.plan.trips.push(trip);
    addLotToTrip(lot, trip);
    return ok(buildPlan(planDate()), 201);
  }),

  http.delete('/api/dispatch/trips/:tripId/lots/:lotId', async ({ params }) => {
    await wait();
    const lot = db.plan.lots.find((l) => l.id === params.lotId);
    if (!lot) return problem(404, { title: 'Lot not found', code: 'not_found' });
    removeLotFromTrips(lot.id);
    lot.tripId = null;
    return ok(buildPlan(planDate()));
  }),

  http.put('/api/dispatch/trips/:tripId/stops/order', async ({ params, request }) => {
    await wait();
    const { stopIds } = (await request.json()) as { stopIds: string[] };
    const trip = db.plan.trips.find((t) => t.id === params.tripId);
    if (!trip) return problem(404, { title: 'Trip not found', code: 'not_found' });
    const byId = new Map(trip.stops.map((s) => [s.id, s]));
    const reordered = stopIds.map((id) => byId.get(id)).filter((s): s is NonNullable<typeof s> => !!s);
    // a lot must be loaded before it is unloaded
    const loaded = new Set<string>();
    for (const s of reordered) {
      if (s.palletsDelta > 0) loaded.add(s.lotId);
      else if (!loaded.has(s.lotId)) return problem(422, { title: 'A lot cannot be unloaded before it is loaded', code: 'invalid_stop_order' });
    }
    trip.stops = reordered;
    return ok(buildPlan(planDate()));
  }),

  http.put('/api/dispatch/trips/:tripId/vehicle', async ({ params, request }) => {
    await wait();
    const { vehicleId } = (await request.json()) as { vehicleId: string };
    const trip = db.plan.trips.find((t) => t.id === params.tripId);
    const plates: Record<string, string> = { 'v-bg123': 'BG-123-AA', 'v-ns456': 'NS-456-BB', 'v-kg789': 'KG-789-CC' };
    if (!trip || !plates[vehicleId]) return problem(404, { title: 'Trip or vehicle not found', code: 'not_found' });
    trip.vehicle = { id: vehicleId, plate: plates[vehicleId]! };
    if (!trip.driver) trip.driver = { id: 'd-ilic', name: 'S. Ilić' };
    return ok(buildPlan(planDate()));
  }),

  http.post('/api/dispatch/trips/:tripId/confirm', ({ params, request }) =>
    idempotent(request, async () => {
      await delay(mockConfig.latency ? 700 : 0);
      buildPlan(planDate());
      const trip = db.plan.trips.find((t) => t.id === params.tripId);
      if (!trip) return problem(404, { title: 'Trip not found', code: 'not_found' });
      const { version } = (await request.json()) as { version: number };
      if (version !== trip.version)
        return problem(409, { title: 'Plan was changed in the meantime', code: 'concurrency_conflict', problems: [] as PlanProblem[] });
      if (trip.problems.length)
        return problem(409, {
          title: 'Plan not confirmed',
          detail: 'The server found problems on confirm. The draft is kept.',
          code: 'plan_conflict',
          params: { count: String(trip.problems.length) },
          problems: trip.problems,
        });
      trip.status = 'confirmed';
      trip.version += 1;
      const plan = buildPlan(planDate());
      return ok({ trip: plan.trips.find((t) => t.id === trip.id)!, version: trip.version });
    }),
  ),

  // ---- finance
  http.get('/api/finance/settlements/:trip', async ({ params }) => {
    await wait();
    if (params.trip !== db.settlement.tripNumber) return problem(404, { title: 'Settlement not found', code: 'not_found' });
    return ok(db.settlement);
  }),

  http.post('/api/finance/settlements/:trip/close', async ({ request }) => {
    await wait();
    const { version } = (await request.json()) as { version: number };
    if (version !== db.settlement.version) return problem(409, { title: 'Settlement was changed', code: 'concurrency_conflict' });
    db.settlement = { ...db.settlement, status: 'closed' };
    return ok(db.settlement);
  }),

  http.post('/api/finance/settlements/:trip/incoming-invoice', async ({ request }) => {
    await wait();
    const fd = await request.formData();
    const file = fd.get('file');
    const name = file && typeof file === 'object' && 'name' in file ? String(file.name) : (db.settlement.incomingInvoice?.fileName ?? 'invoice.pdf');
    const invoiceNumber = fd.get('invoiceNumber') ? String(fd.get('invoiceNumber')) : (db.settlement.incomingInvoice?.invoiceNumber ?? null);
    const amount = fd.get('amount') ? String(fd.get('amount')) : (db.settlement.incomingInvoice?.amount ?? null);
    const cost = db.settlement.costs.find((c) => c.id === (fd.get('costId') ? String(fd.get('costId')) : 'c1'));
    if (amount && cost && Number(amount) !== Number(cost.amount.amount) && !fd.get('reason'))
      return problem(422, { title: 'Reason required', code: 'reason_required', params: { invoiceAmount: Number(amount).toFixed(2), costAmount: cost.amount.amount } });
    const s = db.settlement;
    db.settlement = {
      ...s,
      incomingInvoice: { fileName: name, uploadedAt: new Date().toISOString(), invoiceNumber, amount },
      costBasis: { ...s.costBasis, sources: invoiceNumber && amount ? ['actual'] : s.costBasis.sources, incomingInvoicePending: !(invoiceNumber && amount) },
      costs: s.costs.map((c) => (c.id === 'c1' ? { ...c, source: 'actual' } : c)),
    };
    return ok(db.settlement);
  }),

  http.get('/api/finance/invoices/draft', async ({ request }) => {
    await wait();
    const order = new URL(request.url).searchParams.get('order');
    if (order !== db.invoiceDraft.orderNumber) return problem(404, { title: 'Invoice draft not found', code: 'not_found' });
    if (db.issuedFinal) return problem(409, { title: 'Order is already on a final invoice', code: 'already_invoiced', invoiceNumber: 'F-2026-0104' });
    return ok(db.invoiceDraft);
  }),

  http.post('/api/finance/invoices', ({ request }) =>
    idempotent(request, async () => {
      await delay(mockConfig.latency ? 600 : 0);
      db.issuedFinal = true;
      return ok(db.invoices['F-2026-0104']!, 201);
    }),
  ),

  http.get('/api/finance/invoices/:number', async ({ params }) => {
    await wait();
    const inv = db.invoices[String(params.number)];
    if (!inv) return problem(404, { title: 'Invoice not found', code: 'not_found' });
    return ok(inv);
  }),

  http.post('/api/finance/payments/:paymentId/allocations', ({ params, request }) =>
    idempotent(request, async () => {
      await wait();
      const { invoiceNumber, amount } = (await request.json()) as { invoiceNumber: string; amount: string };
      const inv = db.invoices[invoiceNumber];
      if (!inv) return problem(404, { title: 'Invoice not found', code: 'not_found' });
      const pay = inv.unallocatedPayments.find((p) => p.id === params.paymentId);
      if (!pay) return problem(409, { title: 'Payment already allocated', code: 'payment_allocated' });
      const amt = Number(amount);
      if (!(amt > 0) || amt > Number(pay.amount.amount)) return problem(422, { title: 'Amount exceeds the payment', code: 'validation', errors: { amount: ['exceedsPayment'] } });
      const applied = Math.min(amt, Number(inv.open.amount));
      const open = Number(inv.open.amount) - applied;
      const credit = Number(inv.clientCredit.amount) + (amt - applied);
      const next: Invoice = {
        ...inv,
        payments: [...inv.payments, { kind: 'payment', reference: pay.id, date: pay.date, applied: eur(applied.toFixed(2)), remaining: eur(open.toFixed(2)) }],
        received: eur((Number(inv.received.amount) + applied).toFixed(2)),
        open: eur(open.toFixed(2)),
        clientCredit: eur(credit.toFixed(2)),
        unallocatedPayments: inv.unallocatedPayments.filter((p) => p.id !== pay.id),
        orderClosed: open === 0,
      };
      db.invoices[invoiceNumber] = next;
      return ok(next);
    }),
  ),

  // ---- driver
  http.get('/api/driver/me', async () => {
    await wait();
    return ok(db.driverMe);
  }),

  http.get('/api/driver/trips', async () => {
    await wait();
    return ok(driverCards());
  }),

  http.get('/api/driver/trips/:id', async ({ params }) => {
    await wait();
    const t = db.driverTrips[String(params.id)];
    if (!t) return problem(404, { title: 'Trip not found', code: 'not_found' });
    return ok(t);
  }),

  http.post('/api/driver/trips/:id/acknowledge', ({ params, request }) =>
    idempotent(request, async () => {
      await wait();
      const t = db.driverTrips[String(params.id)];
      if (!t) return problem(404, { title: 'Trip not found', code: 'not_found' });
      const { version } = (await request.json()) as { version: number };
      if (version !== t.currentVersion) return problem(409, { title: 'Plan changed again', code: 'concurrency_conflict' });
      t.acknowledgedVersion = version;
      t.planChange = null;
      return ok(t);
    }),
  ),

  http.get('/api/driver/stops/:id', async ({ params }) => {
    await wait();
    const s = db.driverStops[String(params.id)];
    if (!s) return problem(404, { title: 'Stop not found', code: 'not_found' });
    return ok(s);
  }),

  http.post('/api/driver/stops/:id/events', ({ params, request }) =>
    idempotent(request, async () => {
      await delay(mockConfig.latency ? 600 : 0);
      if (mockFlag('tms-mock-fail-next')) return HttpResponse.error();
      const s = db.driverStops[String(params.id)];
      if (!s) return problem(404, { title: 'Stop not found', code: 'not_found' });
      const { type, occurredAt } = (await request.json()) as { type: StopEventType; occurredAt: string };
      if (type !== s.nextEvent) return problem(409, { title: 'Event already reported', code: 'event_out_of_order' });
      const done = s.kind === 'loading' ? 'loadingCompleted' : 'unloadingCompleted';
      const order: StopEventType[] = ['arrived', done, 'departed'];
      const next = order[order.indexOf(type) + 1] ?? null;
      const updated = { ...s, events: [...s.events, { type, at: occurredAt }], nextEvent: next };
      db.driverStops[s.id] = updated;
      const trip = db.driverTrips[s.tripId];
      if (trip && type === 'departed') {
        const idx = trip.stops.findIndex((x) => x.id === s.id);
        trip.stops = trip.stops.map((x, i) => (i === idx ? { ...x, status: 'done' } : i === idx + 1 ? { ...x, status: 'current' } : x));
        const nextStop = trip.stops[idx + 1];
        trip.stopIndex = Math.min(trip.stopCount, idx + 2);
        trip.nextStop = nextStop ? { id: nextStop.id, place: nextStop.place, kind: nextStop.kind, window: nextStop.window } : null;
        if (!nextStop) trip.status = 'completed';
      }
      return ok(updated);
    }),
  ),

  http.post('/api/driver/documents', ({ request }) =>
    idempotent(request, async () => {
      await delay(mockConfig.latency ? 1200 : 0);
      if (mockFlag('tms-mock-fail-next')) return HttpResponse.error();
      const fd = await request.formData();
      const stopId = String(fd.get('stopId'));
      const type = String(fd.get('type')) as 'CMR' | 'POD' | 'receipt' | 'damage';
      const s = db.driverStops[stopId];
      if (!s) return problem(404, { title: 'Stop not found', code: 'not_found' });
      s.documents = [...s.documents.filter((d) => d.type !== type), { type, status: 'received' }];
      const kind = ({ CMR: 'cmr', POD: 'pod', receipt: 'receipt', damage: 'damage' } as const)[type];
      (db.documents[s.cargo.orderNumber] ??= []).push({
        id: `d-${Date.now()}`,
        kind,
        status: 'submitted',
        fileName: String((fd.get('file') as File | null)?.name ?? 'document.jpg'),
        tripNumber: s.tripNumber,
        uploadedBy: db.driverMe.name,
        uploadedVia: 'driver',
        uploadedAt: new Date().toISOString(),
        rejectionReason: null,
        contentUrl: '',
        version: 1,
      });
      return ok({ id: `doc-${Date.now()}`, status: 'received', type }, 201);
    }),
  ),
  ...listHandlers,
  ...moduleHandlers,
];
