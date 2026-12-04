/** Mock routes for the Orders / Trips lists, Today results, notifications, saved views and UI preferences. */
import { delay, http, HttpResponse, type JsonBodyType } from 'msw';
import type { ListViewState, NewViewInput, NotificationItem, OrderListItem, SavedView, TripListItem } from '../types';
import { db, eur } from './db';
import { assignees, mockNotifications, mockOrders, mockTrips, mockViews, mockWeeks } from './lists';
import { mockConfig } from './config';

interface MockListState {
  orders: OrderListItem[];
  trips: TripListItem[];
  notifications: NotificationItem[];
  views: SavedView[];
  prefs: Record<string, unknown>;
  nextView: number;
}

let state: (MockListState & { owner: unknown }) | null = null;
/** List state lives next to `db` and resets with it (resetDb creates a new db object). */
function L(): MockListState {
  if (!state || state.owner !== db) {
    state = { owner: db, orders: mockOrders(), trips: mockTrips(), notifications: mockNotifications(), views: mockViews(), prefs: {}, nextView: 1 };
  }
  return state;
}

const wait = () => (mockConfig.latency ? delay(mockConfig.latency) : Promise.resolve());
const ok = (body: JsonBodyType, status = 200) => HttpResponse.json(body, { status });
const problem = (status: number, code: string, title: string, params: Record<string, string> = {}) =>
  HttpResponse.json({ type: `https://tms.example/problems/${code}`, status, title, code, params, requestId: `req_${Date.now().toString(36)}` } as JsonBodyType, {
    status,
    headers: { 'Content-Type': 'application/problem+json' },
  });

const norm = (s: string) => s.toLowerCase().normalize('NFD').replace(/[̀-ͯ]/g, '');
const day = (iso: string | null) => (iso ? new Date(iso).toLocaleDateString('en-CA', { timeZone: 'Europe/Belgrade' }) : null);

function filterOrders(items: OrderListItem[], p: URLSearchParams): OrderListItem[] {
  const q = norm(p.get('search') ?? '');
  const eq = (key: string, get: (o: OrderListItem) => string | null | undefined) => {
    const v = p.get(key);
    return (o: OrderListItem) => !v || get(o) === v;
  };
  const dateField = p.get('dateField') ?? 'loading';
  const from = p.get('from');
  const to = p.get('to');
  const pick = (o: OrderListItem) => (dateField === 'unloading' ? o.unloadingTo : dateField === 'created' ? o.createdAt : o.loadingFrom);
  return items
    .filter(eq('status', (o) => o.status))
    .filter(eq('clientId', (o) => o.client.id))
    .filter(eq('ownerId', (o) => o.owner?.id))
    .filter(eq('transportMode', (o) => o.transportMode))
    .filter(eq('realization', (o) => o.realization))
    .filter(eq('invoicing', (o) => o.invoicing))
    .filter(eq('payment', (o) => o.payment))
    .filter((o) => (p.get('hasProblem') === 'true' ? !!o.problem : true))
    .filter((o) => {
      const d = day(pick(o));
      return (!from || (d !== null && d >= from)) && (!to || (d !== null && d <= to));
    })
    .filter((o) => !q || norm([o.number, o.client.name, ...o.route, ...o.tripNumbers, o.owner?.name ?? ''].join(' ')).includes(q));
}

function filterTrips(items: TripListItem[], p: URLSearchParams): TripListItem[] {
  const date = p.get('date');
  const from = p.get('from');
  const to = p.get('to');
  const carrier = p.get('carrierType');
  return items.filter(
    (t) => (!date || t.planDate === date) && (!from || t.planDate >= from) && (!to || t.planDate <= to) && (!carrier || t.carrierType === carrier),
  );
}

export const listHandlers = [
  http.get('/api/workspace/orders', async ({ request }) => {
    await wait();
    return ok({ items: filterOrders(L().orders, new URL(request.url).searchParams), enriched: true });
  }),
  http.get('/api/workspace/trips', async ({ request }) => {
    await wait();
    return ok({ items: filterTrips(L().trips, new URL(request.url).searchParams), enriched: true });
  }),
  http.get('/api/workspace/today-results', async () => {
    await wait();
    return ok({
      weeks: mockWeeks,
      month: {
        revenue: eur('10680.00'),
        expectedResult: eur('3230.00'),
        marginPercent: 30,
        closedSettlements: 4,
        openReceivables: eur('2140.00'),
        overdueReceivables: eur('1240.00'),
        openInvoices: 3,
      },
    });
  }),
  http.get('/api/users/assignable', async () => {
    await wait();
    return ok(assignees);
  }),
  http.post('/api/orders/bulk/owner', async ({ request }) => {
    await wait();
    const body = (await request.json()) as { orderIds: string[]; ownerUserId: string };
    const owner = assignees.find((a) => a.id === body.ownerUserId);
    if (!owner) return problem(422, 'validation_failed', 'Unknown user', { field: 'ownerUserId' });
    const failed: { orderId: string; code: string; params: Record<string, string> }[] = [];
    let updated = 0;
    for (const id of body.orderIds) {
      const o = L().orders.find((x) => x.id === id);
      if (!o) failed.push({ orderId: id, code: 'not_found', params: {} });
      else if (o.status === 'cancelled') failed.push({ orderId: id, code: 'order_cancelled', params: { order: o.number } });
      else {
        o.owner = owner;
        updated++;
      }
    }
    return ok({ updated, failed });
  }),

  // ---- notifications
  http.get('/api/me/notifications', async () => {
    await wait();
    const items = L().notifications;
    return ok({ unread: items.filter((n) => !n.read).length, items });
  }),
  http.post('/api/me/notifications/read-all', async () => {
    for (const n of L().notifications) n.read = true;
    return new HttpResponse(null, { status: 204 });
  }),
  http.post('/api/me/notifications/:id/read', async ({ params }) => {
    const n = L().notifications.find((x) => x.id === params.id);
    if (!n) return problem(404, 'not_found', 'Notification not found');
    n.read = true;
    return new HttpResponse(null, { status: 204 });
  }),

  // ---- saved views
  http.get('/api/me/views', async ({ request }) => {
    await wait();
    const screen = new URL(request.url).searchParams.get('screen');
    return ok(L().views.filter((v) => !screen || v.screen === screen));
  }),
  http.post('/api/me/views', async ({ request }) => {
    await wait();
    const body = (await request.json()) as NewViewInput;
    if (!body.name?.trim()) return problem(422, 'validation_failed', 'Name required', { field: 'name' });
    if (L().views.some((v) => v.mine && v.screen === body.screen && v.name.toLowerCase() === body.name.trim().toLowerCase()))
      return problem(409, 'view_name_taken', 'Name taken', { name: body.name.trim() });
    const view: SavedView = {
      id: `v-${L().nextView++}`,
      screen: body.screen,
      name: body.name.trim(),
      shared: body.shared,
      owner: { id: db.me.user.id, name: db.me.user.name },
      mine: true,
      state: body.state as ListViewState,
      updatedAt: new Date().toISOString(),
    };
    L().views.push(view);
    return ok(view, 201);
  }),
  http.put('/api/me/views/:id', async ({ params, request }) => {
    const v = L().views.find((x) => x.id === params.id);
    if (!v) return problem(404, 'not_found', 'View not found');
    if (!v.mine) return problem(403, 'forbidden', 'Not your view');
    Object.assign(v, (await request.json()) as Partial<SavedView>, { updatedAt: new Date().toISOString() });
    return ok(v);
  }),
  http.delete('/api/me/views/:id', async ({ params }) => {
    const v = L().views.find((x) => x.id === params.id);
    if (!v) return problem(404, 'not_found', 'View not found');
    if (!v.mine) return problem(403, 'forbidden', 'Not your view');
    L().views = L().views.filter((x) => x.id !== params.id);
    return new HttpResponse(null, { status: 204 });
  }),

  // ---- per-user UI preferences
  http.get('/api/me/preferences/:key', async ({ params }) => {
    const value = L().prefs[String(params.key)];
    return value === undefined ? problem(404, 'not_found', 'Preference not set') : ok({ key: params.key, value } as JsonBodyType);
  }),
  http.put('/api/me/preferences/:key', async ({ params, request }) => {
    const body = (await request.json()) as { value: unknown };
    L().prefs[String(params.key)] = body.value;
    return ok({ key: params.key, value: body.value } as JsonBodyType);
  }),
];
