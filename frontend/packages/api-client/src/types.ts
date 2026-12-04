/**
 * Domain contract used by the TMS frontends.
 *
 * Hand-written until `backend/openapi.json` exists; then `pnpm api:generate` produces
 * `src/generated/**` with orval and these types should be replaced by (or aliased to)
 * the generated ones. Conventions agreed with the backend:
 *   - money: { amount: decimal string, currency: ISO 4217 }
 *   - timestamps: ISO-8601 UTC strings
 *   - errors: RFC 7807 ProblemDetails with `requestId` (or `traceId`)
 *   - optimistic concurrency: `version` on aggregates → 409 on mismatch
 *   - driver-facing payloads never contain prices
 */
export interface Money {
  amount: string;
  currency: string;
}
export type AmountSource = 'estimate' | 'contracted' | 'actual';
export type FlowState = 'done' | 'progress' | 'problem' | 'partial' | 'notStarted' | 'draft';
export type Params = Record<string, string | number>;

/**
 * Every UI text from the backend is a code + string params; the frontend owns the wording (sr / en).
 * See backend/MESSAGE-CODES.md. Param values: numbers "14", money "1240.00" (+ currency), dates
 * "2026-12-01", timestamps ISO UTC, enums camelCase, lists comma-separated.
 */
export interface Msg {
  code: string;
  params: Record<string, string>;
}

export interface ProblemDetails {
  type?: string;
  title?: string;
  status?: number;
  detail?: string;
  instance?: string;
  requestId?: string;
  traceId?: string;
  code?: string;
  errors?: Record<string, string[]>;
  /** Stable error code + params (MESSAGE-CODES.md §7); the UI translates by code. */
  params?: Record<string, string>;
  /** 409 plan_conflict: problems in view-model shape. */
  problems?: PlanProblem[];
  [k: string]: unknown;
}

// ---------- access ----------
export type Permission =
  | 'sales.read'
  | 'sales.write'
  | 'orders.assign'
  | 'dispatch.read'
  | 'dispatch.write'
  | 'finance.read'
  | 'finance.write'
  | 'fleet.read'
  | 'partners.manage'
  | 'users.manage';

export interface Me {
  user: { id: string; name: string; role: 'dispatcher' | 'sales' | 'accountant' | 'fleet' | 'manager' };
  tenant: { name: string; host: string };
  team: string;
  permissions: Permission[];
}

// ---------- work overview ----------
export type Urgency = 'urgent' | 'today' | 'watch';
export type ExceptionCategory = 'plan' | 'documents' | 'money' | 'fleet';
export type ExceptionActionKind =
  | 'open_plan'
  | 'replace_vehicle'
  | 'replace_driver'
  | 'plan'
  | 'call_driver'
  | 'request_document'
  | 'review_document'
  | 'record_payment'
  | 'schedule_service'
  | 'open_driver';
export type TargetType = 'trip' | 'order' | 'invoice' | 'document' | 'vehicle' | 'trailer' | 'driver';

export interface ExceptionItem {
  id: string;
  urgency: Urgency;
  category: ExceptionCategory;
  message: Msg;
  due: Msg | null;
  action: { kind: ExceptionActionKind; targetType: TargetType; targetNumber: string | null };
}

export interface FlowSummary {
  plan: FlowState;
  execution: FlowState;
  documents: FlowState;
  billing: FlowState;
}

export type FlowMessages = Record<'plan' | 'execution' | 'documents' | 'billing', Msg>;

export interface OrderSummary {
  number: string;
  route: string[];
  flow: FlowSummary;
  messages: FlowMessages;
  summary: Msg;
}

export interface Overview {
  generatedAt: string;
  team: string;
  kpis: {
    unplannedLots: { count: number; loadingTomorrow: number };
    planConflicts: { count: number };
    missingDocuments: { orders: number };
    overdueInvoices: { count: number; open: Money };
  };
  exceptions: ExceptionItem[];
  myOrders: OrderSummary[];
}

// ---------- search ----------
export type SearchType = 'order' | 'trip' | 'vehicle' | 'party' | 'invoice';
export interface SearchResult {
  type: SearchType;
  id: string;
  title: string;
  subtitle: string;
}
export interface SearchResponse {
  query: string;
  groups: { type: SearchType; items: SearchResult[] }[];
}

// ---------- sales ----------
export type LineKind = 'transport' | 'transshipment' | 'waiting' | 'other';
export interface PriceLine {
  kind: LineKind;
  /** Free-text line from the backend; shown instead of translating kind+params. */
  description?: string;
  params: Params;
  quantity: { value: string; unit: 'pallet' | 'piece' };
  price: Money;
}
export interface QuoteVersion {
  version: number;
  status: 'draft' | 'sent' | 'rejected' | 'accepted';
  decidedAt?: string;
  lines: PriceLine[];
  total: Money;
  validUntil: string;
  advance: { percent: number; due: 'beforeLoading' | 'onInvoice' } | null;
}
export interface Inquiry {
  number: string;
  receivedAt: string;
  salesperson: string;
  client: { id: string; name: string };
  origin: string;
  destination: string;
  pallets: number;
  weightKg: string | null;
  loadingWindow: { from: string; to: string };
  unloadingBy: string;
  specialRequirements: string[];
  clientNote: string;
  quote: { id?: string; number: string; versions: QuoteVersion[] };
  createdOrder: string | null;
}

// ---------- orders ----------
export interface TimeWindow {
  from: string;
  to: string;
}
export interface OrderDraft {
  number: string;
  version: number;
  status: 'draft';
  savedAt: string;
  quote: { number: string; version: number };
  /** null for a blank draft (N shortcut) until a client is chosen. */
  client: { id: string; name: string } | null;
  currency: string;
  clientReference: string;
  team: string;
  /** true when the lines come from an accepted quote and can't be edited here. */
  salesLocked: boolean;
  salesLines: { kind: LineKind; amount: Money; description?: string }[];
  salesTotal: Money;
  shipments: { description: string; pallets: number | null; weightKg: string | null; ldm: string | null }[];
  loading: { place: string; window: TimeWindow | null };
  unloading: { place: string; window: TimeWindow | null };
}
export type OrderDraftInput = Pick<OrderDraft, 'version' | 'clientReference' | 'team' | 'shipments' | 'loading' | 'unloading'> & {
  clientId?: string | null;
  currency?: string;
  /** Only sent when the lines are editable (not from a quote). */
  salesLines?: { description: string; amount: string }[];
};
export interface Party {
  id: string;
  name: string;
  city: string | null;
  blocked: boolean;
}

export interface OrderLeg {
  id?: string;
  distanceKm?: number | null;
  index: number;
  tripNumber: string;
  status: 'done' | 'inProgress' | 'planned';
  progress: number;
  carrier: { type: 'own'; vehicle: string; driver: string } | { type: 'subcontracted'; name: string; confirmed: boolean };
}
export interface RoutePoint {
  place: string;
  event: 'loading' | 'transshipment' | 'unloading';
  at: string;
  estimated: boolean;
  reached: boolean;
}
export interface HistoryEvent {
  id: string;
  code: string;
  params: Record<string, string>;
  actorName: string;
  actorKind: 'user' | 'driver' | 'dispatcherManual' | 'system';
  at: string;
  receivedAt?: string;
}
export interface OrderFinance {
  sales: { money: Money; source: AmountSource; parts: string[] };
  costs: { money: Money; parts: { source: AmountSource; amount: string }[] };
  contribution: { money: Money; includesEstimate: Money | null };
  billing: { kind: 'proforma' | 'advanceReceived'; number: string; relatedNumber?: string; date: string; amount: Money; open: Money | null }[];
}
export interface OrderDetail {
  number: string;
  version: number;
  status: 'draft' | 'active' | 'closed';
  client: { id: string; name: string };
  route: string[];
  cargo: { lot: string; pallets: number; weightKg: string | null };
  quote: { number: string; version: number };
  flow: {
    plan: { state: FlowState; trips: number; legs: number; version: number };
    execution: { state: FlowState; completedLegs: number; totalLegs: number; activeLeg: number | null };
    documents: { state: FlowState; accepted: number; required: number; missing: string[]; acceptedTypes: string[] };
    billing: { state: FlowState; paid: Money; total: Money; stage: 'none' | 'advance' | 'invoiced' | 'paid' };
  };
  points: RoutePoint[];
  legs: OrderLeg[];
  /** null when the user lacks finance.read — the UI hides the whole section. */
  finance: OrderFinance | null;
  history: HistoryEvent[];
  invoiceBlockers: { code: 'missingPod' | 'deliveryNotCompleted'; leg?: number }[];
  counts: { trips: number; documents: number };
  settlementTrip: string | null;
  flowMessages: FlowMessages;
}

// ---------- dispatch ----------
export interface Lot {
  id: string;
  orderNumber: string;
  pallets: number;
  weightKg: string | null;
  origin: string;
  destination: string;
  loadingWindow: TimeWindow;
  adr: boolean;
  splitFrom: number | null;
  tripId: string | null;
  /** Id of the lot itself (the planner card is a leg of a lot in the real API). */
  lotRef?: string;
}
export interface TripStop {
  id: string;
  code: string;
  type: 'loading' | 'unloading';
  place: string;
  at: string;
  lotId: string;
  orderNumber: string;
  palletsDelta: number;
}
/**
 * Plan problem: code + params from MESSAGE-CODES.md §2 (segment_capacity_exceeded, resource_conflict,
 * mass_unknown, vehicle_missing …). lotId/moveToTrip are planner hints derived on the client side.
 */
export interface PlanProblem {
  code: string;
  params: Record<string, string>;
  tripId: string;
  lotId?: string;
  resourceId?: string;
  moveToTrip?: string;
}
export interface Trip {
  id: string;
  number: string;
  status: 'draft' | 'confirmed' | 'inProgress';
  version: number;
  vehicle: { id: string; plate: string } | null;
  driver: { id: string; name: string } | null;
  carrier: { name: string } | null;
  capacityPallets: number;
  route: string[];
  pallets: number;
  eta: string | null;
  window: TimeWindow | null;
  driverAcknowledged: boolean;
  stops: TripStop[];
  problems: PlanProblem[];
}
export interface ResourceBlock {
  kind: 'confirmed' | 'draft' | 'service' | 'absence';
  from: string;
  to: string;
  tripNumber?: string;
}
export interface Resource {
  id: string;
  kind: 'vehicle' | 'trailer' | 'driver';
  name: string;
  status: 'conflict' | 'free' | 'busy' | 'absent';
  capacityPallets?: number;
  maxKg?: number;
  blocks: ResourceBlock[];
}
export interface DispatchPlan {
  date: string;
  updatedAt: string;
  dayStart: string;
  dayEnd: string;
  lots: Lot[];
  trips: Trip[];
  resources: Resource[];
}
export interface ConfirmTripResult {
  trip: Trip;
  version: number;
}

// ---------- finance ----------
export interface SettlementCost {
  id: string;
  /** User-entered cost description. */
  description: string;
  source: AmountSource;
  amount: Money;
  allocated: Money | null;
  directToOrder: boolean;
}
export interface Settlement {
  tripNumber: string;
  status: 'open' | 'closed';
  version: number;
  route: string[];
  carrierType: 'own' | 'subcontracted';
  carrier: string;
  orderNumber: string;
  completedAt: string;
  allocatedSales: { money: Money; orderTotal: Money; parts: string[] };
  costBasis: { money: Money; sources: AmountSource[]; incomingInvoicePending: boolean };
  contribution: Money;
  costs: SettlementCost[];
  totalAllocated: Money;
  unallocated: Money;
  incomingInvoice: { fileName: string; uploadedAt: string; invoiceNumber: string | null; amount: string | null } | null;
  readyForInvoicing: boolean;
  /** Real backend: id + row version for writes. */
  id?: string;
  rowVersion?: number;
}
export interface InvoiceDraft {
  orderNumber: string;
  issuer: { name: string; address: string; taxId: string };
  client: { name: string; address: string; taxId: string };
  supplyDate: string;
  currency: string;
  /** description = user text; otherwise message (generated line) or kind+params (mock). */
  lines: { kind: LineKind; params: Params; orderNumber: string; net: Money; description?: string; message?: Msg; taxPercent?: number; taxRateCode?: string }[];
  netTotal: Money;
  taxBreakdown: TaxLine[];
  taxTotal: Money;
  total: Money;
  advances: { invoiceNumber: string; paidAt: string; amount: Money }[];
  amountDue: Money;
  nextNumber: string;
  prerequisites: { code: 'delivered' | 'documents' | 'not_finalized' | 'sales_lines'; ok: boolean; params: Record<string, string> }[];
  canIssue?: boolean;
}
export interface TaxLine {
  taxRateCode: string;
  kind: 'standard' | 'reduced' | 'exempt';
  percent: number;
  legalBasisCode: string | null;
  net: Money;
  tax: Money;
}
export interface InvoicePayment {
  kind: 'advance' | 'payment';
  reference: string;
  date: string;
  applied: Money;
  remaining: Money;
}
export interface Invoice {
  /** Backend id (real API) — used for the PDF link. */
  id?: string;
  taxBreakdown?: TaxLine[];
  number: string;
  orderNumber: string;
  client: string;
  total: Money;
  issuedAt: string;
  pdfReady: boolean;
  sentAt: string | null;
  orderClosed: boolean;
  payments: InvoicePayment[];
  received: Money;
  open: Money;
  clientCredit: Money;
  unallocatedPayments: { id: string; amount: Money; client: string; date: string }[];
}
export interface OrderDocument {
  id: string;
  kind: 'cmr' | 'pod' | 'receipt' | 'damage' | 'incomingInvoice' | 'other';
  status: 'submitted' | 'accepted' | 'rejected';
  fileName: string;
  tripNumber: string | null;
  uploadedBy: string;
  uploadedVia: 'driver' | 'office' | string;
  uploadedAt: string;
  rejectionReason: string | null;
  contentUrl: string;
  version: number;
}
export interface LegDocuments {
  legId: string;
  seq: number;
  lotCode: string;
  delivered: boolean;
  accepted: string[];
  pending: string[];
  rejected: string[];
  missing: string[];
}
export type OrderToCashState = 'started' | 'planned' | 'delivered' | 'documented' | 'invoiced' | 'paid' | 'cancelled' | 'cancellationFailed';
export interface OrderProcess {
  state: OrderToCashState;
  cancellationReason: string | null;
  steps: { code: string; status: 'done' | 'compensated' | 'failed'; at: string; params: Record<string, string> }[];
}
export type RevenueRule = 'equalPerTrip' | 'proportionalToCost' | 'palletKm';
export interface RevenueAllocation {
  tripNumber: string | null;
  tripId: string | null;
  amount: Money;
}
export interface TaxRate {
  code: string;
  kind: TaxLine['kind'];
  percent: number;
  legalBasisCode: string | null;
  appliesToInternationalTransport: boolean;
  isDomesticDefault: boolean;
  isActive: boolean;
  version: number;
}
export interface IssuerProfile {
  name: string;
  address: string | null;
  taxId: string | null;
  registrationNumber: string | null;
  bankAccount: string | null;
  documentLanguage: 'sr' | 'en';
}
export interface PlatformTenant {
  id: string;
  key: string;
  name: string;
  databaseName: string;
  hosts: string[];
}
export interface NewTenantInput {
  key: string;
  name: string;
  hosts: string[];
  admin: { email: string; displayName: string; password: string };
}
export interface IncomingInvoiceInput {
  file?: File;
  /** Cost the invoice settles; the backend picks one when omitted. */
  costId?: string;
  /** Required when the invoice amount differs from the cost. */
  reason?: string;
  invoiceNumber?: string;
  amount?: string;
  currency?: string;
}
export interface NewPaymentInput {
  amount: string;
  receivedOn: string;
  reference: string;
}
export interface NewCostInput {
  description: string;
  amount: string;
  basis: AmountSource;
}
export interface AllocatePaymentInput {
  paymentId: string;
  invoiceNumber: string;
  amount: string;
}

// ---------- driver (no prices, ever) ----------
export interface DriverMe {
  name: string;
  company: string;
  dispatcherPhone: string;
}
export type StopKind = 'loading' | 'unloading' | 'transshipment' | 'other';
export interface DriverTripCard {
  id: string;
  number: string;
  vehicle: string;
  startAt: string;
  status: 'planned' | 'inProgress' | 'completed';
  stopIndex: number;
  stopCount: number;
  nextStop: { id: string; place: string; kind: StopKind; window: TimeWindow } | null;
  palletsOnBoard: number;
  currentVersion: number;
  acknowledgedVersion: number;
  /** `note` is the backend's free-text reason; when present it's shown instead of the translated `reason`. */
  planChange: { version: number; reason: 'carrierReplaced' | 'stopAdded' | 'timeChanged'; note?: string } | null;
  route: string[];
  documentsSent: number;
}
export interface DriverTrips {
  current: DriverTripCard | null;
  upcoming: DriverTripCard[];
  recent: DriverTripCard[];
}
export interface DriverStopSummary {
  id: string;
  seq: number;
  kind: StopKind;
  place: string;
  window: TimeWindow;
  status: 'done' | 'current' | 'pending';
}
export interface DriverTrip extends DriverTripCard {
  stops: DriverStopSummary[];
}
export type StopEventType = 'arrived' | 'loadingCompleted' | 'unloadingCompleted' | 'departed';
export type DocumentType = 'CMR' | 'POD' | 'receipt' | 'damage';
export interface DriverStop {
  id: string;
  tripId: string;
  tripNumber: string;
  seq: number;
  count: number;
  kind: StopKind;
  secondaryKind: StopKind | null;
  place: string;
  address: string;
  window: TimeWindow;
  contact: { name: string; phone: string; ramp: string };
  navigationUrl: string;
  cargo: { pallets: number; weightKg: string | null; orderNumber: string; handoverTrip: string | null };
  instructions: string;
  events: { type: StopEventType; at: string }[];
  nextEvent: StopEventType | null;
  documents: { type: DocumentType; status: 'sending' | 'received' | 'rejected' }[];
}
export interface DocumentUploadResult {
  id: string;
  status: 'received';
  type: DocumentType;
}

// ---------- lists (Orders, Trips) ----------
export type OrderStatus = 'draft' | 'active' | 'completed' | 'cancelled';
export type TransportMode = 'domestic' | 'export' | 'import' | 'transit';
export type Realization = 'own' | 'subcontracted' | 'mixed';
export type InvoicingState = 'notReady' | 'awaitingDocuments' | 'ready' | 'invoiced';
export type PaymentState = 'notDue' | 'partiallyPaid' | 'paid' | 'overdue';

/** Order list row. Fields marked optional-null come from backend list enrichment and may be missing (null). */
export interface OrderListItem {
  id: string;
  number: string;
  status: OrderStatus;
  client: { id: string; name: string };
  route: string[];
  originCountry: string | null;
  destinationCountry: string | null;
  distanceKm: number | null;
  loadingFrom: string | null;
  unloadingTo: string | null;
  toCashState: OrderToCashState | null;
  tripNumbers: string[];
  documents: { done: number; total: number } | null;
  problem: Msg | null;
  problemUrgency: Urgency | null;
  owner: { id: string; name: string } | null;
  team: string | null;
  transportMode: TransportMode | null;
  realization: Realization | null;
  invoicing: InvoicingState | null;
  payment: PaymentState | null;
  pallets: number;
  massKg: number | null;
  sales: Money;
  createdAt: string;
  version: number;
}

export interface OrderListQuery {
  status?: OrderStatus;
  search?: string;
  clientId?: string;
  ownerId?: string;
  transportMode?: TransportMode;
  realization?: Realization;
  invoicing?: InvoicingState;
  payment?: PaymentState;
  hasProblem?: boolean;
  dateField?: 'loading' | 'unloading' | 'created';
  from?: string;
  to?: string;
}

/** Which list fields the server actually provides (older backends lack the enrichment). */
export interface ListCapabilities {
  enriched: boolean;
}

export interface OrderList extends ListCapabilities {
  items: OrderListItem[];
}

export type TripPlanState = 'draft' | 'validated' | 'conflict' | 'confirmed';
export type TripExecutionState = 'notStarted' | 'inProgress' | 'completed';
export interface TripListItem {
  id: string;
  number: string;
  planDate: string;
  carrierType: 'own' | 'subcontracted';
  vehicle: string | null;
  trailer: string | null;
  driver: string | null;
  subcontractor: string | null;
  planState: TripPlanState;
  executionState: TripExecutionState;
  route: string;
  stopsCount: number;
  maxPallets: number;
  capacityPallets: number | null;
  plannedStart: string | null;
  plannedEnd: string | null;
  eta: string | null;
  driverMustAcknowledge: boolean;
  conflictCodes: string[];
  orderNumbers: string[];
  problem: Msg | null;
  problemUrgency: Urgency | null;
  now: Msg | null;
  next: Msg | null;
}
export interface TripListQuery {
  date?: string;
  from?: string;
  to?: string;
  carrierType?: 'own' | 'subcontracted';
}
export interface TripList extends ListCapabilities {
  items: TripListItem[];
}

// ---------- Today ----------
export interface WeeklyResult {
  weekStart: string;
  weekEnd: string;
  revenue: Money;
  cost: Money;
  costIsActual: boolean;
  trips: number;
}
export interface MonthSummary {
  revenue: Money;
  expectedResult: Money;
  marginPercent: number | null;
  closedSettlements: number;
  openReceivables: Money;
  overdueReceivables: Money;
  openInvoices: number;
}
export interface TodayResults {
  /** null when the backend has no weekly-results endpoint yet */
  weeks: WeeklyResult[] | null;
  month: MonthSummary | null;
}

// ---------- notifications ----------
export type NotificationCategory = ExceptionCategory | 'sales';
export interface NotificationItem {
  id: string;
  message: Msg;
  category: NotificationCategory;
  urgency: Urgency;
  at: string;
  read: boolean;
  target: { type: TargetType; number: string } | null;
}
export interface Notifications {
  unread: number;
  items: NotificationItem[];
  /** 'server' = backend feed; 'derived' = built from the work overview, read state kept in this browser */
  source: 'server' | 'derived';
}

// ---------- saved list views ----------
export type ViewScreen = 'orders' | 'trips';
/** Opaque UI state saved with a view (filters, sort, columns). */
export interface ListViewState {
  quick?: string;
  search?: string;
  filters?: Record<string, string>;
  columns?: string[];
  widths?: Record<string, number>;
  sort?: { id: string; desc: boolean } | null;
}
export interface SavedView {
  id: string;
  screen: ViewScreen;
  name: string;
  shared: boolean;
  owner: { id: string; name: string } | null;
  mine: boolean;
  state: ListViewState;
  updatedAt: string;
  /** optimistic-concurrency token (server views only) */
  version?: number;
}
export interface SavedViews {
  items: SavedView[];
  source: 'server' | 'local';
}
export interface NewViewInput {
  screen: ViewScreen;
  name: string;
  shared: boolean;
  state: ListViewState;
}
export interface Assignee {
  id: string;
  name: string;
}
export interface BulkOwnerResult {
  updated: number;
  failed: { orderId: string; code: string; params: Record<string, string> }[];
}
