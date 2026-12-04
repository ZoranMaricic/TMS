/**
 * Mock list data for the Orders / Trips / Today screens. Shapes match the enriched backend lists
 * (see frontend-api-contract.md · "elevacija" request). Demo day: 2026-12-01 (Belgrade).
 */
import type { Assignee, NotificationItem, OrderListItem, SavedView, TripListItem, Urgency, WeeklyResult } from '../types';
import { bg, eur } from './db';

const msg = (code: string, params: Record<string, string> = {}) => ({ code, params });
const D0 = '2026-12-01';
const D1 = '2026-12-02';
const D2 = '2026-12-03';
const DM1 = '2026-11-30';

export const assignees: Assignee[] = [
  { id: 'u-sales', name: 'J. Marković' },
  { id: 'u-sales-2', name: 'N. Ilić' },
  { id: 'u-dispatch', name: 'D. Stanković' },
];
const [jm, ni, ds] = assignees as [Assignee, Assignee, Assignee];

type Row = Partial<Omit<OrderListItem, 'client'>> & Pick<OrderListItem, 'number' | 'status' | 'route'> & { client: string; sale: string | null };
const clients: Record<string, string> = {
  'Alfa Trade d.o.o.': '01937a00-0000-7000-8000-000000000201',
  'Beta Logistika d.o.o.': '01937a00-0000-7000-8000-000000000202',
  'Gama Agro d.o.o.': '01937a00-0000-7000-8000-000000000203',
  'Delta Metal a.d.': '01937a00-0000-7000-8000-000000000204',
};

const rows: Row[] = [
  {
    number: 'N-2026-0191', client: 'Alfa Trade d.o.o.', status: 'active', route: ['Beograd', 'Niš'], originCountry: 'RS', destinationCountry: 'RS', distanceKm: 237,
    loadingFrom: bg(D1, '09:30'), unloadingTo: bg(D1, '13:00'), toCashState: 'started', tripNumbers: ['T-0415'], documents: { done: 0, total: 2 },
    problem: msg('trip_plan_conflict', { trip: 'T-0415' }), problemUrgency: 'urgent', owner: jm, transportMode: 'domestic', realization: 'own', invoicing: 'notReady', payment: null, pallets: 4, massKg: 1800, sale: '420.00',
  },
  {
    number: 'N-2026-0190', client: 'Beta Logistika d.o.o.', status: 'active', route: ['Pančevo', 'Niš'], originCountry: 'RS', destinationCountry: 'RS', distanceKm: 250,
    loadingFrom: bg(D1, '08:00'), unloadingTo: bg(D1, '14:00'), toCashState: 'started', tripNumbers: ['T-0415'], documents: { done: 0, total: 2 },
    problem: msg('segment_mass_exceeded', { segment: 'Pančevo → Niš', trip: 'T-0415' }), problemUrgency: 'urgent', owner: ni, transportMode: 'domestic', realization: 'own', invoicing: 'notReady', payment: null, pallets: 6, massKg: null, sale: '510.00',
  },
  {
    number: 'N-2026-0187', client: 'Gama Agro d.o.o.', status: 'active', route: ['Beograd', 'Niš'], originCountry: 'RS', destinationCountry: 'RS', distanceKm: 237,
    loadingFrom: bg(D1, '07:00'), unloadingTo: bg(D1, '15:00'), toCashState: 'started', tripNumbers: [], documents: { done: 0, total: 2 },
    problem: msg('goods_awaiting_planning', { order: 'N-2026-0187' }), problemUrgency: 'today', owner: jm, transportMode: 'domestic', realization: 'own', invoicing: 'notReady', payment: null, pallets: 8, massKg: 3200, sale: '640.00',
  },
  {
    number: 'N-2026-0184', client: 'Alfa Trade d.o.o.', status: 'active', route: ['Beograd', 'Niš', 'Plovdiv'], originCountry: 'RS', destinationCountry: 'BG', distanceKm: 570,
    loadingFrom: bg(DM1, '07:00'), unloadingTo: bg(D0, '18:30'), toCashState: 'planned', tripNumbers: ['T-0410', 'T-0412'], documents: { done: 3, total: 4 },
    problem: null, problemUrgency: null, owner: jm, transportMode: 'export', realization: 'mixed', invoicing: 'awaitingDocuments', payment: null, pallets: 12, massKg: 9600, sale: '1240.00',
  },
  {
    number: 'N-2026-0188', client: 'Delta Metal a.d.', status: 'active', route: ['Subotica', 'Budimpešta'], originCountry: 'RS', destinationCountry: 'HU', distanceKm: 215,
    loadingFrom: bg(D0, '08:30'), unloadingTo: bg(D0, '15:30'), toCashState: 'planned', tripNumbers: ['T-0409'], documents: { done: 1, total: 3 },
    problem: msg('driver_plan_not_acknowledged', { trip: 'T-0409', driver: 'M. Petrović' }), problemUrgency: 'today', owner: ni, transportMode: 'export', realization: 'own', invoicing: 'notReady', payment: null, pallets: 10, massKg: 7400, sale: '880.00',
  },
  {
    number: 'N-2026-0186', client: 'Beta Logistika d.o.o.', status: 'active', route: ['Novi Sad', 'Beograd'], originCountry: 'RS', destinationCountry: 'RS', distanceKm: 95,
    loadingFrom: bg(D0, '10:00'), unloadingTo: bg(D0, '13:00'), toCashState: 'planned', tripNumbers: ['T-0411'], documents: { done: 1, total: 2 },
    problem: null, problemUrgency: null, owner: ds, transportMode: 'domestic', realization: 'own', invoicing: 'notReady', payment: null, pallets: 5, massKg: 2100, sale: '260.00',
  },
  {
    number: 'N-2026-0185', client: 'Gama Agro d.o.o.', status: 'active', route: ['Šabac', 'Temišvar'], originCountry: 'RS', destinationCountry: 'RO', distanceKm: 210,
    loadingFrom: bg(D2, '06:30'), unloadingTo: bg(D2, '16:00'), toCashState: 'started', tripNumbers: [], documents: { done: 0, total: 2 },
    problem: null, problemUrgency: null, owner: jm, transportMode: 'export', realization: 'subcontracted', invoicing: 'notReady', payment: null, pallets: 26, massKg: 20000, sale: '540.00',
  },
  {
    number: 'N-2026-0179', client: 'Alfa Trade d.o.o.', status: 'active', route: ['Beograd', 'Kragujevac'], originCountry: 'RS', destinationCountry: 'RS', distanceKm: 140,
    loadingFrom: bg('2026-11-28', '07:00'), unloadingTo: bg('2026-11-28', '12:20'), toCashState: 'delivered', tripNumbers: ['T-0398'], documents: { done: 1, total: 2 },
    problem: msg('documents_missing', { order: 'N-2026-0179', kinds: 'pod', legs: '1' }), problemUrgency: 'watch', owner: jm, transportMode: 'domestic', realization: 'own', invoicing: 'awaitingDocuments', payment: null, pallets: 6, massKg: 2600, sale: '380.00',
  },
  {
    number: 'N-2026-0176', client: 'Delta Metal a.d.', status: 'completed', route: ['Smederevo', 'Linz'], originCountry: 'RS', destinationCountry: 'AT', distanceKm: 690,
    loadingFrom: bg('2026-11-24', '08:00'), unloadingTo: bg('2026-11-25', '12:00'), toCashState: 'invoiced', tripNumbers: ['T-0392'], documents: { done: 3, total: 3 },
    problem: msg('invoice_overdue', { invoice: 'F-2026-0098' }), problemUrgency: 'watch', owner: ni, transportMode: 'export', realization: 'subcontracted', invoicing: 'invoiced', payment: 'overdue', pallets: 6, massKg: 24000, sale: '1240.00',
  },
  {
    number: 'N-2026-0172', client: 'Gama Agro d.o.o.', status: 'completed', route: ['Zrenjanin', 'Beč'], originCountry: 'RS', destinationCountry: 'AT', distanceKm: 520,
    loadingFrom: bg('2026-11-20', '08:00'), unloadingTo: bg('2026-11-21', '09:00'), toCashState: 'paid', tripNumbers: ['T-0388'], documents: { done: 4, total: 4 },
    problem: null, problemUrgency: null, owner: jm, transportMode: 'export', realization: 'subcontracted', invoicing: 'invoiced', payment: 'paid', pallets: 28, massKg: 13400, sale: '1420.00',
  },
  {
    number: 'N-2026-0170', client: 'Beta Logistika d.o.o.', status: 'completed', route: ['Beograd', 'Novi Sad'], originCountry: 'RS', destinationCountry: 'RS', distanceKm: 95,
    loadingFrom: bg('2026-11-19', '07:00'), unloadingTo: bg('2026-11-19', '11:00'), toCashState: 'invoiced', tripNumbers: ['T-0386'], documents: { done: 2, total: 2 },
    problem: null, problemUrgency: null, owner: ds, transportMode: 'domestic', realization: 'own', invoicing: 'invoiced', payment: 'partiallyPaid', pallets: 4, massKg: 1500, sale: '210.00',
  },
  {
    number: 'N-2026-0192', client: 'Alfa Trade d.o.o.', status: 'draft', route: ['Beograd', 'Zagreb'], originCountry: 'RS', destinationCountry: 'HR', distanceKm: 395,
    loadingFrom: bg('2026-12-04', '08:00'), unloadingTo: bg('2026-12-05', '10:00'), toCashState: null, tripNumbers: [], documents: null,
    problem: null, problemUrgency: null, owner: jm, transportMode: 'export', realization: null, invoicing: null, payment: null, pallets: 18, massKg: 9800, sale: null,
  },
  {
    number: 'N-2026-0169', client: 'Delta Metal a.d.', status: 'cancelled', route: ['Niš', 'Skoplje'], originCountry: 'RS', destinationCountry: 'MK', distanceKm: 210,
    loadingFrom: bg('2026-11-18', '07:00'), unloadingTo: bg('2026-11-18', '15:00'), toCashState: 'cancelled', tripNumbers: [], documents: null,
    problem: null, problemUrgency: null, owner: ni, transportMode: 'export', realization: 'own', invoicing: null, payment: null, pallets: 8, massKg: 4000, sale: '480.00',
  },
];

export function mockOrders(): OrderListItem[] {
  return rows.map((r, i) => ({
    id: `o-${r.number}`,
    number: r.number,
    status: r.status,
    client: { id: clients[r.client]!, name: r.client },
    route: r.route,
    originCountry: r.originCountry ?? null,
    destinationCountry: r.destinationCountry ?? null,
    distanceKm: r.distanceKm ?? null,
    loadingFrom: r.loadingFrom ?? null,
    unloadingTo: r.unloadingTo ?? null,
    toCashState: r.toCashState ?? null,
    tripNumbers: r.tripNumbers ?? [],
    documents: r.documents ?? null,
    problem: r.problem ?? null,
    problemUrgency: (r.problemUrgency ?? null) as Urgency | null,
    owner: r.owner ?? null,
    team: 'Dispečing Beograd',
    transportMode: r.transportMode ?? null,
    realization: r.realization ?? null,
    invoicing: r.invoicing ?? null,
    payment: r.payment ?? null,
    pallets: r.pallets ?? 0,
    massKg: r.massKg ?? null,
    sales: eur(r.sale ?? '0.00'),
    createdAt: bg('2026-11-15', `${String(8 + (i % 9)).padStart(2, '0')}:00`),
    version: 1,
  }));
}

type TRow = Pick<TripListItem, 'number' | 'carrierType' | 'planState' | 'executionState' | 'route'> & Partial<TripListItem>;
const tripRows: TRow[] = [
  {
    number: 'T-0409', carrierType: 'own', planState: 'confirmed', executionState: 'notStarted', route: 'Subotica → Budimpešta', planDate: D0,
    vehicle: 'NS-456-BB', trailer: 'NS-118-PK', driver: 'M. Petrović', plannedStart: bg(D0, '08:30'), plannedEnd: bg(D0, '15:30'), driverMustAcknowledge: true,
    orderNumbers: ['N-2026-0188'], problem: msg('driver_plan_not_acknowledged', { trip: 'T-0409', driver: 'M. Petrović' }), problemUrgency: 'today',
    now: msg('trip_now_not_started'), next: msg('trip_next_stop', { stopKind: 'loading', place: 'Subotica', plannedArrival: bg(D0, '08:30') }),
  },
  {
    number: 'T-0410', carrierType: 'own', planState: 'confirmed', executionState: 'completed', route: 'Beograd → Niš', planDate: DM1,
    vehicle: 'BG-245-ML', driver: 'S. Ilić', plannedStart: bg(DM1, '07:00'), plannedEnd: bg(DM1, '11:00'), orderNumbers: ['N-2026-0184'],
    now: msg('trip_now_completed', { at: bg(DM1, '11:05') }), next: null,
  },
  {
    number: 'T-0411', carrierType: 'own', planState: 'confirmed', executionState: 'inProgress', route: 'Novi Sad → Beograd', planDate: D0,
    vehicle: 'NS-042-AT', driver: 'S. Nikolić', plannedStart: bg(D0, '10:00'), plannedEnd: bg(D0, '13:00'), orderNumbers: ['N-2026-0186'],
    now: msg('trip_now_at_stop', { stopKind: 'loading', place: 'Novi Sad', since: bg(D0, '07:40') }), next: msg('trip_next_stop', { stopKind: 'unloading', place: 'Beograd', plannedArrival: bg(D0, '13:00') }),
  },
  {
    number: 'T-0412', carrierType: 'subcontracted', planState: 'confirmed', executionState: 'inProgress', route: 'Niš → Plovdiv', planDate: D0,
    subcontractor: '[Prevoznik]', vehicle: 'PB-3318-KM', plannedStart: bg(D0, '07:00'), plannedEnd: bg(D0, '18:30'), eta: bg(D0, '18:30'), orderNumbers: ['N-2026-0184'],
    now: msg('trip_now_driving', { from: 'Niš', to: 'Plovdiv', since: bg(D0, '11:20') }), next: msg('trip_next_stop', { stopKind: 'unloading', place: 'Plovdiv', eta: bg(D0, '18:30') }),
  },
  {
    number: 'T-0415', carrierType: 'own', planState: 'conflict', executionState: 'notStarted', route: 'Beograd → Pančevo → Niš', planDate: D1,
    vehicle: 'BG-123-AA', driver: 'M. Petrović', plannedStart: bg(D1, '08:00'), plannedEnd: bg(D1, '14:00'), conflictCodes: ['resource_conflict', 'segment_mass_exceeded'],
    orderNumbers: ['N-2026-0191', 'N-2026-0190'], problem: msg('trip_plan_conflict', { trip: 'T-0415' }), problemUrgency: 'urgent',
    now: msg('trip_now_not_started'), next: msg('trip_next_stop', { stopKind: 'loading', place: 'Beograd', plannedArrival: bg(D1, '08:00') }),
  },
  {
    number: 'T-0416', carrierType: 'own', planState: 'draft', executionState: 'notStarted', route: '—', planDate: D1,
    vehicle: 'KG-789-CC', driver: 'S. Ilić', orderNumbers: [], now: msg('trip_now_not_started'), next: null,
  },
  {
    number: 'T-0398', carrierType: 'own', planState: 'confirmed', executionState: 'completed', route: 'Beograd → Kragujevac', planDate: '2026-11-28',
    vehicle: 'BG-123-AA', driver: 'M. Petrović', plannedStart: bg('2026-11-28', '07:00'), plannedEnd: bg('2026-11-28', '12:20'), orderNumbers: ['N-2026-0179'],
    problem: msg('documents_missing', { order: 'N-2026-0179', kinds: 'pod', legs: '1' }), problemUrgency: 'watch', now: msg('trip_now_completed', { at: bg('2026-11-28', '12:20') }), next: null,
  },
  {
    number: 'T-0417', carrierType: 'subcontracted', planState: 'validated', executionState: 'notStarted', route: 'Šabac → Temišvar', planDate: D2,
    subcontractor: null, plannedStart: bg(D2, '06:30'), plannedEnd: bg(D2, '16:00'), orderNumbers: ['N-2026-0185'],
    problem: msg('carrier_not_assigned', { trip: 'T-0417' }), problemUrgency: 'today', now: msg('trip_now_not_started'), next: msg('trip_next_stop', { stopKind: 'loading', place: 'Šabac', plannedArrival: bg(D2, '06:30') }),
  },
];

export function mockTrips(): TripListItem[] {
  return tripRows.map((r) => ({
    id: r.number,
    number: r.number,
    planDate: r.planDate ?? D0,
    carrierType: r.carrierType,
    vehicle: r.vehicle ?? null,
    trailer: r.trailer ?? null,
    driver: r.driver ?? null,
    subcontractor: r.subcontractor ?? null,
    planState: r.planState,
    executionState: r.executionState,
    route: r.route,
    stopsCount: r.route.split('→').length,
    maxPallets: 12,
    capacityPallets: 13,
    plannedStart: r.plannedStart ?? null,
    plannedEnd: r.plannedEnd ?? null,
    eta: r.eta ?? null,
    driverMustAcknowledge: r.driverMustAcknowledge ?? false,
    conflictCodes: r.conflictCodes ?? [],
    orderNumbers: r.orderNumbers ?? [],
    problem: r.problem ?? null,
    problemUrgency: r.problemUrgency ?? null,
    now: r.now ?? null,
    next: r.next ?? null,
  }));
}

export const mockWeeks: WeeklyResult[] = [
  { weekStart: '2026-11-09', weekEnd: '2026-11-15', revenue: eur('1050.00'), cost: eur('820.00'), costIsActual: true, trips: 3 },
  { weekStart: '2026-11-16', weekEnd: '2026-11-22', revenue: eur('3640.00'), cost: eur('2410.00'), costIsActual: true, trips: 6 },
  { weekStart: '2026-11-23', weekEnd: '2026-11-29', revenue: eur('2860.00'), cost: eur('1980.00'), costIsActual: false, trips: 5 },
  { weekStart: '2026-11-30', weekEnd: '2026-12-06', revenue: eur('3130.00'), cost: eur('2240.00'), costIsActual: false, trips: 6 },
];

export function mockNotifications(): NotificationItem[] {
  return [
    { id: 'n-1', message: msg('notify_plan_rejected', { trip: 'T-0415', problems: 'segment_mass_exceeded' }), category: 'plan', urgency: 'urgent', at: bg(D0, '09:12'), read: false, target: { type: 'trip', number: 'T-0415' } },
    { id: 'n-2', message: msg('notify_document_submitted', { kind: 'pod', order: 'N-2026-0179', uploadedBy: 'M. Petrović', via: 'driver' }), category: 'documents', urgency: 'today', at: bg(D0, '08:40'), read: false, target: { type: 'order', number: 'N-2026-0179' } },
    { id: 'n-3', message: msg('notify_driver_acknowledged', { trip: 'T-0411', driver: 'S. Nikolić', version: '2' }), category: 'plan', urgency: 'watch', at: bg(D0, '08:05'), read: false, target: { type: 'trip', number: 'T-0411' } },
    { id: 'n-4', message: msg('notify_plan_confirmed', { trip: 'T-0412', version: '3' }), category: 'plan', urgency: 'today', at: bg(DM1, '16:30'), read: true, target: { type: 'trip', number: 'T-0412' } },
    { id: 'n-5', message: msg('notify_payment_received', { payment: 'U-2026-0044', invoice: 'F-2026-0101', amount: '120.00', currency: 'EUR' }), category: 'money', urgency: 'watch', at: bg(DM1, '11:00'), read: true, target: { type: 'invoice', number: 'F-2026-0101' } },
    { id: 'n-6', message: msg('notify_invoice_overdue', { invoice: 'F-2026-0098', client: '[Klijent]', open: '620.00', currency: 'EUR' }), category: 'money', urgency: 'watch', at: bg(DM1, '07:00'), read: true, target: { type: 'invoice', number: 'F-2026-0098' } },
  ];
}

export function mockViews(): SavedView[] {
  return [
    {
      id: 'v-team-problems', screen: 'orders', name: 'Problemi ove nedelje', shared: true, owner: ni, mine: false,
      state: { quick: 'problem', columns: ['order', 'route', 'dates', 'status', 'execution', 'problem', 'sales'] }, updatedAt: bg(DM1, '09:00'),
    },
  ];
}
