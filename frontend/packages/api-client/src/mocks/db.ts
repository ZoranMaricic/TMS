/**
 * In-memory mock database with realistic data taken from the designs
 * (Primer firma d.o.o., N-2026-0184, T-0415, BG-123-AA, F-2026-0104 …).
 * "Today" in the mocks is Tuesday 1 December 2026, Europe/Belgrade (UTC+1).
 */
import { computeSegmentLoads } from '../domain/capacity';
import type {
  DispatchPlan,
  DriverStop,
  DriverTrip,
  DriverTripCard,
  Inquiry,
  Invoice,
  InvoiceDraft,
  Lot,
  Me,
  Money,
  OrderDetail,
  IssuerProfile,
  OrderDocument,
  OrderDraft,
  OrderProcess,
  PlatformTenant,
  RevenueAllocation,
  TaxRate,
  PlanProblem,
  Resource,
  ResourceBlock,
  Settlement,
  Trip,
  TripStop,
} from '../types';

export const eur = (amount: string): Money => ({ amount, currency: 'EUR' });
/** Local Belgrade time (UTC+1 in winter) → ISO UTC. */
export const bg = (date: string, time: string) => new Date(`${date}T${time}:00+01:00`).toISOString();

const clone = <T>(v: T): T => structuredClone(v);

// ---------------------------------------------------------------- access
const me: Me = {
  user: { id: 'u-ana', name: 'Ana Marković', role: 'dispatcher' },
  tenant: { name: 'Primer firma d.o.o.', host: 'firma.tms.example' },
  team: 'Dispečing Beograd',
  permissions: ['sales.read', 'sales.write', 'orders.assign', 'dispatch.read', 'dispatch.write', 'finance.read', 'finance.write', 'partners.manage', 'users.manage'],
};

// ---------------------------------------------------------------- sales
const inquiry: Inquiry = {
  number: 'U-0093',
  receivedAt: bg('2026-11-20', '09:12'),
  salesperson: 'S. Jovanović',
  client: { id: 'p-klijent', name: '[Klijent]' },
  origin: 'Beograd',
  destination: 'Plovdiv',
  pallets: 12,
  weightKg: '7200',
  loadingWindow: { from: bg('2026-11-30', '08:00'), to: bg('2026-11-30', '10:00') },
  unloadingBy: bg('2026-12-01', '18:00'),
  specialRequirements: [],
  clientNote: 'Moguć pretovar u Nišu.',
  quote: {
    number: 'P-0211',
    versions: [
      {
        version: 1,
        status: 'rejected',
        decidedAt: bg('2026-11-22', '11:00'),
        lines: [
          { kind: 'transport', params: { from: 'Beograd', to: 'Plovdiv' }, quantity: { value: '12', unit: 'pallet' }, price: eur('1320.00') },
          { kind: 'transshipment', params: { place: 'Niš' }, quantity: { value: '1', unit: 'piece' }, price: eur('40.00') },
        ],
        total: eur('1360.00'),
        validUntil: bg('2026-11-25', '23:59'),
        advance: { percent: 50, due: 'beforeLoading' },
      },
      {
        version: 2,
        status: 'accepted',
        decidedAt: bg('2026-11-24', '10:30'),
        lines: [
          { kind: 'transport', params: { from: 'Beograd', to: 'Plovdiv' }, quantity: { value: '12', unit: 'pallet' }, price: eur('1200.00') },
          { kind: 'transshipment', params: { place: 'Niš' }, quantity: { value: '1', unit: 'piece' }, price: eur('40.00') },
        ],
        total: eur('1240.00'),
        validUntil: bg('2026-11-28', '23:59'),
        advance: { percent: 50, due: 'beforeLoading' },
      },
    ],
  },
  createdOrder: null,
};

const orderDraft: OrderDraft = {
  number: 'N-2026-0184',
  version: 1,
  status: 'draft',
  savedAt: bg('2026-12-01', '10:00'),
  quote: { number: 'P-0211', version: 2 },
  client: { id: 'p-klijent', name: '[Klijent]' },
  currency: 'EUR',
  salesLocked: true,
  clientReference: '[REF]',
  team: 'Dispečing Beograd',
  salesLines: [
    { kind: 'transport', amount: eur('1200.00') },
    { kind: 'transshipment', amount: eur('40.00') },
  ],
  salesTotal: eur('1240.00'),
  shipments: [{ description: 'Ambalaža na paletama', pallets: 12, weightKg: '7200', ldm: null }],
  loading: { place: 'Beograd, [adresa]', window: { from: bg('2026-11-30', '08:00'), to: bg('2026-11-30', '10:00') } },
  unloading: { place: 'Plovdiv, [adresa]', window: null },
};

// ---------------------------------------------------------------- orders
const order0184: OrderDetail = {
  number: 'N-2026-0184',
  version: 7,
  status: 'active',
  client: { id: 'p-klijent', name: '[Klijent]' },
  route: ['Beograd', 'Niš', 'Plovdiv'],
  cargo: { lot: 'L-1', pallets: 12, weightKg: '7200' },
  quote: { number: 'P-0211', version: 2 },
  flow: {
    plan: { state: 'done', trips: 2, legs: 2, version: 4 },
    execution: { state: 'progress', completedLegs: 1, totalLegs: 2, activeLeg: 2 },
    documents: { state: 'problem', accepted: 1, required: 2, missing: ['POD'], acceptedTypes: ['CMR'] },
    billing: { state: 'partial', paid: eur('620.00'), total: eur('1240.00'), stage: 'advance' },
  },
  points: [
    { place: 'Beograd', event: 'loading', at: bg('2026-11-30', '08:10'), estimated: false, reached: true },
    { place: 'Niš', event: 'transshipment', at: bg('2026-11-30', '15:40'), estimated: false, reached: true },
    { place: 'Plovdiv', event: 'unloading', at: bg('2026-12-01', '18:30'), estimated: true, reached: false },
  ],
  legs: [
    { id: 'leg-0184-1', distanceKm: 240, index: 1, tripNumber: 'T-0410', status: 'done', progress: 1, carrier: { type: 'own', vehicle: 'BG-123-AA', driver: 'M. Petrović' } },
    { id: 'leg-0184-2', distanceKm: 330, index: 2, tripNumber: 'T-0412', status: 'inProgress', progress: 0.55, carrier: { type: 'subcontracted', name: '[Prevoznik]', confirmed: true } },
  ],
  finance: {
    sales: { money: eur('1240.00'), source: 'contracted', parts: ['300', '900', '40'] },
    costs: {
      money: eur('940.00'),
      parts: [
        { source: 'actual', amount: '200' },
        { source: 'contracted', amount: '720' },
        { source: 'estimate', amount: '20' },
      ],
    },
    contribution: { money: eur('300.00'), includesEstimate: eur('20.00') },
    billing: [
      { kind: 'proforma', number: 'PF-0044', date: bg('2026-11-25', '10:00'), amount: eur('620.00'), open: null },
      { kind: 'advanceReceived', number: 'AF-0031', date: bg('2026-11-27', '10:00'), amount: eur('620.00'), open: eur('620.00') },
    ],
  },
  history: [
    { id: 'h5', code: 'stop_work_done', params: { stopKind: 'loading', city: 'Niš', leg: '2', trip: 'T-0412' }, actorName: 'Ana Marković', actorKind: 'dispatcherManual', at: bg('2026-12-01', '07:55') },
    { id: 'h4', code: 'document_accepted', params: { kind: 'cmr' }, actorName: 'J. Ilić', actorKind: 'user', at: bg('2026-11-30', '17:02') },
    { id: 'h3', code: 'stop_work_done', params: { stopKind: 'unloading', city: 'Niš', leg: '1', trip: 'T-0410' }, actorName: 'M. Petrović', actorKind: 'driver', at: bg('2026-11-30', '15:40'), receivedAt: bg('2026-11-30', '15:41') },
    { id: 'h2', code: 'plan_confirmed', params: { trip: 'T-0412', version: '4', reason: 'zamena prevoznika' }, actorName: 'Ana Marković', actorKind: 'user', at: bg('2026-11-29', '12:00') },
    { id: 'h1', code: 'order_handed_over', params: { order: 'N-2026-0184' }, actorName: 'S. Jovanović', actorKind: 'user', at: bg('2026-11-24', '14:00') },
  ],
  invoiceBlockers: [{ code: 'missingPod', leg: 2 }],
  counts: { trips: 2, documents: 2 },
  settlementTrip: 'T-0412',
  flowMessages: {
    plan: { code: 'plan_confirmed', params: { version: '4' } },
    execution: { code: 'execution_in_transit', params: { leg: '2', legs: '2' } },
    documents: { code: 'documents_missing', params: { accepted: '1', required: '4', kinds: 'pod', legs: '2' } },
    billing: { code: 'billing_advance_received', params: { received: '620.00', total: '1240.00', currency: 'EUR' } },
  },
};

const order0179: OrderDetail = {
  ...clone(order0184),
  number: 'N-2026-0179',
  route: ['Novi Sad', 'Sofija'],
  cargo: { lot: 'L-1', pallets: 10, weightKg: '6100' },
  quote: { number: 'P-0204', version: 1 },
  flow: {
    plan: { state: 'done', trips: 1, legs: 1, version: 2 },
    execution: { state: 'done', completedLegs: 1, totalLegs: 1, activeLeg: null },
    documents: { state: 'problem', accepted: 1, required: 2, missing: ['POD'], acceptedTypes: ['CMR'] },
    billing: { state: 'notStarted', paid: eur('0.00'), total: eur('980.00'), stage: 'none' },
  },
  points: [
    { place: 'Novi Sad', event: 'loading', at: bg('2026-11-27', '07:30'), estimated: false, reached: true },
    { place: 'Sofija', event: 'unloading', at: bg('2026-11-28', '13:20'), estimated: false, reached: true },
  ],
  legs: [{ index: 1, tripNumber: 'T-0401', status: 'done', progress: 1, carrier: { type: 'own', vehicle: 'NS-456-BB', driver: 'D. Nikolić' } }],
  finance: null,
  history: [
    { id: 'h2', code: 'document_accepted', params: { kind: 'cmr' }, actorName: 'J. Ilić', actorKind: 'user', at: bg('2026-11-28', '16:00') },
    { id: 'h1', code: 'order_handed_over', params: { order: 'N-2026-0179' }, actorName: 'S. Jovanović', actorKind: 'user', at: bg('2026-11-21', '14:00') },
  ],
  invoiceBlockers: [{ code: 'missingPod', leg: 1 }],
  counts: { trips: 1, documents: 1 },
  settlementTrip: null,
  flowMessages: {
    plan: { code: 'plan_confirmed', params: { version: '2' } },
    execution: { code: 'execution_delivered', params: { at: '2026-11-28T12:20:00Z' } },
    documents: { code: 'documents_missing', params: { accepted: '1', required: '2', kinds: 'pod', legs: '1' } },
    billing: { code: 'billing_not_invoiced', params: { received: '0.00', total: '980.00', currency: 'EUR' } },
  },
};

const order0187: OrderDetail = {
  ...clone(order0184),
  number: 'N-2026-0187',
  route: ['Beograd', 'Niš'],
  cargo: { lot: 'L-1', pallets: 8, weightKg: '4800' },
  quote: { number: 'P-0215', version: 1 },
  flow: {
    plan: { state: 'draft', trips: 1, legs: 1, version: 3 },
    execution: { state: 'notStarted', completedLegs: 0, totalLegs: 1, activeLeg: null },
    documents: { state: 'notStarted', accepted: 0, required: 2, missing: [], acceptedTypes: [] },
    billing: { state: 'notStarted', paid: eur('0.00'), total: eur('560.00'), stage: 'none' },
  },
  points: [
    { place: 'Beograd', event: 'loading', at: bg('2026-12-02', '08:00'), estimated: true, reached: false },
    { place: 'Niš', event: 'unloading', at: bg('2026-12-02', '14:00'), estimated: true, reached: false },
  ],
  legs: [{ index: 1, tripNumber: 'T-0415', status: 'planned', progress: 0, carrier: { type: 'own', vehicle: 'BG-123-AA', driver: 'M. Petrović' } }],
  finance: null,
  history: [{ id: 'h1', code: 'order_handed_over', params: { order: 'N-2026-0187' }, actorName: 'S. Jovanović', actorKind: 'user', at: bg('2026-11-30', '11:00') }],
  invoiceBlockers: [{ code: 'deliveryNotCompleted' }],
  counts: { trips: 1, documents: 0 },
  settlementTrip: null,
  flowMessages: {
    plan: { code: 'plan_draft_unreserved', params: {} },
    execution: { code: 'execution_not_started', params: {} },
    documents: { code: 'documents_not_started', params: { accepted: '0', required: '2' } },
    billing: { code: 'billing_not_invoiced', params: { received: '0.00', total: '560.00', currency: 'EUR' } },
  },
};

// ---------------------------------------------------------------- dispatch
const PLAN_DATE = '2026-12-02';

const lots: Lot[] = [
  {
    id: 'L-0187',
    orderNumber: 'N-2026-0187',
    pallets: 8,
    weightKg: '4800',
    origin: 'Beograd',
    destination: 'Niš',
    loadingWindow: { from: bg(PLAN_DATE, '08:00'), to: bg(PLAN_DATE, '10:00') },
    adr: false,
    splitFrom: null,
    tripId: 'T-0415',
  },
  {
    id: 'L-0190',
    orderNumber: 'N-2026-0190',
    pallets: 6,
    weightKg: null,
    origin: 'Pančevo',
    destination: 'Niš',
    loadingWindow: { from: bg(PLAN_DATE, '09:30'), to: bg(PLAN_DATE, '11:00') },
    adr: false,
    splitFrom: null,
    tripId: 'T-0415',
  },
  {
    id: 'L-0191',
    orderNumber: 'N-2026-0191',
    pallets: 4,
    weightKg: '2400',
    origin: 'Beograd',
    destination: 'Kragujevac',
    loadingWindow: { from: bg(PLAN_DATE, '10:00'), to: bg(PLAN_DATE, '12:00') },
    adr: false,
    splitFrom: 12,
    tripId: null,
  },
];

const stop = (id: string, type: TripStop['type'], place: string, time: string, lot: Lot, delta: number): TripStop => ({
  id,
  code: '',
  type,
  place,
  at: bg(PLAN_DATE, time),
  lotId: lot.id,
  orderNumber: lot.orderNumber,
  palletsDelta: delta,
});

const trips: Trip[] = [
  {
    id: 'T-0415',
    number: 'T-0415',
    status: 'draft',
    version: 3,
    vehicle: { id: 'v-bg123', plate: 'BG-123-AA' },
    driver: { id: 'd-petrovic', name: 'M. Petrović' },
    carrier: null,
    capacityPallets: 13,
    route: [],
    pallets: 0,
    eta: null,
    window: null,
    driverAcknowledged: false,
    stops: [
      stop('s-a', 'loading', 'Beograd', '08:00', lots[0]!, 8),
      stop('s-b', 'loading', 'Pančevo', '09:30', lots[1]!, 6),
      stop('s-c', 'unloading', 'Niš', '13:00', lots[1]!, -6),
      stop('s-d', 'unloading', 'Niš', '14:00', lots[0]!, -8),
    ],
    problems: [],
  },
  {
    id: 'T-0412',
    number: 'T-0412',
    status: 'inProgress',
    version: 4,
    vehicle: null,
    driver: null,
    carrier: { name: '[Prevoznik]' },
    capacityPallets: 13,
    route: ['Niš', 'Plovdiv'],
    pallets: 12,
    eta: bg(PLAN_DATE, '18:30'),
    window: { from: bg(PLAN_DATE, '07:00'), to: bg(PLAN_DATE, '18:30') },
    driverAcknowledged: true,
    stops: [],
    problems: [],
  },
  {
    id: 'T-0416',
    number: 'T-0416',
    status: 'draft',
    version: 1,
    vehicle: { id: 'v-kg789', plate: 'KG-789-CC' },
    driver: { id: 'd-ilic', name: 'S. Ilić' },
    carrier: null,
    capacityPallets: 13,
    route: [],
    pallets: 0,
    eta: null,
    window: null,
    driverAcknowledged: false,
    stops: [],
    problems: [],
  },
];

interface FixedBlock extends ResourceBlock {
  resourceId: string;
}
const fixedBlocks: FixedBlock[] = [
  { resourceId: 'v-bg123', kind: 'service', from: bg(PLAN_DATE, '08:00'), to: bg(PLAN_DATE, '12:00') },
  { resourceId: 'v-ns456', kind: 'confirmed', from: bg(PLAN_DATE, '16:00'), to: bg(PLAN_DATE, '19:00'), tripNumber: 'T-0418' },
  { resourceId: 'd-nikolic', kind: 'absence', from: bg(PLAN_DATE, '06:00'), to: bg(PLAN_DATE, '20:00') },
];

const resourcesBase: Omit<Resource, 'status' | 'blocks'>[] = [
  { id: 'v-bg123', kind: 'vehicle', name: 'BG-123-AA', capacityPallets: 13, maxKg: 24000 },
  { id: 'v-ns456', kind: 'vehicle', name: 'NS-456-BB', capacityPallets: 13, maxKg: 24000 },
  { id: 'v-kg789', kind: 'vehicle', name: 'KG-789-CC', capacityPallets: 13, maxKg: 18000 },
  { id: 't-p07', kind: 'trailer', name: 'Prikolica P-07', capacityPallets: 13, maxKg: 24000 },
  { id: 'd-petrovic', kind: 'driver', name: 'M. Petrović' },
  { id: 'd-nikolic', kind: 'driver', name: 'D. Nikolić' },
  { id: 'd-ilic', kind: 'driver', name: 'S. Ilić' },
];

// ---------------------------------------------------------------- finance
const settlement: Settlement = {
  tripNumber: 'T-0412',
  status: 'open',
  version: 1,
  route: ['Niš', 'Plovdiv'],
  carrierType: 'subcontracted',
  carrier: '[Prevoznik]',
  orderNumber: 'N-2026-0184',
  completedAt: bg('2026-12-01', '18:40'),
  allocatedSales: { money: eur('900.00'), orderTotal: eur('1240.00'), parts: ['300', '900', '40'] },
  costBasis: { money: eur('720.00'), sources: ['contracted'], incomingInvoicePending: true },
  contribution: eur('180.00'),
  costs: [
    { id: 'c1', description: '[Prevoznik] · leg 2', source: 'contracted', amount: eur('720.00'), allocated: eur('720.00'), directToOrder: false },
    { id: 'c2', description: 'Pretovar Niš', source: 'estimate', amount: eur('20.00'), allocated: null, directToOrder: true },
  ],
  totalAllocated: eur('720.00'),
  unallocated: eur('0.00'),
  incomingInvoice: null,
  readyForInvoicing: true,
};

const invoiceDraft: InvoiceDraft = {
  orderNumber: 'N-2026-0184',
  issuer: { name: 'Primer firma d.o.o.', address: '[adresa]', taxId: '[PIB]' },
  client: { name: '[Klijent]', address: '[adresa]', taxId: '[PIB]' },
  supplyDate: bg('2026-12-01', '12:00'),
  currency: 'EUR',
  lines: [
    { kind: 'transport', params: { from: 'Beograd', to: 'Plovdiv', pallets: 12 }, orderNumber: 'N-2026-0184', net: eur('1200.00') },
    { kind: 'transshipment', params: { place: 'Niš' }, orderNumber: 'N-2026-0184', net: eur('40.00') },
  ],
  netTotal: eur('1240.00'),
  taxBreakdown: [{ taxRateCode: 'exempt_international_transport', kind: 'exempt', percent: 0, legalBasisCode: 'rs_vat_act_art_24_1_7', net: eur('1240.00'), tax: eur('0.00') }],
  taxTotal: eur('0.00'),
  total: eur('1240.00'),
  advances: [{ invoiceNumber: 'AF-0031', paidAt: bg('2026-11-27', '10:00'), amount: eur('620.00') }],
  amountDue: eur('620.00'),
  nextNumber: 'F-2026-0104',
  prerequisites: [
    { code: 'delivered', ok: true, params: { deliveredAt: '2026-12-01T17:40:00Z' } },
    { code: 'documents', ok: true, params: { missing: '', pending: '' } },
    { code: 'not_finalized', ok: true, params: { order: 'N-2026-0184' } },
    { code: 'sales_lines', ok: true, params: { count: '2' } },
  ],
};

const invoices: Record<string, Invoice> = {
  'F-2026-0104': {
    number: 'F-2026-0104',
    orderNumber: 'N-2026-0184',
    client: '[Klijent]',
    total: eur('1240.00'),
    issuedAt: bg('2026-12-01', '12:00'),
    pdfReady: true,
    sentAt: bg('2026-12-01', '12:05'),
    orderClosed: false,
    payments: [
      { kind: 'advance', reference: 'AF-0031', date: bg('2026-11-27', '10:00'), applied: eur('620.00'), remaining: eur('620.00') },
      { kind: 'payment', reference: 'U-0451', date: bg('2026-12-03', '10:00'), applied: eur('400.00'), remaining: eur('220.00') },
    ],
    received: eur('1020.00'),
    open: eur('220.00'),
    clientCredit: eur('0.00'),
    unallocatedPayments: [{ id: 'U-0467', amount: eur('220.00'), client: '[Klijent]', date: bg('2026-12-10', '10:00') }],
  },
  'F-2026-0098': {
    number: 'F-2026-0098',
    orderNumber: 'N-2026-0171',
    client: '[Klijent]',
    total: eur('1240.00'),
    issuedAt: bg('2026-11-13', '12:00'),
    pdfReady: true,
    sentAt: bg('2026-11-13', '12:10'),
    orderClosed: false,
    payments: [{ kind: 'payment', reference: 'U-0440', date: bg('2026-11-20', '10:00'), applied: eur('620.00'), remaining: eur('620.00') }],
    received: eur('620.00'),
    open: eur('620.00'),
    clientCredit: eur('0.00'),
    unallocatedPayments: [{ id: 'U-0472', amount: eur('620.00'), client: '[Klijent]', date: bg('2026-12-01', '09:00') }],
  },
};

// ---------------------------------------------------------------- driver
const driverMe = { name: 'M. Petrović', company: 'Primer firma', dispatcherPhone: '+381 11 000 0000' };

const driverTrips: Record<string, DriverTrip> = {
  'T-0410': {
    id: 'T-0410',
    number: 'T-0410',
    vehicle: 'BG-123-AA',
    startAt: bg('2026-12-01', '06:00'),
    status: 'inProgress',
    stopIndex: 3,
    stopCount: 4,
    nextStop: { id: 'st-3', place: 'Niš', kind: 'unloading', window: { from: bg('2026-12-01', '14:00'), to: bg('2026-12-01', '16:00') } },
    palletsOnBoard: 12,
    currentVersion: 4,
    acknowledgedVersion: 3,
    planChange: { version: 4, reason: 'carrierReplaced' },
    route: ['Beograd', 'Pančevo', 'Niš', 'Leskovac'],
    documentsSent: 1,
    stops: [
      { id: 'st-1', seq: 1, kind: 'loading', place: 'Beograd', window: { from: bg('2026-12-01', '06:00'), to: bg('2026-12-01', '08:00') }, status: 'done' },
      { id: 'st-2', seq: 2, kind: 'loading', place: 'Pančevo', window: { from: bg('2026-12-01', '09:00'), to: bg('2026-12-01', '10:00') }, status: 'done' },
      { id: 'st-3', seq: 3, kind: 'unloading', place: 'Niš', window: { from: bg('2026-12-01', '14:00'), to: bg('2026-12-01', '16:00') }, status: 'current' },
      { id: 'st-4', seq: 4, kind: 'unloading', place: 'Leskovac', window: { from: bg('2026-12-01', '17:00'), to: bg('2026-12-01', '18:30') }, status: 'pending' },
    ],
  },
  'T-0421': {
    id: 'T-0421',
    number: 'T-0421',
    vehicle: 'BG-123-AA',
    startAt: bg('2026-12-02', '07:00'),
    status: 'planned',
    stopIndex: 0,
    stopCount: 3,
    nextStop: { id: 'st-21', place: 'Beograd', kind: 'loading', window: { from: bg('2026-12-02', '07:00'), to: bg('2026-12-02', '08:00') } },
    palletsOnBoard: 0,
    currentVersion: 1,
    acknowledgedVersion: 1,
    planChange: null,
    route: ['Beograd', 'Kragujevac'],
    documentsSent: 0,
    stops: [
      { id: 'st-21', seq: 1, kind: 'loading', place: 'Beograd', window: { from: bg('2026-12-02', '07:00'), to: bg('2026-12-02', '08:00') }, status: 'pending' },
      { id: 'st-22', seq: 2, kind: 'loading', place: 'Beograd', window: { from: bg('2026-12-02', '08:30'), to: bg('2026-12-02', '09:30') }, status: 'pending' },
      { id: 'st-23', seq: 3, kind: 'unloading', place: 'Kragujevac', window: { from: bg('2026-12-02', '12:00'), to: bg('2026-12-02', '14:00') }, status: 'pending' },
    ],
  },
  'T-0398': {
    id: 'T-0398',
    number: 'T-0398',
    vehicle: 'BG-123-AA',
    startAt: bg('2026-11-27', '06:30'),
    status: 'completed',
    stopIndex: 2,
    stopCount: 2,
    nextStop: null,
    palletsOnBoard: 0,
    currentVersion: 2,
    acknowledgedVersion: 2,
    planChange: null,
    route: ['Beograd', 'Novi Sad'],
    documentsSent: 2,
    stops: [
      { id: 'st-31', seq: 1, kind: 'loading', place: 'Beograd', window: { from: bg('2026-11-27', '06:30'), to: bg('2026-11-27', '07:30') }, status: 'done' },
      { id: 'st-32', seq: 2, kind: 'unloading', place: 'Novi Sad', window: { from: bg('2026-11-27', '10:00'), to: bg('2026-11-27', '12:00') }, status: 'done' },
    ],
  },
};

function makeStop(s: DriverTrip['stops'][number], trip: DriverTrip): DriverStop {
  const isNis = s.id === 'st-3';
  return {
    id: s.id,
    tripId: trip.id,
    tripNumber: trip.number,
    seq: s.seq,
    count: trip.stopCount,
    kind: s.kind,
    secondaryKind: isNis ? 'transshipment' : null,
    place: s.place,
    address: isNis ? 'Niš, [adresa skladišta]' : `${s.place}, [adresa]`,
    window: s.window,
    contact: { name: '[ime]', phone: '+381 18 000 000', ramp: isNis ? '4' : '1' },
    navigationUrl: `https://www.google.com/maps/search/?api=1&query=${encodeURIComponent(s.place)}`,
    cargo: { pallets: 12, weightKg: '7200', orderNumber: 'N-2026-0184', handoverTrip: isNis ? 'T-0412' : null },
    instructions: isNis
      ? 'Prijaviti se na portirnici. Palete ostaviti u zoni pretovara, ne razdvajati.'
      : 'Prijaviti se na portirnici i sačekati poziv za rampu.',
    events: s.status === 'done' ? [{ type: 'arrived', at: s.window.from }, { type: s.kind === 'loading' ? 'loadingCompleted' : 'unloadingCompleted', at: s.window.to }, { type: 'departed', at: s.window.to }] : [],
    nextEvent: s.status === 'done' ? null : 'arrived',
    documents: isNis ? [{ type: 'CMR', status: 'received' }] : [],
  };
}

const doc = (id: string, kind: OrderDocument['kind'], status: OrderDocument['status'], trip: string, by: string, at: string): OrderDocument => ({
  id,
  kind,
  status,
  fileName: `${kind}-${trip}.jpg`,
  tripNumber: trip,
  uploadedBy: by,
  uploadedVia: 'driver',
  uploadedAt: at,
  rejectionReason: null,
  contentUrl: `/api/documents/${id}/content`,
  version: 1,
});
const documents: Record<string, OrderDocument[]> = {
  'N-2026-0184': [doc('d-cmr-0184', 'cmr', 'accepted', 'T-0410', 'M. Petrović', bg('2026-11-30', '15:45'))],
  'N-2026-0179': [doc('d-cmr-0179', 'cmr', 'accepted', 'T-0401', 'D. Nikolić', bg('2026-11-28', '13:30'))],
  'N-2026-0187': [],
};

// ---------------------------------------------------------------- state
export interface MockState {
  documents: Record<string, OrderDocument[]>;
  me: Me;
  inquiry: Inquiry;
  /** Order drafts by number (the seeded one plus blank drafts created with N). */
  drafts: Record<string, OrderDraft>;
  nextOrder: number;
  processes: Record<string, OrderProcess>;
  revenue: Record<string, RevenueAllocation[]>;
  legDistances: Record<string, number | null>;
  taxRates: TaxRate[];
  issuer: IssuerProfile;
  tenants: PlatformTenant[];
  orders: Record<string, OrderDetail>;
  plan: { lots: Lot[]; trips: Trip[] };
  settlement: Settlement;
  invoiceDraft: InvoiceDraft;
  invoices: Record<string, Invoice>;
  driverMe: typeof driverMe;
  driverTrips: Record<string, DriverTrip>;
  driverStops: Record<string, DriverStop>;
  idempotency: Map<string, { status: number; body: unknown }>;
  issuedFinal: boolean;
  /** Set by POST /api/auth/logout; /api/auth/me answers 401 until the next sign-in. */
  signedOut: boolean;
}

function initial(): MockState {
  const dt = clone(driverTrips);
  const stops: Record<string, DriverStop> = {};
  for (const t of Object.values(dt)) for (const s of t.stops) stops[s.id] = makeStop(s, t);
  return {
    me: clone(me),
    documents: clone(documents),
    inquiry: clone(inquiry),
    drafts: { [orderDraft.number]: clone(orderDraft) },
    nextOrder: 192,
    processes: {
      'N-2026-0184': {
        state: 'planned',
        cancellationReason: null,
        steps: [
          { code: 'order_handed_over', status: 'done', at: bg('2026-11-24', '14:00'), params: {} },
          { code: 'plan_confirmed', status: 'done', at: bg('2026-11-29', '12:00'), params: { trip: 'T-0412', version: '4' } },
        ],
      },
    },
    revenue: {
      'N-2026-0184': [
        { tripId: 'T-0410', tripNumber: 'T-0410', amount: eur('300.00') },
        { tripId: 'T-0412', tripNumber: 'T-0412', amount: eur('900.00') },
        { tripId: null, tripNumber: null, amount: eur('40.00') },
      ],
    },
    legDistances: { 'leg-0184-1': 240, 'leg-0184-2': 330 },
    taxRates: [
      { code: 'vat_standard', kind: 'standard', percent: 20, legalBasisCode: null, appliesToInternationalTransport: false, isDomesticDefault: true, isActive: true, version: 1 },
      { code: 'vat_reduced', kind: 'reduced', percent: 10, legalBasisCode: null, appliesToInternationalTransport: false, isDomesticDefault: false, isActive: true, version: 1 },
      { code: 'exempt_international_transport', kind: 'exempt', percent: 0, legalBasisCode: 'rs_vat_act_art_24_1_7', appliesToInternationalTransport: true, isDomesticDefault: false, isActive: true, version: 1 },
    ],
    issuer: { name: 'Primer firma d.o.o.', address: 'Kneza Miloša 10, 11000 Beograd', taxId: '100000001', registrationNumber: '20000001', bankAccount: '160-0000000000000-00', documentLanguage: 'sr' },
    tenants: [{ id: 't-demo', key: 'demo', name: 'Primer firma d.o.o.', databaseName: 'tms_demo', hosts: ['localhost', 'firma.tms.example'] }],
    orders: { [order0184.number]: clone(order0184), [order0179.number]: clone(order0179), [order0187.number]: clone(order0187) },
    plan: { lots: clone(lots), trips: clone(trips) },
    settlement: clone(settlement),
    invoiceDraft: clone(invoiceDraft),
    invoices: clone(invoices),
    driverMe: clone(driverMe),
    driverTrips: dt,
    driverStops: stops,
    idempotency: new Map(),
    issuedFinal: false,
    signedOut: false,
  };
}

export let db: MockState = initial();
export function resetDb() {
  db = initial();
}

// ---------------------------------------------------------------- plan derivation (mirrors server rules)
const overlaps = (a: { from: string; to: string }, b: { from: string; to: string }) => a.from < b.to && b.from < a.to;

function recodeAndDerive(trip: Trip): Trip {
  const stops = trip.stops.map((s, i) => ({ ...s, code: String.fromCharCode(65 + i) }));
  const window = stops.length ? { from: stops[0]!.at, to: stops[stops.length - 1]!.at } : trip.window;
  const route = stops.length ? [...new Set(stops.map((s) => s.place))] : trip.route;
  const pallets = stops.filter((s) => s.palletsDelta > 0).reduce((n, s) => n + s.palletsDelta, 0) || trip.pallets;
  return { ...trip, stops, window, route, pallets };
}

function problemsFor(trip: Trip, all: Trip[]): PlanProblem[] {
  if (trip.status !== 'draft') return [];
  const out: PlanProblem[] = [];
  for (const seg of computeSegmentLoads(trip.stops, trip.capacityPallets)) {
    if (!seg.over) continue;
    // the lot loaded at the segment start is the one to move
    const culprit = trip.stops.find((s) => s.code === seg.from)!;
    const other = all.find((t) => t.status === 'draft' && t.id !== trip.id);
    out.push({
      code: 'segment_capacity_exceeded',
      params: { segment: seg.label, load: String(seg.load), limit: String(seg.limit), unit: 'pallets' },
      tripId: trip.id,
      lotId: culprit.lotId,
      moveToTrip: other?.number,
    });
  }
  if (!trip.vehicle && trip.stops.length) out.push({ code: 'vehicle_missing', params: {}, tripId: trip.id });
  if (trip.vehicle && trip.window) {
    const conflict = (kind: string, from: string, to: string, conflictTrip?: string) =>
      out.push({
        code: 'resource_conflict',
        params: { resourceType: 'vehicle', resource: trip.vehicle!.plate, conflictKind: kind, from, to, ...(conflictTrip ? { conflictTrip } : {}) },
        tripId: trip.id,
        resourceId: trip.vehicle!.id,
      });
    for (const b of fixedBlocks) {
      if (b.resourceId !== trip.vehicle.id || b.kind === 'draft') continue;
      if (overlaps(b, trip.window)) conflict(b.kind === 'service' ? 'service' : b.kind === 'absence' ? 'absence' : 'trip', b.from, b.to, b.tripNumber);
    }
    for (const t of all) {
      if (t.id === trip.id || t.status === 'draft' || !t.vehicle || t.vehicle.id !== trip.vehicle.id || !t.window) continue;
      if (overlaps(t.window, trip.window)) conflict('trip', t.window.from, t.window.to, t.number);
    }
  }
  return out;
}

export function buildPlan(date: string): DispatchPlan {
  const derived = db.plan.trips.map(recodeAndDerive);
  db.plan.trips = derived.map((t) => ({ ...t, problems: problemsFor(t, derived) }));
  const trips = db.plan.trips;
  const resources: Resource[] = resourcesBase.map((r) => {
    const blocks: ResourceBlock[] = fixedBlocks.filter((b) => b.resourceId === r.id).map(({ resourceId: _id, ...b }) => b);
    for (const t of trips) {
      if (!t.window) continue;
      const uses = t.vehicle?.id === r.id || t.driver?.id === r.id;
      if (uses) blocks.push({ kind: t.status === 'draft' ? 'draft' : 'confirmed', from: t.window.from, to: t.window.to, tripNumber: t.number });
    }
    const conflict = trips.some((t) => t.problems.some((p) => p.code === 'resource_conflict' && p.resourceId === r.id));
    const absent = blocks.some((b) => b.kind === 'absence');
    return { ...r, blocks, status: conflict ? 'conflict' : absent ? 'absent' : 'free' };
  });
  const confirmedTripIds = new Set(trips.filter((t) => t.status !== 'draft').map((t) => t.id));
  return {
    date,
    updatedAt: new Date().toISOString(),
    dayStart: bg(date, '06:00'),
    dayEnd: bg(date, '20:00'),
    lots: db.plan.lots.filter((l) => !l.tripId || !confirmedTripIds.has(l.tripId)),
    trips,
    resources,
  };
}

export function planDate() {
  return PLAN_DATE;
}

export function removeLotFromTrips(lotId: string) {
  for (const t of db.plan.trips) t.stops = t.stops.filter((s) => s.lotId !== lotId);
}

export function addLotToTrip(lot: Lot, trip: Trip) {
  removeLotFromTrips(lot.id);
  const loadAt = lot.loadingWindow.from;
  const unloadAt = new Date(new Date(loadAt).getTime() + 5 * 3600_000).toISOString();
  const loads = trip.stops.filter((s) => s.palletsDelta > 0);
  const unloads = trip.stops.filter((s) => s.palletsDelta < 0);
  const mk = (type: TripStop['type'], place: string, at: string, delta: number): TripStop => ({
    id: `s-${lot.id}-${type}`,
    code: '',
    type,
    place,
    at,
    lotId: lot.id,
    orderNumber: lot.orderNumber,
    palletsDelta: delta,
  });
  trip.stops = [...loads, mk('loading', lot.origin, loadAt, lot.pallets), ...unloads, mk('unloading', lot.destination, unloadAt, -lot.pallets)];
  lot.tripId = trip.id;
}

export function nextTripNumber() {
  const max = Math.max(...db.plan.trips.map((t) => Number(t.number.slice(2))));
  return `T-0${max + 1}`;
}

export function overviewExceptionsFromPlan() {
  return db.plan.trips.flatMap((t) => t.problems.map((p) => ({ trip: t, problem: p })));
}

export function driverCards(): { current: DriverTripCard | null; upcoming: DriverTripCard[]; recent: DriverTripCard[] } {
  const strip = ({ stops: _s, ...card }: DriverTrip): DriverTripCard => card;
  const all = Object.values(db.driverTrips);
  return {
    current: all.find((t) => t.status === 'inProgress') ? strip(all.find((t) => t.status === 'inProgress')!) : null,
    upcoming: all.filter((t) => t.status === 'planned').map(strip),
    recent: all.filter((t) => t.status === 'completed').map(strip),
  };
}
