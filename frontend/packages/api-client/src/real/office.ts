/**
 * Real-backend adapters for the office screens (VITE_API_MOCKS=false).
 * Routes in the UI use business numbers (N-2026-0184, T-0415, F-2026-0104); the API uses ids,
 * so every adapter resolves number → id first (`/by-number/{number}` lookups).
 * Response shapes are typed locally from what the backend returns (see backend/openapi.json).
 */
import { ApiError } from '../http';
import { listParties } from '../generated/endpoints/parties/parties';
import { updateLeg } from '../generated/endpoints/planning/planning';
import { acceptDocument, getOrderDocumentStatus, listDocuments, rejectDocument, uploadDocument } from '../generated/endpoints/documents/documents';
import { toMsg } from './adapters';
import { getResourceSchedule } from '../generated/endpoints/fleet/fleet';
import {
  closeSettlement,
  computeRevenueAllocations,
  createTaxRate,
  getIssuerProfile,
  getOrderFinance,
  getSettlement,
  linkSettlementIncomingInvoice,
  listRevenueAllocations,
  listCosts,
  listSettlements,
  listTaxRates,
  recordCost,
  setRevenueAllocations,
  updateIssuerProfile,
  updateTaxRate,
} from '../generated/endpoints/finance/finance';
import { getInvoice, getInvoiceByNumber, getInvoicePayments, issueFinalInvoice, previewFinalInvoice } from '../generated/endpoints/invoices/invoices';
import { addOrderLot, cancelOrder as cancelOrderApi, createOrder, getOrderByNumber, getOrderHistory, getOrderProcess, handOverOrder, splitLot, updateLot, updateOrder } from '../generated/endpoints/orders/orders';
import { allocatePayment, listPayments, recordPayment } from '../generated/endpoints/payments/payments';
import { listPlanningLegs } from '../generated/endpoints/planning/planning';
import { getOrderFlow } from '../generated/endpoints/reporting/reporting';
import { acceptQuoteVersion, createOrderFromQuote, createQuoteVersion, getInquiry, getQuote, listInquiries, listQuotes, sendQuoteVersion } from '../generated/endpoints/sales/sales';
import {
  assignLegToTrip,
  confirmTripPlan,
  createTrip,
  getTrip,
  getTripByNumber,
  listTrips,
  removeTripLoad,
  reorderTripStops,
  updateTrip,
} from '../generated/endpoints/trips/trips';
import type {
  AmountSource,
  ConfirmTripResult,
  DispatchPlan,
  FlowState,
  HistoryEvent,
  Inquiry,
  Invoice,
  InvoiceDraft,
  Lot,
  IncomingInvoiceInput,
  IssuerProfile,
  LegDocuments,
  Money,
  NewCostInput,
  OrderProcess,
  Party,
  RevenueAllocation,
  RevenueRule,
  TaxLine,
  TaxRate,
  NewPaymentInput,
  OrderDocument,
  OrderDetail,
  OrderDraft,
  OrderDraftInput,
  PlanProblem,
  QuoteVersion,
  Resource,
  ResourceBlock,
  Settlement,
  Trip,
  TripStop,
} from '../types';

// ---------------------------------------------------------------- helpers
type Loc = { name: string | null; address: string | null; city: string; country: string; timeZone?: string };
const data = async <T>(p: Promise<{ data: unknown }>): Promise<T> => (await p).data as T;
const idem = (key?: string) => (key ? { headers: { 'Idempotency-Key': key } } : undefined);
const eur = (amount: string | number, currency = 'EUR'): Money => ({ amount: typeof amount === 'number' ? amount.toFixed(2) : amount, currency });
const flowOf = (s: string): FlowState => (s === 'inProgress' ? 'progress' : (s as FlowState));
const basis = (b: string): AmountSource => (b === 'actual' ? 'actual' : b === 'estimate' ? 'estimate' : 'contracted');
const placeText = (l: Loc | null) => (l ? [l.city, l.address ?? l.name].filter(Boolean).join(', ') : '');
const toLoc = (text: string): { name: null; address: string | null; city: string; country: null; timeZone: null } => {
  const [city, ...rest] = text.split(',');
  return { name: null, address: rest.join(',').trim() || null, city: (city ?? '').trim(), country: null, timeZone: null };
};
const notFound = (what: string) => new ApiError(404, { title: `${what} not found`, code: 'not_found' }, null);

// ---------------------------------------------------------------- sales
interface InquiryJson {
  id: string; number: string; clientId: string; clientName: string; receivedAt: string; salespersonName: string;
  origin: Loc; destination: Loc; cargoDescription: string; pallets: number | null; massKg: number | null;
  loadingFrom: string | null; loadingTo: string | null; unloadingBy: string | null; specialRequirements: string | null; clientNote: string | null;
  quotes: { id: string; number: string }[];
}
interface QuoteJson {
  id: string; number: string; orderNumber: string | null;
  versions: { versionNo: number; status: string; currency: string; validUntil: string; advancePercent: number | null; lines: { description: string; quantity: number; unit: string; amount: Money }[]; total: Money; acceptedAt: string | null; rejectedAt: string | null }[];
}

export async function fetchInquiry(number: string): Promise<Inquiry> {
  const list = await data<{ id: string; number: string }[]>(listInquiries());
  const hit = list.find((i) => i.number === number);
  if (!hit) throw notFound('Inquiry');
  const inq = await data<InquiryJson>(getInquiry(hit.id));
  const q = inq.quotes[0] ? await data<QuoteJson>(getQuote(inq.quotes[0].id)) : null;
  const versions: QuoteVersion[] = (q?.versions ?? []).map((v) => ({
    version: v.versionNo,
    status: (['draft', 'sent', 'rejected', 'accepted'].includes(v.status) ? v.status : 'draft') as QuoteVersion['status'],
    decidedAt: v.acceptedAt ?? v.rejectedAt ?? undefined,
    lines: v.lines.map((l) => ({ kind: 'other', params: {}, description: l.description, quantity: { value: String(l.quantity), unit: l.unit === 'pal' ? 'pallet' : 'piece' }, price: l.amount })),
    total: v.total,
    validUntil: `${v.validUntil}T12:00:00Z`,
    advance: v.advancePercent ? { percent: v.advancePercent, due: 'beforeLoading' } : null,
  }));
  return {
    number: inq.number,
    receivedAt: inq.receivedAt,
    salesperson: inq.salespersonName,
    client: { id: inq.clientId, name: inq.clientName },
    origin: inq.origin.city,
    destination: inq.destination.city,
    pallets: inq.pallets ?? 0,
    weightKg: inq.massKg != null ? String(inq.massKg) : null,
    loadingWindow: { from: inq.loadingFrom ?? inq.receivedAt, to: inq.loadingTo ?? inq.receivedAt },
    unloadingBy: inq.unloadingBy ?? inq.receivedAt,
    specialRequirements: inq.specialRequirements ? [inq.specialRequirements] : [],
    clientNote: inq.clientNote ?? '',
    quote: { id: q?.id, number: q?.number ?? '—', versions },
    createdOrder: q?.orderNumber ?? null,
  };
}

export async function newQuoteVersion(inquiryNumber: string): Promise<Inquiry> {
  const inq = await fetchInquiry(inquiryNumber);
  if (!inq.quote.id) throw notFound('Quote');
  await createQuoteVersion(inq.quote.id, null);
  return fetchInquiry(inquiryNumber);
}

export async function orderFromQuote(quoteNumber: string, version: number, key: string): Promise<{ number: string }> {
  const quotes = await data<{ id: string; number: string; orderNumber: string | null }[]>(listQuotes());
  const q = quotes.find((x) => x.number === quoteNumber);
  if (!q) throw notFound('Quote');
  if (q.orderNumber) return { number: q.orderNumber };
  const o = await data<{ orderId: string; orderNumber: string }>(createOrderFromQuote(q.id, version, idem(key)));
  return { number: o.orderNumber };
}

// ---------------------------------------------------------------- orders
interface LegJson { id: string; seq: number; distanceKm?: number | null; from: Loc; to: Loc; status: string; dueTo: string | null; readyFrom: string | null; deliveredAt: string | null; tripId: string | null; tripNumber: string | null }
interface OrderJson {
  id: string; number: string; status: string; clientId: string | null; clientName: string | null; clientReference: string | null; team: string | null;
  quote: { number: string; version: number } | null; currency: string; route: string;
  pickup: Loc | null; pickupFrom: string | null; pickupTo: string | null; delivery: Loc | null; deliveryFrom: string | null; deliveryTo: string | null;
  salesLines: { description: string; amount: Money; lockedFromQuote?: boolean }[]; salesTotal: Money;
  lots: { id: string; code: string; description: string; pallets: number | null; massKg: number | null; ldm: number | null; adr: boolean; legs: LegJson[] }[];
  trips: { id: string; number: string; carrierType: string; resourceLabel: string; stage: string }[];
  createdAt: string; version: number;
}
const orderByNumber = (n: string) => data<OrderJson>(getOrderByNumber(n));

function toDraft(o: OrderJson): OrderDraft {
  const lot = o.lots[0];
  return {
    number: o.number,
    version: o.version,
    status: 'draft',
    savedAt: o.createdAt,
    quote: o.quote ?? { number: '—', version: 0 },
    client: o.clientId ? { id: o.clientId, name: o.clientName ?? '' } : null,
    currency: o.currency || 'EUR',
    clientReference: o.clientReference ?? '',
    team: o.team ?? '',
    salesLocked: !!o.quote || o.salesLines.some((l) => l.lockedFromQuote),
    salesLines: o.salesLines.map((l) => ({ kind: 'other', amount: l.amount, description: l.description })),
    salesTotal: o.salesTotal,
    shipments: [{ description: lot?.description ?? '', pallets: lot?.pallets ?? null, weightKg: lot?.massKg != null ? String(lot.massKg) : null, ldm: lot?.ldm != null ? String(lot.ldm) : null }],
    loading: { place: placeText(o.pickup), window: o.pickupFrom && o.pickupTo ? { from: o.pickupFrom, to: o.pickupTo } : null },
    unloading: { place: placeText(o.delivery), window: o.deliveryFrom && o.deliveryTo ? { from: o.deliveryFrom, to: o.deliveryTo } : null },
  };
}

export async function fetchOrderDraft(number: string): Promise<OrderDraft> {
  return toDraft(await orderByNumber(number));
}

export async function saveOrderDraft(number: string, input: OrderDraftInput): Promise<OrderDraft> {
  const o = await orderByNumber(number);
  await updateOrder(o.id, {
    clientId: input.clientId ?? null,
    currency: input.currency ?? null,
    clientReference: input.clientReference,
    team: input.team,
    salesLines: input.salesLines
      ? input.salesLines.map((l) => ({ description: l.description, quantity: 1, unit: null, amount: { amount: l.amount, currency: input.currency ?? o.currency ?? 'EUR' } }))
      : null,
    pickup: input.loading.place ? toLoc(input.loading.place) : null,
    pickupFrom: input.loading.window?.from ?? null,
    pickupTo: input.loading.window?.to ?? null,
    delivery: input.unloading.place ? toLoc(input.unloading.place) : null,
    deliveryFrom: input.unloading.window?.from ?? null,
    deliveryTo: input.unloading.window?.to ?? null,
    notes: null,
    version: input.version,
  });
  const s = input.shipments[0];
  const lot = o.lots[0];
  const lotInput = s && {
    description: s.description,
    pallets: s.pallets,
    massKg: s.weightKg != null ? Number(s.weightKg) : null,
    ldm: s.ldm != null ? Number(s.ldm) : null,
    adr: lot?.adr ?? false,
  };
  if (lotInput && lot) await updateLot(lot.id, lotInput);
  else if (lotInput && (s.description || s.pallets != null || s.weightKg != null)) await addOrderLot(o.id, lotInput);
  return fetchOrderDraft(number);
}

export async function handOver(number: string): Promise<{ number: string }> {
  const o = await orderByNumber(number);
  await handOverOrder(o.id);
  return { number };
}

type MsgJson = { code: string; params?: Record<string, string> | null };
interface FlowJson { plan: { state: string; message: MsgJson }; execution: { state: string; message: MsgJson }; documents: { state: string; message: MsgJson }; billing: { state: string; message: MsgJson }; summary: MsgJson; planVersion: number | null; closed: boolean }
interface HistoryJson { id: string; occurredAt: string; recordedAt: string; actorName: string; actorKind: HistoryEvent['actorKind']; code: string; params: Record<string, string> | null }
interface FinanceJson {
  salesTotal: Money; salesBreakdown: { amount: Money }[]; costsTotal: Money; costsEstimate: Money; costsContracted: Money; costsActual: Money;
  contribution: Money; contributionIncludesEstimate: Money | null;
  invoices: { number: string; kind: string; issueDate: string; total: Money; open: Money }[];
  received: Money;
}

export async function fetchOrder(number: string): Promise<OrderDetail> {
  const o = await orderByNumber(number);
  const [flow, history, finance] = await Promise.all([
    data<FlowJson>(getOrderFlow(o.id)),
    data<HistoryJson[]>(getOrderHistory(o.id)),
    data<FinanceJson>(getOrderFinance(o.id)).catch((e: unknown) => {
      if (e instanceof ApiError && e.isForbidden) return null; // no finance.read → section hidden
      throw e;
    }),
  ]);
  const legs = o.lots[0]?.legs ?? [];
  const tripOf = (id: string | null) => o.trips.find((t) => t.id === id);
  const docParams = flow.documents.message.params ?? {};
  const accepted = Number(docParams.accepted ?? 0);
  const required = Number(docParams.required ?? 0);
  const exec = flowOf(flow.execution.state);
  const docs = flowOf(flow.documents.state);
  return {
    number: o.number,
    version: o.version,
    status: o.status === 'draft' ? 'draft' : o.status === 'closed' || o.status === 'completed' || o.status === 'cancelled' ? 'closed' : 'active',
    client: { id: o.clientId ?? '', name: o.clientName ?? '—' },
    route: o.route.split(/\s*→\s*/),
    cargo: { lot: o.lots[0]?.code ?? '—', pallets: o.lots[0]?.pallets ?? 0, weightKg: o.lots[0]?.massKg != null ? String(o.lots[0].massKg) : null },
    quote: o.quote ?? { number: '—', version: 0 },
    flow: {
      plan: { state: flowOf(flow.plan.state), trips: o.trips.length, legs: legs.length, version: flow.planVersion ?? 0 },
      execution: { state: exec, completedLegs: legs.filter((l) => l.status === 'delivered').length, totalLegs: legs.length, activeLeg: legs.find((l) => l.status === 'inTransit')?.seq ?? null },
      documents: { state: docs, accepted, required, missing: [], acceptedTypes: [] },
      billing: { state: flowOf(flow.billing.state), paid: finance?.received ?? eur(0, o.currency), total: o.salesTotal, stage: flow.closed ? 'paid' : 'none' },
    },
    points: legs.length
      ? [
          { place: legs[0]!.from.city, event: 'loading', at: legs[0]!.readyFrom ?? o.createdAt, estimated: legs[0]!.status === 'planned', reached: legs[0]!.status !== 'planned' },
          ...legs.map((l, i) => ({
            place: l.to.city,
            event: (i === legs.length - 1 ? 'unloading' : 'transshipment') as 'unloading' | 'transshipment',
            at: l.deliveredAt ?? l.dueTo ?? o.createdAt,
            estimated: !l.deliveredAt,
            reached: l.status === 'delivered',
          })),
        ]
      : [],
    legs: legs.map((l) => {
      const t = tripOf(l.tripId);
      const [vehicle = '—', driver = '—'] = (t?.resourceLabel ?? '').split(' · ');
      return {
        id: l.id,
        distanceKm: l.distanceKm ?? null,
        index: l.seq,
        tripNumber: l.tripNumber ?? '—',
        status: l.status === 'delivered' ? 'done' : l.status === 'inTransit' ? 'inProgress' : 'planned',
        progress: l.status === 'delivered' ? 1 : l.status === 'inTransit' ? 0.5 : 0,
        carrier: t?.carrierType === 'subcontracted' ? { type: 'subcontracted', name: t.resourceLabel, confirmed: true } : { type: 'own', vehicle, driver },
      };
    }),
    finance: finance
      ? {
          sales: { money: finance.salesTotal, source: 'contracted', parts: finance.salesBreakdown.map((b) => b.amount.amount) },
          costs: {
            money: finance.costsTotal,
            parts: [
              { source: 'actual' as const, amount: finance.costsActual.amount },
              { source: 'contracted' as const, amount: finance.costsContracted.amount },
              { source: 'estimate' as const, amount: finance.costsEstimate.amount },
            ].filter((p) => Number(p.amount) !== 0),
          },
          contribution: { money: finance.contribution, includesEstimate: finance.contributionIncludesEstimate && Number(finance.contributionIncludesEstimate.amount) ? finance.contributionIncludesEstimate : null },
          billing: finance.invoices
            .filter((i) => i.kind === 'proforma' || i.kind === 'advance')
            .map((i) => ({ kind: i.kind === 'proforma' ? ('proforma' as const) : ('advanceReceived' as const), number: i.number, date: `${i.issueDate}T12:00:00Z`, amount: i.total, open: i.kind === 'proforma' ? null : i.total })),
        }
      : null,
    history: history.map(
      (h): HistoryEvent => ({
        id: h.id,
        code: h.code,
        params: { ...(h.params ?? {}) },
        actorName: h.actorName,
        actorKind: h.actorKind,
        at: h.occurredAt,
        receivedAt: h.recordedAt !== h.occurredAt ? h.recordedAt : undefined,
      }),
    ),
    invoiceBlockers: exec !== 'done' ? [{ code: 'deliveryNotCompleted' }] : docs !== 'done' ? [{ code: 'missingPod', leg: legs.length }] : [],
    counts: { trips: o.trips.length, documents: required },
    settlementTrip: legs.at(-1)?.tripNumber ?? null,
    flowMessages: { plan: toMsg(flow.plan.message), execution: toMsg(flow.execution.message), documents: toMsg(flow.documents.message), billing: toMsg(flow.billing.message) },
  };
}

// ---------------------------------------------------------------- dispatch
interface PlanningLegJson { legId: string; lotId: string; orderNumber: string; from: Loc; to: Loc; pallets: number; massKg: number | null; adr: boolean; readyFrom: string; readyTo: string; splitFromPallets: number | null; draftTripId: string | null }
interface TripListJson { id: string; number: string }
interface TripJson {
  id: string; number: string; carrierType: string; vehicleId: string | null; vehicleLabel: string | null; trailerId: string | null; driverId: string | null; driverName: string | null;
  subcontractorId: string | null; subcontractorName: string | null; capacityPallets: number | null; planState: string; executionState: string; planVersion: number;
  driverAckVersion: number | null; plannedStart: string | null; plannedEnd: string | null; eta: string | null; version: number;
  stops: { id: string; label: string; location: Loc; plannedArrival: string | null; windowFrom: string | null; actions: { loadId: string; orderNumber: string; kind: string; pallets: number | null }[] }[];
  loads: { id: string; legId: string; pickupStopId: string; dropStopId: string; pallets: number | null }[];
  segments: { label: string; pallets: number; capacityPallets: number | null }[];
  problems: { code: string; params: Record<string, string> | null; stopId: string | null; segment: string | null; resourceType: string | null; resourceId: string | null }[];
}
interface ScheduleJson { resourceType: string; resourceId: string; label: string; capacityPallets: number | null; capacityKg: number | null; items: { kind: string; label: string; startsAt: string; endsAt: string }[] }

const isDraft = (t: TripJson) => ['draft', 'validated', 'conflict'].includes(t.planState);

function toProblems(t: TripJson, others: TripJson[]): PlanProblem[] {
  return t.problems.map((p): PlanProblem => {
    const base: PlanProblem = { code: p.code, params: { ...(p.params ?? {}) }, tripId: t.id, resourceId: p.resourceId ?? undefined };
    if (p.code === 'segment_capacity_exceeded') {
      const load = t.loads.find((l) => l.pickupStopId === p.stopId);
      const other = others.find((o) => o.id !== t.id && isDraft(o));
      return { ...base, lotId: load?.legId, moveToTrip: other?.number };
    }
    return base;
  });
}

function toTrip(t: TripJson, all: TripJson[]): Trip {
  const legOfLoad = new Map(t.loads.map((l) => [l.id, l.legId]));
  const stops: TripStop[] = t.stops.map((s) => {
    const delta = s.actions.reduce((n, a) => n + (a.kind === 'pickup' ? 1 : -1) * (a.pallets ?? 0), 0);
    const first = s.actions[0];
    return {
      id: s.id,
      code: s.label,
      type: first?.kind === 'pickup' ? 'loading' : 'unloading',
      place: s.location.city,
      at: s.plannedArrival ?? s.windowFrom ?? t.plannedStart ?? '',
      lotId: first ? (legOfLoad.get(first.loadId) ?? '') : '',
      orderNumber: first?.orderNumber ?? '',
      palletsDelta: delta,
    };
  });
  return {
    id: t.id,
    number: t.number,
    status: isDraft(t) ? 'draft' : t.executionState === 'inProgress' ? 'inProgress' : 'confirmed',
    version: t.version,
    vehicle: t.vehicleId ? { id: t.vehicleId, plate: t.vehicleLabel ?? '' } : null,
    driver: t.driverId ? { id: t.driverId, name: t.driverName ?? '' } : null,
    carrier: t.subcontractorName ? { name: t.subcontractorName } : null,
    capacityPallets: t.capacityPallets ?? 0,
    route: [...new Set(t.stops.map((s) => s.location.city))],
    pallets: Math.max(0, ...t.segments.map((s) => s.pallets)),
    eta: t.eta,
    window: t.plannedStart && t.plannedEnd ? { from: t.plannedStart, to: t.plannedEnd } : null,
    driverAcknowledged: t.driverAckVersion != null && t.driverAckVersion >= t.planVersion,
    stops,
    problems: isDraft(t) ? toProblems(t, all) : [],
  };
}

const bgTime = (date: string, time: string) => new Date(`${date}T${time}:00+01:00`).toISOString();

export async function fetchPlan(date: string): Promise<DispatchPlan> {
  const [legs, list, schedule] = await Promise.all([
    data<PlanningLegJson[]>(listPlanningLegs({ date } as never)),
    data<TripListJson[]>(listTrips({ date } as never)),
    data<ScheduleJson[]>(getResourceSchedule({ date } as never)),
  ]);
  const details = await Promise.all(list.map((t) => data<TripJson>(getTrip(t.id))));
  const trips = details.map((t) => toTrip(t, details));
  const lots: Lot[] = legs.map((l) => ({
    id: l.legId,
    orderNumber: l.orderNumber,
    pallets: l.pallets,
    weightKg: l.massKg != null ? String(l.massKg) : null,
    origin: l.from.city,
    destination: l.to.city,
    loadingWindow: { from: l.readyFrom, to: l.readyTo },
    adr: l.adr,
    splitFrom: l.splitFromPallets,
    tripId: l.draftTripId,
    lotRef: l.lotId,
  }));
  const resources: Resource[] = schedule.map((r) => {
    const blocks: ResourceBlock[] = r.items.map((i) => ({
      kind: i.kind === 'service' ? 'service' : i.kind === 'absence' ? 'absence' : 'confirmed',
      from: i.startsAt,
      to: i.endsAt,
      tripNumber: i.kind === 'trip' ? i.label : undefined,
    }));
    for (const t of trips)
      if (t.status === 'draft' && t.window && (t.vehicle?.id === r.resourceId || t.driver?.id === r.resourceId))
        blocks.push({ kind: 'draft', from: t.window.from, to: t.window.to, tripNumber: t.number });
    const conflict = trips.some((t) => t.problems.some((p) => p.code === 'resource_conflict' && p.resourceId === r.resourceId));
    return {
      id: r.resourceId,
      kind: r.resourceType === 'driver' ? 'driver' : r.resourceType === 'trailer' ? 'trailer' : 'vehicle',
      name: r.label,
      status: conflict ? 'conflict' : blocks.some((b) => b.kind === 'absence') ? 'absent' : 'free',
      capacityPallets: r.capacityPallets ?? undefined,
      maxKg: r.capacityKg ?? undefined,
      blocks,
    };
  });
  return { date, updatedAt: new Date().toISOString(), dayStart: bgTime(date, '06:00'), dayEnd: bgTime(date, '20:00'), lots, trips, resources };
}

export async function assignLot(date: string, tripId: string | null, legId: string): Promise<DispatchPlan> {
  const legs = await data<PlanningLegJson[]>(listPlanningLegs({ date } as never));
  const current = legs.find((l) => l.legId === legId)?.draftTripId;
  if (current && current !== tripId) {
    const t = await data<TripJson>(getTrip(current));
    const load = t.loads.find((l) => l.legId === legId);
    if (load) await removeTripLoad(current, load.id);
  }
  let target = tripId;
  if (!target) {
    const created = await data<{ id: string }>(createTrip({ planDate: date, carrierType: 'own', vehicleId: null, trailerId: null, driverId: null, subcontractorId: null, capacityPallets: null, capacityKg: null }));
    target = created.id;
  }
  await assignLegToTrip(target, { legId, pickupStopId: null, dropStopId: null });
  return fetchPlan(date);
}

export async function unassignLot(date: string, tripId: string, legId: string): Promise<DispatchPlan> {
  const t = await data<TripJson>(getTrip(tripId));
  const load = t.loads.find((l) => l.legId === legId);
  if (load) await removeTripLoad(tripId, load.id);
  return fetchPlan(date);
}

export async function reorderStops(date: string, tripId: string, stopIds: string[]): Promise<DispatchPlan> {
  await reorderTripStops(tripId, { stopIds, reason: null });
  return fetchPlan(date);
}

export async function replaceVehicle(date: string, tripId: string, vehicleId: string): Promise<DispatchPlan> {
  const t = await data<TripJson>(getTrip(tripId));
  await updateTrip(tripId, {
    carrierType: t.carrierType as never,
    vehicleId,
    trailerId: t.trailerId,
    driverId: t.driverId,
    subcontractorId: t.subcontractorId,
    capacityPallets: null,
    capacityKg: null,
    subcontractorConfirmed: null,
    reason: null,
    version: t.version,
  });
  return fetchPlan(date);
}

export async function confirmTrip(tripId: string, version: number, key: string): Promise<ConfirmTripResult> {
  try {
    await confirmTripPlan(tripId, { version, reason: null }, idem(key));
  } catch (e) {
    // enrich the backend's problems with planner hints (lot to move, other draft trip)
    if (e instanceof ApiError && e.status === 409) {
      const t = await data<TripJson>(getTrip(tripId));
      e.problem.problems = toProblems({ ...t, problems: (e.problem.problems as TripJson['problems'] | undefined) ?? t.problems }, [t]);
    }
    throw e;
  }
  const t = await data<TripJson>(getTrip(tripId));
  return { trip: toTrip(t, [t]), version: t.planVersion };
}

export async function tripIdByNumber(number: string): Promise<string> {
  return (await data<{ id: string }>(getTripByNumber(number))).id;
}

// ---------------------------------------------------------------- finance
interface SettlementJson {
  id: string; tripId: string; tripNumber: string; versionNo: number; status: string; currency: string; route: string; carrierType: 'own' | 'subcontracted'; carrierName: string | null; orderNumbers: string[];
  revenue: Money; revenueParts: { orderTotal: Money; allocations: { amount: Money }[] }[]; costBasis: Money; costBases: string[]; awaitingIncomingInvoice: boolean; contribution: Money;
  costs: { costId: string; description: string; basis: string; costAmount: Money; onThisTrip: Money | null }[];
  costsOnTrip: Money; unallocatedRemainder: Money; operationallyCompletedAt: string | null; orderReadyForInvoicing: boolean; version: number;
}

function toSettlement(s: SettlementJson): Settlement {
  const part = s.revenueParts[0];
  return {
    id: s.id,
    rowVersion: s.version,
    tripNumber: s.tripNumber,
    status: s.status === 'closed' ? 'closed' : 'open',
    version: s.versionNo,
    route: s.route.split(/\s*→\s*/),
    carrierType: s.carrierType,
    carrier: s.carrierName ?? '—',
    orderNumber: s.orderNumbers[0] ?? '—',
    completedAt: s.operationallyCompletedAt ?? new Date().toISOString(),
    allocatedSales: { money: s.revenue, orderTotal: part?.orderTotal ?? s.revenue, parts: part?.allocations.map((a) => a.amount.amount) ?? [] },
    costBasis: { money: s.costBasis, sources: s.costBases.map(basis), incomingInvoicePending: s.awaitingIncomingInvoice },
    contribution: s.contribution,
    costs: s.costs.map((c) => ({ id: c.costId, description: c.description, source: basis(c.basis), amount: c.costAmount, allocated: c.onThisTrip, directToOrder: false })),
    totalAllocated: s.costsOnTrip,
    unallocated: s.unallocatedRemainder,
    incomingInvoice: null,
    readyForInvoicing: s.orderReadyForInvoicing,
  };
}

async function settlementIdByTrip(tripNumber: string): Promise<string> {
  const tripId = await tripIdByNumber(tripNumber).catch(() => null);
  const list = await data<{ id: string; tripNumber: string }[]>(listSettlements(tripId ? ({ tripId } as never) : undefined));
  const hit = list.find((s) => s.tripNumber === tripNumber);
  if (!hit) throw notFound('Settlement');
  return hit.id;
}

export async function fetchSettlement(tripNumber: string): Promise<Settlement> {
  const json = await data<SettlementJson>(getSettlement(await settlementIdByTrip(tripNumber)));
  const s = toSettlement(json);
  // the incoming carrier invoice lives on the trip's cost rows
  const costs = await data<{ amount: Money; incomingInvoiceNumber: string | null; incomingDocumentId: string | null; createdAt?: string }[]>(listCosts({ tripId: json.tripId } as never));
  const withInvoice = costs.find((c) => c.incomingInvoiceNumber) ?? costs.find((c) => c.incomingDocumentId);
  if (withInvoice)
    s.incomingInvoice = {
      fileName: withInvoice.incomingDocumentId ? 'incoming-invoice' : '',
      uploadedAt: withInvoice.createdAt ?? json.operationallyCompletedAt ?? '',
      invoiceNumber: withInvoice.incomingInvoiceNumber,
      amount: withInvoice.incomingInvoiceNumber ? withInvoice.amount.amount : null,
    };
  return s;
}

export async function closeTripSettlement(tripNumber: string): Promise<Settlement> {
  const s = await data<SettlementJson>(getSettlement(await settlementIdByTrip(tripNumber)));
  await closeSettlement(s.id, { version: s.version });
  return fetchSettlement(tripNumber);
}

interface PreviewJson {
  orderNumber: string; issuerName: string; issuerAddress: string; issuerTaxId: string; clientName: string; clientAddress: string; clientTaxId: string; currency: string; supplyDate: string;
  lines: { orderNumber: string; description: string | null; code: string | null; params: Record<string, string> | null; amount: Money; taxRateCode: string; taxPercent: number }[];
  netTotal: Money; taxBreakdown: TaxLine[]; taxTotal: Money; total: Money;
  advances: { advanceInvoiceNumber: string; amount: Money; appliedAt: string }[]; amountDue: Money;
  preconditions: { code: InvoiceDraft['prerequisites'][number]['code']; ok: boolean; params: Record<string, string> | null }[]; canIssue: boolean; nextNumber: string; existingFinalInvoiceId: string | null;
}

export async function fetchInvoiceDraft(orderNumber: string, taxRateCode?: string): Promise<InvoiceDraft> {
  const o = await orderByNumber(orderNumber);
  const p = await data<PreviewJson>(previewFinalInvoice({ orderId: o.id, ...(taxRateCode ? { taxRateCode } : {}) } as never));
  if (p.existingFinalInvoiceId) {
    const inv = await data<{ number: string }>(getInvoice(p.existingFinalInvoiceId));
    throw new ApiError(409, { title: 'Already invoiced', code: 'already_invoiced', invoiceNumber: inv.number }, null);
  }
  return {
    orderNumber: p.orderNumber,
    issuer: { name: p.issuerName, address: p.issuerAddress, taxId: p.issuerTaxId },
    client: { name: p.clientName, address: p.clientAddress, taxId: p.clientTaxId },
    supplyDate: `${p.supplyDate}T12:00:00Z`,
    currency: p.currency,
    lines: p.lines.map((l) => ({
      kind: 'other',
      params: {},
      description: l.description ?? undefined,
      message: !l.description && l.code ? { code: l.code, params: { ...(l.params ?? {}) } } : undefined,
      orderNumber: l.orderNumber,
      net: l.amount,
      taxPercent: l.taxPercent,
      taxRateCode: l.taxRateCode,
    })),
    netTotal: p.netTotal,
    taxBreakdown: p.taxBreakdown,
    taxTotal: p.taxTotal,
    total: p.total,
    advances: p.advances.map((a) => ({ invoiceNumber: a.advanceInvoiceNumber, paidAt: a.appliedAt, amount: a.amount })),
    amountDue: p.amountDue,
    nextNumber: p.nextNumber,
    prerequisites: p.preconditions.map((c) => ({ code: c.code, ok: c.ok, params: { ...(c.params ?? {}) } })),
    canIssue: p.canIssue,
  };
}

export async function issueInvoice(orderNumber: string, key: string, taxRateCode?: string): Promise<Invoice> {
  const o = await orderByNumber(orderNumber);
  const inv = await data<{ number: string }>(issueFinalInvoice({ orderId: o.id, issueDate: null, taxRateCode: taxRateCode ?? null }, idem(key)));
  return fetchInvoice(inv.number);
}

interface InvoiceJson { id: string; number: string; clientId: string; clientName: string; total: Money; open: Money; issuedAt: string | null; lines: { orderNumber: string }[]; taxBreakdown?: TaxLine[] }
interface PaymentsJson { rows: { kind: string; reference: string; date: string; applied: Money; remaining: Money }[]; received: Money; open: Money; clientFreeCredit: Money }
interface PaymentJson { id: string; number: string; clientId: string; clientName: string; receivedOn: string; unallocated: Money }

export async function fetchInvoice(number: string): Promise<Invoice> {
  const inv = await data<InvoiceJson>(getInvoiceByNumber(number));
  const [pay, payments] = await Promise.all([
    data<PaymentsJson>(getInvoicePayments(inv.id)),
    data<PaymentJson[]>(listPayments({ clientId: inv.clientId, unallocated: true } as never)),
  ]);
  return {
    id: inv.id,
    taxBreakdown: inv.taxBreakdown,
    number: inv.number,
    orderNumber: inv.lines[0]?.orderNumber ?? '—',
    client: inv.clientName,
    total: inv.total,
    issuedAt: inv.issuedAt ?? new Date().toISOString(),
    pdfReady: true,
    sentAt: null,
    orderClosed: Number(pay.open.amount) === 0,
    payments: pay.rows.map((r) => ({
      kind: r.kind === 'advance' ? 'advance' : 'payment',
      reference: r.reference,
      date: `${r.date}T12:00:00Z`,
      applied: r.applied,
      remaining: r.remaining,
    })),
    received: pay.received,
    open: pay.open,
    clientCredit: pay.clientFreeCredit,
    unallocatedPayments: payments
      .filter((p) => Number(p.unallocated.amount) > 0)
      .map((p) => ({ id: p.id, amount: p.unallocated, client: p.clientName, date: `${p.receivedOn}T12:00:00Z` })),
  };
}

export async function allocate(invoiceNumber: string, paymentId: string, amount: string, key: string): Promise<Invoice> {
  const inv = await data<InvoiceJson>(getInvoiceByNumber(invoiceNumber));
  await allocatePayment(paymentId, { invoiceId: inv.id, amount }, idem(key));
  return fetchInvoice(invoiceNumber);
}

export async function quoteVersionAction(inquiryNumber: string, version: number, action: 'send' | 'accept'): Promise<Inquiry> {
  const inq = await fetchInquiry(inquiryNumber);
  if (!inq.quote.id) throw notFound('Quote');
  await (action === 'send' ? sendQuoteVersion(inq.quote.id, version) : acceptQuoteVersion(inq.quote.id, version));
  return fetchInquiry(inquiryNumber);
}

export async function splitLotForPlan(date: string, lotId: string, pallets: number, massKg: number | null): Promise<DispatchPlan> {
  await splitLot(lotId, { pallets, massKg });
  return fetchPlan(date);
}

export async function recordTripCost(tripNumber: string, v: NewCostInput): Promise<Settlement> {
  const s = await data<SettlementJson>(getSettlement(await settlementIdByTrip(tripNumber)));
  const [orderNumber] = s.orderNumbers;
  if (!orderNumber) throw notFound('Order');
  const [order, tripId] = await Promise.all([orderByNumber(orderNumber), tripIdByNumber(tripNumber)]);
  await recordCost({ orderId: order.id, tripId, description: v.description, supplierId: null, basis: v.basis, amount: { amount: v.amount, currency: s.currency }, version: null });
  return fetchSettlement(tripNumber);
}

interface DocumentJson { id: string; kind: OrderDocument['kind']; status: OrderDocument['status']; fileName: string; tripNumber: string | null; uploadedByName: string; uploadedVia: string; uploadedAt: string; rejectionReason: string | null; version: number }

export async function fetchOrderDocuments(orderNumber: string): Promise<OrderDocument[]> {
  const o = await orderByNumber(orderNumber);
  const docs = await data<DocumentJson[]>(listDocuments({ orderId: o.id } as never));
  return docs.map((d) => ({
    id: d.id,
    kind: d.kind,
    status: d.status,
    fileName: d.fileName,
    tripNumber: d.tripNumber,
    uploadedBy: d.uploadedByName,
    uploadedVia: d.uploadedVia,
    uploadedAt: d.uploadedAt,
    rejectionReason: d.rejectionReason,
    contentUrl: `/api/documents/${d.id}/content`,
    version: d.version,
  }));
}

export async function reviewDocument(id: string, version: number, accept: boolean, reason?: string): Promise<void> {
  if (accept) await acceptDocument(id, { version } as never);
  else await rejectDocument(id, { reason: reason ?? '', version });
}

export async function recordClientPayment(invoiceNumber: string, v: NewPaymentInput): Promise<Invoice> {
  const inv = await data<InvoiceJson>(getInvoiceByNumber(invoiceNumber));
  await recordPayment({ clientId: inv.clientId, receivedOn: v.receivedOn, amount: { amount: v.amount, currency: inv.total.currency }, reference: v.reference || null });
  return fetchInvoice(invoiceNumber);
}

// ---------------------------------------------------------------- UPDATE 3 features
export async function createBlankOrder(key: string): Promise<{ number: string }> {
  const o = await data<{ number: string }>(
    createOrder(
      { clientId: null, clientReference: null, team: null, currency: null, salesLines: null, lots: null, pickup: null, pickupFrom: null, pickupTo: null, delivery: null, deliveryFrom: null, deliveryTo: null, notes: null },
      idem(key),
    ),
  );
  return { number: o.number };
}

export async function fetchClients(q: string): Promise<Party[]> {
  const rows = await data<{ id: string; name: string; city: string | null; isBlocked: boolean }[]>(listParties({ search: q || undefined, kind: 'client' } as never));
  return rows.map((p) => ({ id: p.id, name: p.name, city: p.city, blocked: p.isBlocked }));
}

export async function fetchOrderDocumentStatus(orderNumber: string): Promise<LegDocuments[]> {
  const o = await orderByNumber(orderNumber);
  return (await data<{ legs: LegDocuments[] }>(getOrderDocumentStatus(o.id))).legs;
}

interface ProcessJson { state: OrderProcess['state']; cancellationReason: string | null; steps: { code: string; status: string; at: string; params: Record<string, string> | null }[] }
const toProcess = (p: ProcessJson): OrderProcess => ({
  state: p.state,
  cancellationReason: p.cancellationReason,
  steps: p.steps.map((x) => ({ code: x.code, status: x.status as OrderProcess['steps'][number]['status'], at: x.at, params: { ...(x.params ?? {}) } })),
});

export async function fetchOrderProcess(orderNumber: string): Promise<OrderProcess> {
  const o = await orderByNumber(orderNumber);
  return toProcess(await data<ProcessJson>(getOrderProcess(o.id)));
}

export async function cancelOrder(orderNumber: string, reason: string, key: string): Promise<OrderProcess> {
  const o = await orderByNumber(orderNumber);
  return toProcess(await data<ProcessJson>(cancelOrderApi(o.id, { reason: reason || null }, idem(key))));
}

export async function fetchRevenue(orderNumber: string): Promise<RevenueAllocation[]> {
  const o = await orderByNumber(orderNumber);
  return data<RevenueAllocation[]>(listRevenueAllocations(o.id));
}

export async function computeRevenue(orderNumber: string, rule: RevenueRule, directAmount: string | null, apply: boolean): Promise<RevenueAllocation[]> {
  const o = await orderByNumber(orderNumber);
  return data<RevenueAllocation[]>(computeRevenueAllocations(o.id, { rule, directAmount, apply }));
}

export async function setRevenue(orderNumber: string, rows: { tripId: string | null; amount: string }[]): Promise<RevenueAllocation[]> {
  const o = await orderByNumber(orderNumber);
  return data<RevenueAllocation[]>(setRevenueAllocations(o.id, { allocations: rows }));
}

export async function updateLegDistance(legId: string, distanceKm: number | null): Promise<void> {
  await updateLeg(legId, { distanceKm });
}

export async function linkIncomingInvoice(tripNumber: string, v: IncomingInvoiceInput): Promise<Settlement> {
  const sid = await settlementIdByTrip(tripNumber);
  let documentId: string | null = null;
  if (v.file) {
    const tripId = await tripIdByNumber(tripNumber);
    documentId = (await data<{ id: string }>(uploadDocument({ file: v.file, kind: 'incomingInvoice', tripId }))).id;
  }
  await linkSettlementIncomingInvoice(sid, {
    costId: v.costId ?? null,
    documentId,
    invoiceNumber: v.invoiceNumber || null,
    amount: v.amount || null,
    currency: v.currency || null,
    reason: v.reason || null,
    supplierId: null,
  });
  return fetchSettlement(tripNumber);
}

export async function fetchTaxRates(): Promise<TaxRate[]> {
  return data<TaxRate[]>(listTaxRates());
}

export async function saveTaxRate(rate: Omit<TaxRate, 'version'> & { version: number | null }, isNew: boolean): Promise<TaxRate> {
  return data<TaxRate>(isNew ? createTaxRate(rate) : updateTaxRate(rate.code, rate));
}

export async function fetchIssuer(): Promise<IssuerProfile> {
  return data<IssuerProfile>(getIssuerProfile());
}

export async function saveIssuer(p: IssuerProfile): Promise<IssuerProfile> {
  return data<IssuerProfile>(updateIssuerProfile(p));
}
