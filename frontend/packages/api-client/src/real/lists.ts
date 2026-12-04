/**
 * Real-backend adapters for the list screens and per-user features. Where the backend has not shipped
 * an endpoint yet (404 / 405), each adapter falls back: list enrichment fields become null, the
 * notifications feed is derived from the work overview, and saved views live in this browser.
 */
import { ApiError, isApiError, request } from '../http';
import { listOrders } from '../generated/endpoints/orders/orders';
import { listTrips } from '../generated/endpoints/trips/trips';
import type {
  Assignee,
  BulkOwnerResult,
  ListViewState,
  Msg,
  NewViewInput,
  NotificationItem,
  Notifications,
  OrderList,
  OrderListItem,
  OrderListQuery,
  Overview,
  SavedView,
  SavedViews,
  TargetType,
  TodayResults,
  TripList,
  TripListItem,
  TripListQuery,
  Urgency,
  ViewScreen,
} from '../types';
import { toMsg } from './adapters';

const missing = (e: unknown) => isApiError(e) && (e.status === 404 || e.status === 405 || e.status === 501);
type Raw = Record<string, unknown>;
const msgOrNull = (m: unknown): Msg | null => (m && typeof m === 'object' && 'code' in (m as Raw) ? toMsg(m as Msg) : null);
const str = (v: unknown): string | null => (typeof v === 'string' && v ? v : null);

// ---------------------------------------------------------------- orders
export async function fetchOrderList(q: OrderListQuery): Promise<OrderList> {
  const { ownerId, ...rest } = q;
  const res = await listOrders({ ...rest, ownerUserId: ownerId, hasProblem: q.hasProblem || undefined, pageSize: 200 });
  const raw = res.data as unknown as Raw[];
  const enriched = raw.length > 0 && 'toCashState' in raw[0]!;
  const items = raw.map((o): OrderListItem => {
    const route = String(o.route ?? '')
      .split(/\s*(?:→|->)\s*/)
      .filter(Boolean);
    const docs = o.documents as { done: number; total: number } | undefined;
    return {
      id: String(o.id),
      number: String(o.number),
      status: o.status as OrderListItem['status'],
      client: { id: String(o.clientId), name: String(o.clientName ?? '') },
      route,
      originCountry: str(o.originCountry),
      destinationCountry: str(o.destinationCountry),
      distanceKm: typeof o.distanceKm === 'number' ? o.distanceKm : null,
      loadingFrom: str(o.pickupFrom),
      unloadingTo: str(o.deliveryTo),
      toCashState: (o.toCashState as OrderListItem['toCashState']) ?? null,
      tripNumbers: (o.tripNumbers as string[] | undefined) ?? [],
      documents: docs ?? null,
      problem: msgOrNull(o.problem),
      problemUrgency: (o.problemUrgency as Urgency | undefined) ?? null,
      owner: o.ownerUserId ? { id: String(o.ownerUserId), name: String(o.ownerName ?? '') } : null,
      team: str(o.team),
      transportMode: (o.transportMode as OrderListItem['transportMode']) ?? null,
      realization: (o.realization as OrderListItem['realization']) ?? null,
      invoicing: (o.invoicing as OrderListItem['invoicing']) ?? null,
      payment: (o.payment as OrderListItem['payment']) ?? null,
      pallets: Number(o.pallets ?? 0),
      massKg: typeof o.massKg === 'number' ? o.massKg : null,
      sales: o.salesTotal as OrderListItem['sales'],
      createdAt: String(o.createdAt),
      version: Number(o.version ?? 0),
    };
  });
  // Older backends ignore the new filters: apply what we can on the client so the list stays honest.
  const filtered = enriched ? items : items.filter((o) => (!q.clientId || o.client.id === q.clientId) && (!q.from || (o.loadingFrom ?? '') >= q.from));
  return { items: filtered, enriched };
}

// ---------------------------------------------------------------- trips
export async function fetchTripList(q: TripListQuery): Promise<TripList> {
  const res = await listTrips(q);
  const raw = res.data as unknown as Raw[];
  const enriched = raw.length > 0 && 'orderNumbers' in raw[0]!;
  const items = raw
    .map(
      (t): TripListItem => ({
        id: String(t.id),
        number: String(t.number),
        planDate: String(t.planDate),
        carrierType: t.carrierType as TripListItem['carrierType'],
        vehicle: str(t.vehicleLabel),
        trailer: str(t.trailerLabel),
        driver: str(t.driverName),
        subcontractor: str(t.subcontractorName),
        planState: t.planState as TripListItem['planState'],
        executionState: t.executionState as TripListItem['executionState'],
        route: String(t.route ?? ''),
        stopsCount: Number(t.stopsCount ?? 0),
        maxPallets: Number(t.maxPallets ?? 0),
        capacityPallets: typeof t.capacityPallets === 'number' ? t.capacityPallets : null,
        plannedStart: str(t.plannedStart),
        plannedEnd: str(t.plannedEnd),
        eta: str(t.eta),
        driverMustAcknowledge: Boolean(t.driverMustAcknowledge),
        conflictCodes: (t.conflictCodes as string[] | undefined) ?? [],
        orderNumbers: (t.orderNumbers as string[] | undefined) ?? [],
        problem: msgOrNull(t.problem) ?? (Array.isArray(t.conflictCodes) && t.conflictCodes.length ? { code: 'trip_plan_conflict', params: { trip: String(t.number) } } : null),
        problemUrgency: (t.problemUrgency as Urgency | undefined) ?? (Array.isArray(t.conflictCodes) && t.conflictCodes.length ? 'urgent' : null),
        now: msgOrNull(t.now),
        next: msgOrNull(t.next),
      }),
    )
    .filter((t) => !q.carrierType || t.carrierType === q.carrierType);
  return { items, enriched };
}

// ---------------------------------------------------------------- Today
/** Results need finance.read: a 403 hides them like a missing endpoint (the KPI strip falls back to workflow counters). */
const unavailable = (e: unknown) => missing(e) || (isApiError(e) && e.status === 403);
export async function fetchTodayResults(today: string): Promise<TodayResults> {
  const end = new Date(`${today}T12:00:00Z`);
  const start = new Date(end.getTime() - 27 * 86_400_000);
  const iso = (d: Date) => d.toISOString().slice(0, 10);
  try {
    const weeks = await request<TodayResults['weeks']>('/api/reporting/weekly-results', { query: { from: iso(start), to: today } });
    const month = await request<TodayResults['month']>('/api/reporting/month-summary', { query: { month: today.slice(0, 7) } }).catch((e) => {
      if (unavailable(e)) return null;
      throw e;
    });
    return { weeks, month };
  } catch (e) {
    if (unavailable(e)) return { weeks: null, month: null };
    throw e;
  }
}

// ---------------------------------------------------------------- notifications
const READ_KEY = 'tms-notifications-read';
const readIds = (): Set<string> => {
  try {
    return new Set(JSON.parse(localStorage.getItem(READ_KEY) ?? '[]') as string[]);
  } catch {
    return new Set();
  }
};
const saveRead = (ids: Set<string>) => {
  try {
    localStorage.setItem(READ_KEY, JSON.stringify([...ids].slice(-500)));
  } catch {
    /* storage unavailable: read state lasts for this page only */
  }
};

/** Derived feed: the open work items, newest urgency first; read state is per browser. */
function derive(overview: Overview): Notifications {
  const read = readIds();
  const items = overview.exceptions.map(
    (x): NotificationItem => ({
      id: `w-${x.id}`,
      message: x.message,
      category: x.category,
      urgency: x.urgency,
      at: overview.generatedAt,
      read: read.has(`w-${x.id}`),
      target: x.action.targetNumber ? { type: x.action.targetType, number: x.action.targetNumber } : null,
    }),
  );
  return { unread: items.filter((i) => !i.read).length, items, source: 'derived' };
}

export async function fetchNotifications(overview: () => Promise<Overview>): Promise<Notifications> {
  try {
    type RawItem = Omit<NotificationItem, 'target'> & { target: { type: TargetType; id: string | null; number: string | null } | null };
    const r = await request<{ unread: number; items: RawItem[] }>('/api/me/notifications', { query: { limit: 50 } });
    return {
      unread: r.unread,
      items: r.items.map((n) => ({ ...n, message: toMsg(n.message), target: n.target?.number ? { type: n.target.type, number: n.target.number } : null })),
      source: 'server',
    };
  } catch (e) {
    if (missing(e)) return derive(await overview());
    throw e;
  }
}

export async function markNotificationsRead(source: Notifications['source'], ids: string[] | 'all', all: string[]): Promise<void> {
  if (source === 'derived') {
    const read = readIds();
    for (const id of ids === 'all' ? all : ids) read.add(id);
    saveRead(read);
    return;
  }
  if (ids === 'all') await request('/api/me/notifications/read-all', { method: 'POST' });
  else await Promise.all(ids.map((id) => request(`/api/me/notifications/${encodeURIComponent(id)}/read`, { method: 'POST' })));
}

// ---------------------------------------------------------------- saved views
const VIEWS_KEY = (screen: ViewScreen) => `tms-views-${screen}`;
const localViews = (screen: ViewScreen): SavedView[] => {
  try {
    return JSON.parse(localStorage.getItem(VIEWS_KEY(screen)) ?? '[]') as SavedView[];
  } catch {
    return [];
  }
};
const saveLocalViews = (screen: ViewScreen, views: SavedView[]) => {
  try {
    localStorage.setItem(VIEWS_KEY(screen), JSON.stringify(views));
  } catch {
    /* ignore */
  }
};

let viewsOnServer: boolean | null = null;

export async function fetchViews(screen: ViewScreen, meId: string): Promise<SavedViews> {
  try {
    const items = await request<(SavedView & { ownerUserId?: string; ownerName?: string })[]>('/api/me/views', { query: { screen } });
    viewsOnServer = true;
    return {
      items: items.map((v) => {
        const owner = v.owner ?? (v.ownerUserId ? { id: v.ownerUserId, name: v.ownerName ?? '' } : null);
        return { ...v, owner, mine: v.mine ?? owner?.id === meId, state: v.state ?? ({} as ListViewState) };
      }),
      source: 'server',
    };
  } catch (e) {
    if (!missing(e)) throw e;
    viewsOnServer = false;
    return { items: localViews(screen), source: 'local' };
  }
}

export async function createView(input: NewViewInput, me: { id: string; name: string }): Promise<SavedView> {
  if (viewsOnServer !== false) {
    try {
      return await request<SavedView>('/api/me/views', { method: 'POST', body: input });
    } catch (e) {
      if (!missing(e)) throw e;
      viewsOnServer = false;
    }
  }
  const views = localViews(input.screen);
  if (views.some((v) => v.name.toLowerCase() === input.name.trim().toLowerCase()))
    throw new ApiError(409, { title: 'Name taken', code: 'view_name_taken', params: { name: input.name.trim() } }, null);
  const view: SavedView = { id: `local-${Date.now().toString(36)}`, screen: input.screen, name: input.name.trim(), shared: false, owner: me, mine: true, state: input.state, updatedAt: new Date().toISOString() };
  saveLocalViews(input.screen, [...views, view]);
  return view;
}

export async function updateView(screen: ViewScreen, id: string, patch: { name: string; shared: boolean; state: ListViewState; version?: number }): Promise<void> {
  if (id.startsWith('local-')) {
    saveLocalViews(
      screen,
      localViews(screen).map((v) => (v.id === id ? { ...v, ...patch, shared: false, updatedAt: new Date().toISOString() } : v)),
    );
    return;
  }
  await request(`/api/me/views/${encodeURIComponent(id)}`, { method: 'PUT', body: patch });
}

export async function deleteView(screen: ViewScreen, id: string): Promise<void> {
  if (id.startsWith('local-')) {
    saveLocalViews(
      screen,
      localViews(screen).filter((v) => v.id !== id),
    );
    return;
  }
  await request(`/api/me/views/${encodeURIComponent(id)}`, { method: 'DELETE' });
}

// ---------------------------------------------------------------- owners
export async function fetchAssignees(): Promise<Assignee[]> {
  try {
    const users = await request<{ id: string; displayName?: string; name?: string; team?: string | null }[]>('/api/users/assignable');
    return users.map((u) => ({ id: u.id, name: u.displayName ?? u.name ?? u.id }));
  } catch (e) {
    if (!missing(e) && !(isApiError(e) && e.status === 403)) throw e;
    try {
      const users = await request<{ id: string; name?: string; displayName?: string; fullName?: string; isActive?: boolean }[]>('/api/users');
      return users.filter((u) => u.isActive !== false).map((u) => ({ id: u.id, name: u.name ?? u.displayName ?? u.fullName ?? u.id }));
    } catch {
      return [];
    }
  }
}

export async function bulkChangeOwner(orderIds: string[], ownerUserId: string): Promise<BulkOwnerResult> {
  try {
    return await request<BulkOwnerResult>('/api/orders/bulk/owner', { method: 'POST', body: { orderIds, ownerUserId } });
  } catch (e) {
    if (missing(e)) throw new ApiError(501, { title: 'Not available', code: 'feature_not_available', params: {} }, null);
    throw e;
  }
}
