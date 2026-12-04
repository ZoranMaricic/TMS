/**
 * Adapters from the real backend contract (orval-generated, backend/openapi.json) to the view
 * models the screens use (src/types.ts). Used when VITE_API_MOCKS=false.
 *
 * This file: auth (antiforgery, login, me), work overview + my orders, and the driver PWA.
 * The other office screens are in ./office.ts. See frontend/README.md → "Real API status".
 */
import { getAntiforgeryToken, getMe, login as loginEndpoint } from '../generated/endpoints/auth/auth';
import { acknowledgeMyTripPlan, getMyTrip, listMyTrips, recordMyStopEvent, uploadMyTripDocument } from '../generated/endpoints/driver/driver';
import { getWorkOverview, listMyActiveOrders } from '../generated/endpoints/reporting/reporting';
import type { DriverStopDto, DriverTripCardDto, DriverTripDetailDto, FlowState as ApiFlowState, MeResponse, OrderFlowDto, WorkItemDto, WorkOverviewDto } from '../generated/model';
import type {
  DocumentType,
  DocumentUploadResult,
  DriverMe,
  DriverStop,
  DriverTrip,
  DriverTripCard,
  DriverTrips,
  ExceptionItem,
  FlowState,
  Me,
  Msg,
  OrderSummary,
  Overview,
  Permission,
  StopEventType,
  StopKind,
} from '../types';

import { request } from '../http';

const idem = (key: string) => ({ headers: { 'Idempotency-Key': key } });

// ---------------------------------------------------------------- auth
export async function ensureAntiforgery() {
  await getAntiforgeryToken();
}
export async function login(email: string, password: string) {
  await loginEndpoint({ email, password });
  await ensureAntiforgery(); // token rotates after login
}
/** Device-local state that belongs to the signed-in person; removed on sign-out. */
const PER_USER_KEYS = { local: ['tms-notifications-read'], session: ['tms-platform-key'] };
/** POST /api/auth/logout (antiforgery header added by `request`), then forget per-user browser state. */
export async function logout() {
  await request<void>('/api/auth/logout', { method: 'POST' });
  try {
    PER_USER_KEYS.local.forEach((k) => localStorage.removeItem(k));
    PER_USER_KEYS.session.forEach((k) => sessionStorage.removeItem(k));
  } catch {
    /* storage unavailable: nothing to forget */
  }
  await ensureAntiforgery().catch(() => undefined); // fresh token for the next sign-in
}

const roles = ['dispatcher', 'sales', 'accountant', 'fleet', 'manager'] as const;
const roleOf = (code: string | undefined): Me['user']['role'] => (roles as readonly string[]).includes(code ?? '') ? (code as Me['user']['role']) : 'dispatcher';

export function toMe(m: MeResponse, host: string): Me {
  const perms = new Set(m.permissions);
  const derived: Permission[] = [];
  if (perms.has('office')) derived.push('sales.read', 'dispatch.read');
  if (perms.has('sales.write') || perms.has('orders.write')) derived.push('sales.write');
  if (perms.has('orders.assign')) derived.push('orders.assign');
  if (perms.has('dispatch.write')) derived.push('dispatch.write');
  if (perms.has('finance.read')) derived.push('finance.read');
  if (perms.has('finance.write')) derived.push('finance.write');
  if (perms.has('fleet.write')) derived.push('fleet.read');
  for (const p of ['partners.manage', 'users.manage'] as const) if (perms.has(p)) derived.push(p);
  return {
    user: { id: m.id, name: m.displayName, role: roleOf(m.roles[0]?.code) },
    tenant: { name: m.tenant.name, host },
    team: m.team ?? '',
    permissions: derived,
  };
}

export async function fetchMe(): Promise<Me> {
  return toMe((await getMe()).data as MeResponse, location.host);
}

export async function fetchDriverMe(): Promise<DriverMe> {
  const m = (await getMe()).data as MeResponse;
  return { name: m.displayName, company: m.tenant.name, dispatcherPhone: '' };
}

// ---------------------------------------------------------------- overview
const flow = (s: ApiFlowState): FlowState => (s === 'inProgress' ? 'progress' : s);

export function toOrderSummary(o: OrderFlowDto): OrderSummary {
  return {
    number: o.number,
    route: o.route.split(/\s*→\s*/),
    flow: { plan: flow(o.plan.state), execution: flow(o.execution.state), documents: flow(o.documents.state), billing: flow(o.billing.state) },
    messages: { plan: toMsg(o.plan.message), execution: toMsg(o.execution.message), documents: toMsg(o.documents.message), billing: toMsg(o.billing.message) },
    summary: toMsg(o.summary),
  };
}

export const toMsg = (m: { code: string; params?: Record<string, string> | null } | null | undefined): Msg => ({ code: m?.code ?? 'unknown', params: { ...(m?.params ?? {}) } });

function toException(i: WorkItemDto): ExceptionItem {
  return {
    id: i.id,
    urgency: i.urgency,
    category: i.category,
    message: toMsg(i.message),
    due: i.due ? toMsg(i.due) : null,
    action: { kind: i.action.kind as ExceptionItem['action']['kind'], targetType: i.action.targetType as ExceptionItem['action']['targetType'], targetNumber: i.action.targetNumber },
  };
}

export async function fetchOverview(): Promise<Overview> {
  const [ov, orders, me] = await Promise.all([getWorkOverview(), listMyActiveOrders({ scope: 'team' }), getMe()]);
  const w = ov.data as WorkOverviewDto;
  const c = w.counters;
  return {
    generatedAt: w.generatedAt,
    team: ((me.data as MeResponse).team ?? '') as string,
    kpis: {
      unplannedLots: { count: c.unplannedLots, loadingTomorrow: c.unplannedLoadingTomorrow },
      planConflicts: { count: c.planConflicts },
      missingDocuments: { orders: c.ordersMissingDocuments },
      overdueInvoices: { count: c.overdueInvoices, open: c.overdueAmount },
    },
    exceptions: w.items.map(toException),
    myOrders: (orders.data as OrderFlowDto[]).map(toOrderSummary),
  };
}

// ---------------------------------------------------------------- driver
const kindOf = (k: string): StopKind => (k === 'unloading' || k === 'transshipment' || k === 'other' ? k : 'loading');

export function toTripCard(c: DriverTripCardDto): DriverTripCard {
  const ack = c.acknowledgedVersion ?? 0;
  return {
    id: c.tripId,
    number: c.number,
    vehicle: c.vehicleLabel ?? '—',
    startAt: c.nextStop?.windowFrom ?? `${c.planDate}T06:00:00Z`,
    status: c.stage === 'completed' ? 'completed' : c.stage === 'inExecution' || c.stage === 'acknowledged' ? 'inProgress' : 'planned',
    stopIndex: c.stopIndex,
    stopCount: c.stopsCount,
    nextStop: c.nextStop
      ? { id: c.nextStop.stopId, place: c.nextStop.city, kind: kindOf(c.nextStop.kind), window: { from: c.nextStop.windowFrom ?? '', to: c.nextStop.windowTo ?? '' } }
      : null,
    palletsOnBoard: c.palletsOnBoard,
    currentVersion: c.planVersion,
    acknowledgedVersion: ack,
    planChange: c.planChanged ? { version: c.planVersion, reason: 'carrierReplaced', note: c.changeReason ?? undefined } : null,
    route: c.route.split(/\s*→\s*/),
    documentsSent: 0,
  };
}

function stopStatus(s: DriverStopDto): 'done' | 'current' | 'pending' {
  return s.departedAt ? 'done' : s.isCurrent ? 'current' : 'pending';
}

export function toTrip(d: DriverTripDetailDto): DriverTrip {
  const current = d.stops.find((s) => s.isCurrent) ?? d.stops.find((s) => !s.departedAt);
  return {
    ...toTripCard({
      tripId: d.tripId,
      number: d.number,
      planDate: d.planDate,
      vehicleLabel: d.vehicleLabel,
      stage: d.stage,
      nextStop: current ? { stopId: current.stopId, seq: current.seq, kind: current.kind, city: current.location.city, name: current.location.name, windowFrom: current.windowFrom, windowTo: current.windowTo } : null,
      stopIndex: current?.seq ?? d.stops.length,
      stopsCount: d.stops.length,
      palletsOnBoard: 0,
      planChanged: d.planChanged,
      planVersion: d.planVersion,
      acknowledgedVersion: d.acknowledgedVersion,
      changeReason: d.changeReason,
      route: [...new Set(d.stops.map((s) => s.location.city))].join(' → '),
      completedAt: null,
    }),
    stops: d.stops.map((s) => ({
      id: s.stopId,
      seq: s.seq,
      kind: kindOf(s.kind),
      place: s.location.city,
      window: { from: s.windowFrom ?? s.plannedArrival ?? '', to: s.windowTo ?? s.plannedArrival ?? '' },
      status: stopStatus(s),
    })),
  };
}

const apiEvent: Record<StopEventType, 'arrived' | 'workDone' | 'departed'> = { arrived: 'arrived', loadingCompleted: 'workDone', unloadingCompleted: 'workDone', departed: 'departed' };

export function toStop(trip: DriverTripDetailDto, s: DriverStopDto): DriverStop {
  const kind = kindOf(s.kind);
  const done: StopEventType = kind === 'loading' ? 'loadingCompleted' : 'unloadingCompleted';
  const next: StopEventType | null = s.nextEvent === 'arrived' ? 'arrived' : s.nextEvent === 'workDone' ? done : s.nextEvent === 'departed' ? 'departed' : null;
  const goods = s.goods[0];
  return {
    id: s.stopId,
    tripId: trip.tripId,
    tripNumber: trip.number,
    seq: s.seq,
    count: trip.stops.length,
    kind,
    secondaryKind: null,
    place: s.location.city,
    address: [s.location.city, s.location.address ?? s.location.name].filter(Boolean).join(', '),
    window: { from: s.windowFrom ?? s.plannedArrival ?? '', to: s.windowTo ?? s.plannedArrival ?? '' },
    contact: { name: s.contactName ?? '—', phone: s.contactPhone ?? '', ramp: '—' },
    navigationUrl: `https://www.google.com/maps/search/?api=1&query=${encodeURIComponent([s.location.address, s.location.city].filter(Boolean).join(', '))}`,
    cargo: {
      pallets: s.goods.reduce((n, g) => n + (g.pallets ?? 0), 0),
      weightKg: s.goods.every((g) => g.massKg != null) ? String(s.goods.reduce((n, g) => n + (g.massKg ?? 0), 0)) : null,
      orderNumber: goods?.orderNumber ?? '—',
      handoverTrip: goods?.handOverToTrip ?? null,
    },
    instructions: s.instructions ?? '',
    events: [
      ...(s.arrivedAt ? [{ type: 'arrived' as const, at: s.arrivedAt }] : []),
      ...(s.workDoneAt ? [{ type: done, at: s.workDoneAt }] : []),
      ...(s.departedAt ? [{ type: 'departed' as const, at: s.departedAt }] : []),
    ],
    nextEvent: next,
    documents: [],
  };
}

export async function fetchDriverTrips(): Promise<DriverTrips> {
  const r = (await listMyTrips()).data as { current: DriverTripCardDto | null; upcoming: DriverTripCardDto[]; recent: DriverTripCardDto[] };
  return { current: r.current ? toTripCard(r.current) : null, upcoming: r.upcoming.map(toTripCard), recent: r.recent.map(toTripCard) };
}

async function tripDetail(id: string) {
  return (await getMyTrip(id)).data as DriverTripDetailDto;
}

export async function fetchDriverTrip(id: string): Promise<DriverTrip> {
  return toTrip(await tripDetail(id));
}

/** The API has no GET stop-by-id; find the stop inside the driver's trips. */
async function findStop(stopId: string): Promise<{ trip: DriverTripDetailDto; stop: DriverStopDto }> {
  const trips = (await listMyTrips()).data as { current: DriverTripCardDto | null; upcoming: DriverTripCardDto[]; recent: DriverTripCardDto[] };
  for (const card of [trips.current, ...trips.upcoming, ...trips.recent]) {
    if (!card) continue;
    const trip = await tripDetail(card.tripId);
    const stop = trip.stops.find((s) => s.stopId === stopId);
    if (stop) return { trip, stop };
  }
  throw Object.assign(new Error('stop not found'), { status: 404 });
}

export async function fetchDriverStop(stopId: string): Promise<DriverStop> {
  const { trip, stop } = await findStop(stopId);
  return toStop(trip, stop);
}

export async function acknowledgeTrip(id: string, version: number, key: string): Promise<DriverTrip> {
  await acknowledgeMyTripPlan(id, { planVersion: version }, idem(key));
  return fetchDriverTrip(id);
}

export async function reportStopEvent(stopId: string, type: StopEventType, occurredAt: string, key: string): Promise<DriverStop> {
  const { trip } = await findStop(stopId);
  await recordMyStopEvent(trip.tripId, stopId, { type: apiEvent[type], occurredAt, note: null }, idem(key));
  return fetchDriverStop(stopId);
}

const docKind: Record<DocumentType, string> = { CMR: 'cmr', POD: 'pod', receipt: 'receipt', damage: 'damage' };

export async function uploadDocument(stopId: string, v: { file: Blob; type: DocumentType; note: string; idempotencyKey: string }): Promise<DocumentUploadResult> {
  const { trip } = await findStop(stopId);
  const r = await uploadMyTripDocument(trip.tripId, { file: v.file, kind: docKind[v.type], stopId, note: v.note || null }, idem(v.idempotencyKey));
  const data = r.data as { id?: string };
  return { id: data.id ?? '', status: 'received', type: v.type };
}
