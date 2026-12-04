import { queryOptions, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { request } from '../http';
import { isRealApi } from '../mode';
import { fetchMe, fetchOverview } from '../real/adapters';
import * as real from '../real/office';
import type {
  AllocatePaymentInput,
  NewCostInput,
  NewPaymentInput,
  OrderDocument,
  IncomingInvoiceInput,
  IssuerProfile,
  LegDocuments,
  NewTenantInput,
  OrderProcess,
  Party,
  PlatformTenant,
  RevenueAllocation,
  RevenueRule,
  TaxRate,
  ConfirmTripResult,
  DispatchPlan,
  Inquiry,
  Invoice,
  InvoiceDraft,
  Me,
  OrderDetail,
  OrderDraft,
  OrderDraftInput,
  Overview,
  SearchResponse,
  Settlement,
} from '../types';

export const keys = {
  me: ['me'] as const,
  overview: ['overview'] as const,
  search: (q: string) => ['search', q] as const,
  inquiry: (n: string) => ['inquiry', n] as const,
  orderDraft: (n: string) => ['order-draft', n] as const,
  order: (n: string) => ['order', n] as const,
  plan: (date: string) => ['dispatch-plan', date] as const,
  settlement: (t: string) => ['settlement', t] as const,
  invoiceDraft: (o: string) => ['invoice-draft', o] as const,
  invoice: (n: string) => ['invoice', n] as const,
  documents: (order: string) => ['order-documents', order] as const,
  docStatus: (order: string) => ['order-doc-status', order] as const,
  process: (order: string) => ['order-process', order] as const,
  revenue: (order: string) => ['order-revenue', order] as const,
  clients: (q: string) => ['clients', q] as const,
  taxRates: ['tax-rates'] as const,
  issuer: ['issuer-profile'] as const,
  tenants: ['platform-tenants'] as const,
};

const enc = encodeURIComponent;

// ---- queries ----
export const meQuery = () => queryOptions({ queryKey: keys.me, queryFn: ({ signal }) => (isRealApi ? fetchMe() : request<Me>('/api/auth/me', { signal })), staleTime: 5 * 60_000 });
export const useMe = () => useQuery(meQuery());

export const useOverview = () =>
  useQuery({
    queryKey: keys.overview,
    queryFn: ({ signal }) => (isRealApi ? fetchOverview() : request<Overview>('/api/workspace/overview', { signal })),
    refetchInterval: 30_000,
    refetchIntervalInBackground: false,
  });

export const useSearch = (q: string) =>
  useQuery({
    queryKey: keys.search(q),
    queryFn: ({ signal }) => request<SearchResponse>('/api/search', { query: { q }, signal }),
    enabled: q.trim().length >= 2,
    placeholderData: (prev) => prev,
  });

export const useInquiry = (number: string) =>
  useQuery({ queryKey: keys.inquiry(number), queryFn: ({ signal }) => (isRealApi ? real.fetchInquiry(number) : request<Inquiry>(`/api/sales/inquiries/${enc(number)}`, { signal })) });

export const useOrderDraft = (number: string) =>
  useQuery({
    queryKey: keys.orderDraft(number),
    queryFn: ({ signal }) => (isRealApi ? real.fetchOrderDraft(number) : request<OrderDraft>(`/api/orders/${enc(number)}/draft`, { signal })),
    refetchOnWindowFocus: false,
  });

export const useOrder = (number: string) =>
  useQuery({ queryKey: keys.order(number), queryFn: ({ signal }) => (isRealApi ? real.fetchOrder(number) : request<OrderDetail>(`/api/orders/${enc(number)}`, { signal })) });

export const useDispatchPlan = (date: string) =>
  useQuery({
    queryKey: keys.plan(date),
    queryFn: ({ signal }) => (isRealApi ? real.fetchPlan(date) : request<DispatchPlan>('/api/dispatch/plan', { query: { date }, signal })),
    refetchInterval: 30_000,
    refetchIntervalInBackground: false,
  });

export const useSettlement = (trip: string) =>
  useQuery({ queryKey: keys.settlement(trip), queryFn: ({ signal }) => (isRealApi ? real.fetchSettlement(trip) : request<Settlement>(`/api/finance/settlements/${enc(trip)}`, { signal })) });

export const useInvoiceDraft = (order: string, taxRateCode?: string) =>
  useQuery({
    queryKey: [...keys.invoiceDraft(order), taxRateCode ?? ''],
    queryFn: ({ signal }) => (isRealApi ? real.fetchInvoiceDraft(order, taxRateCode) : request<InvoiceDraft>('/api/finance/invoices/draft', { query: { order, taxRateCode }, signal })),
  });

export const useInvoice = (number: string) =>
  useQuery({ queryKey: keys.invoice(number), queryFn: ({ signal }) => (isRealApi ? real.fetchInvoice(number) : request<Invoice>(`/api/finance/invoices/${enc(number)}`, { signal })) });

// ---- mutations ----
export function useNewQuoteVersion(inquiry: string) {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (fromVersion: number) => isRealApi ? real.newQuoteVersion(inquiry) : request<Inquiry>(`/api/sales/inquiries/${enc(inquiry)}/quote/versions`, { method: 'POST', body: { fromVersion } }),
    onSuccess: (data) => qc.setQueryData(keys.inquiry(inquiry), data),
  });
}

/** Blank draft (N shortcut). */
export function useCreateBlankOrder() {
  return useMutation({
    mutationFn: (idempotencyKey: string) => (isRealApi ? real.createBlankOrder(idempotencyKey) : request<{ number: string }>('/api/orders', { method: 'POST', body: {}, idempotencyKey })),
  });
}

export function useCreateOrderFromQuote() {
  const qc = useQueryClient();
  return useMutation({
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: ['inquiry'] });
      void qc.invalidateQueries({ queryKey: keys.overview });
    },
    mutationFn: (v: { quote: string; version: number; idempotencyKey: string }) =>
      isRealApi ? real.orderFromQuote(v.quote, v.version, v.idempotencyKey) : request<{ number: string }>('/api/orders', {
        method: 'POST',
        body: { fromQuote: v.quote, quoteVersion: v.version },
        idempotencyKey: v.idempotencyKey,
      }),
  });
}

export function useSaveOrderDraft(number: string) {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (input: OrderDraftInput) => isRealApi ? real.saveOrderDraft(number, input) : request<OrderDraft>(`/api/orders/${enc(number)}/draft`, { method: 'PUT', body: input }),
    onSuccess: (data) => qc.setQueryData(keys.orderDraft(number), data),
  });
}

export function useHandOverOrder(number: string) {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (v: { version: number; idempotencyKey: string }) =>
      isRealApi ? real.handOver(number) : request<{ number: string }>(`/api/orders/${enc(number)}/handover`, { method: 'POST', body: { version: v.version }, idempotencyKey: v.idempotencyKey }),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: keys.order(number) });
      void qc.invalidateQueries({ queryKey: keys.overview });
    },
  });
}

/** All planner edits return the updated plan for the day. */
function usePlanMutation<V>(date: string, fn: (v: V) => Promise<DispatchPlan>) {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: fn,
    onSuccess: (plan) => qc.setQueryData(keys.plan(date), plan),
  });
}

export const useAssignLot = (date: string) =>
  usePlanMutation(date, (v: { tripId: string | null; lotId: string }) =>
    isRealApi ? real.assignLot(date, v.tripId, v.lotId) : v.tripId
      ? request<DispatchPlan>(`/api/dispatch/trips/${enc(v.tripId)}/lots`, { method: 'POST', body: { lotId: v.lotId } })
      : request<DispatchPlan>('/api/dispatch/trips', { method: 'POST', body: { date, lotId: v.lotId } }),
  );

export const useUnassignLot = (date: string) =>
  usePlanMutation(date, (v: { tripId: string; lotId: string }) =>
    isRealApi ? real.unassignLot(date, v.tripId, v.lotId) : request<DispatchPlan>(`/api/dispatch/trips/${enc(v.tripId)}/lots/${enc(v.lotId)}`, { method: 'DELETE' }),
  );

export const useReorderStops = (date: string) =>
  usePlanMutation(date, (v: { tripId: string; stopIds: string[] }) =>
    isRealApi ? real.reorderStops(date, v.tripId, v.stopIds) : request<DispatchPlan>(`/api/dispatch/trips/${enc(v.tripId)}/stops/order`, { method: 'PUT', body: { stopIds: v.stopIds } }),
  );

export const useReplaceVehicle = (date: string) =>
  usePlanMutation(date, (v: { tripId: string; vehicleId: string }) =>
    isRealApi ? real.replaceVehicle(date, v.tripId, v.vehicleId) : request<DispatchPlan>(`/api/dispatch/trips/${enc(v.tripId)}/vehicle`, { method: 'PUT', body: { vehicleId: v.vehicleId } }),
  );

export function useConfirmTrip(date: string) {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (v: { tripId: string; version: number; idempotencyKey: string }) =>
      isRealApi ? real.confirmTrip(v.tripId, v.version, v.idempotencyKey) : request<ConfirmTripResult>(`/api/dispatch/trips/${enc(v.tripId)}/confirm`, {
        method: 'POST',
        body: { version: v.version },
        idempotencyKey: v.idempotencyKey,
      }),
    onSettled: () => {
      void qc.invalidateQueries({ queryKey: keys.plan(date) });
      void qc.invalidateQueries({ queryKey: keys.overview });
    },
  });
}

export function useCloseSettlement(trip: string) {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (version: number) => isRealApi ? real.closeTripSettlement(trip) : request<Settlement>(`/api/finance/settlements/${enc(trip)}/close`, { method: 'POST', body: { version } }),
    onSuccess: (s) => qc.setQueryData(keys.settlement(trip), s),
  });
}

export function useUploadIncomingInvoice(trip: string) {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (file: File) => {
      if (isRealApi)
        throw new Error('Linking an incoming invoice needs invoice number + amount; not wired to the real API yet (frontend/README.md).');
      const fd = new FormData();
      fd.set('file', file);
      return request<Settlement>(`/api/finance/settlements/${enc(trip)}/incoming-invoice`, { method: 'POST', body: fd });
    },
    onSuccess: (s) => qc.setQueryData(keys.settlement(trip), s),
  });
}

export function useIssueInvoice() {
  return useMutation({
    mutationFn: (v: { orderNumber: string; idempotencyKey: string; taxRateCode?: string }) =>
      isRealApi
        ? real.issueInvoice(v.orderNumber, v.idempotencyKey, v.taxRateCode)
        : request<Invoice>('/api/finance/invoices', { method: 'POST', body: { orderNumber: v.orderNumber, taxRateCode: v.taxRateCode }, idempotencyKey: v.idempotencyKey }),
  });
}

export function useAllocatePayment(invoiceNumber: string) {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (v: AllocatePaymentInput & { idempotencyKey: string }) =>
      isRealApi ? real.allocate(v.invoiceNumber, v.paymentId, v.amount, v.idempotencyKey) : request<Invoice>(`/api/finance/payments/${enc(v.paymentId)}/allocations`, {
        method: 'POST',
        body: { invoiceNumber: v.invoiceNumber, amount: v.amount },
        idempotencyKey: v.idempotencyKey,
      }),
    onSuccess: (inv) => {
      qc.setQueryData(keys.invoice(invoiceNumber), inv);
      void qc.invalidateQueries({ queryKey: keys.overview });
    },
  });
}

export function useQuoteVersionAction(inquiry: string) {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (v: { version: number; action: 'send' | 'accept' }) =>
      isRealApi
        ? real.quoteVersionAction(inquiry, v.version, v.action)
        : request<Inquiry>(`/api/sales/inquiries/${enc(inquiry)}/quote/versions/${v.version}/${v.action}`, { method: 'POST' }),
    onSuccess: (data) => qc.setQueryData(keys.inquiry(inquiry), data),
  });
}

export const useSplitLot = (date: string) =>
  usePlanMutation(date, (v: { lotId: string; lotRef?: string; pallets: number; massKg: number | null }) =>
    isRealApi
      ? real.splitLotForPlan(date, v.lotRef ?? v.lotId, v.pallets, v.massKg)
      : request<DispatchPlan>(`/api/dispatch/lots/${enc(v.lotId)}/split`, { method: 'POST', body: { pallets: v.pallets, massKg: v.massKg } }),
  );

export function useRecordCost(trip: string) {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (v: NewCostInput) =>
      isRealApi ? real.recordTripCost(trip, v) : request<Settlement>(`/api/finance/settlements/${enc(trip)}/costs`, { method: 'POST', body: v }),
    onSuccess: (s) => qc.setQueryData(keys.settlement(trip), s),
  });
}

export const useOrderDocuments = (order: string) =>
  useQuery({
    queryKey: keys.documents(order),
    queryFn: ({ signal }) => (isRealApi ? real.fetchOrderDocuments(order) : request<OrderDocument[]>(`/api/orders/${enc(order)}/documents`, { signal })),
  });

export function useReviewDocument(order: string) {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (v: { id: string; version: number; accept: boolean; reason?: string }) =>
      isRealApi
        ? real.reviewDocument(v.id, v.version, v.accept, v.reason)
        : request<void>(`/api/documents/${enc(v.id)}/${v.accept ? 'accept' : 'reject'}`, { method: 'POST', body: { reason: v.reason ?? null, version: v.version } }),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: keys.documents(order) });
      void qc.invalidateQueries({ queryKey: keys.order(order) });
      void qc.invalidateQueries({ queryKey: keys.invoiceDraft(order) });
    },
  });
}

export function useRecordPayment(invoiceNumber: string) {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (v: NewPaymentInput) =>
      isRealApi ? real.recordClientPayment(invoiceNumber, v) : request<Invoice>(`/api/finance/invoices/${enc(invoiceNumber)}/payments`, { method: 'POST', body: v }),
    onSuccess: (inv) => qc.setQueryData(keys.invoice(invoiceNumber), inv),
  });
}

// ---- order lifecycle, documents per leg, revenue
export const useOrderDocumentStatus = (order: string) =>
  useQuery({
    queryKey: keys.docStatus(order),
    queryFn: ({ signal }) => (isRealApi ? real.fetchOrderDocumentStatus(order) : request<LegDocuments[]>(`/api/orders/${enc(order)}/document-status`, { signal })),
  });

export const useOrderProcess = (order: string) =>
  useQuery({
    queryKey: keys.process(order),
    queryFn: ({ signal }) => (isRealApi ? real.fetchOrderProcess(order) : request<OrderProcess>(`/api/orders/${enc(order)}/process`, { signal })),
  });

export function useCancelOrder(order: string) {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (v: { reason: string; idempotencyKey: string }) =>
      isRealApi ? real.cancelOrder(order, v.reason, v.idempotencyKey) : request<OrderProcess>(`/api/orders/${enc(order)}/cancel`, { method: 'POST', body: { reason: v.reason }, idempotencyKey: v.idempotencyKey }),
    onSuccess: (p) => {
      qc.setQueryData(keys.process(order), p);
      void qc.invalidateQueries({ queryKey: keys.order(order) });
      void qc.invalidateQueries({ queryKey: keys.overview });
    },
  });
}

export const useRevenueAllocations = (order: string, enabled = true) =>
  useQuery({
    queryKey: keys.revenue(order),
    enabled,
    queryFn: ({ signal }) => (isRealApi ? real.fetchRevenue(order) : request<RevenueAllocation[]>(`/api/orders/${enc(order)}/revenue`, { signal })),
  });

export function useComputeRevenue(order: string) {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (v: { rule: RevenueRule; directAmount: string | null; apply: boolean }) =>
      isRealApi ? real.computeRevenue(order, v.rule, v.directAmount, v.apply) : request<RevenueAllocation[]>(`/api/orders/${enc(order)}/revenue/compute`, { method: 'POST', body: v }),
    onSuccess: (rows, v) => {
      if (v.apply) {
        qc.setQueryData(keys.revenue(order), rows);
        void qc.invalidateQueries({ queryKey: keys.order(order) });
      }
    },
  });
}

export function useSetRevenue(order: string) {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (rows: { tripId: string | null; amount: string }[]) =>
      isRealApi ? real.setRevenue(order, rows) : request<RevenueAllocation[]>(`/api/orders/${enc(order)}/revenue`, { method: 'PUT', body: { allocations: rows } }),
    onSuccess: (rows) => {
      qc.setQueryData(keys.revenue(order), rows);
      void qc.invalidateQueries({ queryKey: keys.order(order) });
    },
  });
}

export function useUpdateLegDistance(order: string) {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (v: { legId: string; distanceKm: number | null }) =>
      isRealApi ? real.updateLegDistance(v.legId, v.distanceKm) : request<void>(`/api/legs/${enc(v.legId)}`, { method: 'PUT', body: { distanceKm: v.distanceKm } }),
    onSuccess: () => void qc.invalidateQueries({ queryKey: keys.order(order) }),
  });
}

// ---- parties, settlement incoming invoice
export const useClients = (q: string) =>
  useQuery({
    queryKey: keys.clients(q),
    queryFn: ({ signal }) => (isRealApi ? real.fetchClients(q) : request<Party[]>('/api/parties', { query: { search: q, kind: 'client' }, signal })),
    placeholderData: (prev) => prev,
  });

export function useLinkIncomingInvoice(trip: string) {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (v: IncomingInvoiceInput) => {
      if (isRealApi) return real.linkIncomingInvoice(trip, v);
      const fd = new FormData();
      if (v.file) fd.set('file', v.file);
      for (const k of ['invoiceNumber', 'amount', 'currency', 'costId', 'reason'] as const) if (v[k]) fd.set(k, v[k]!);
      return request<Settlement>(`/api/finance/settlements/${enc(trip)}/incoming-invoice`, { method: 'POST', body: fd });
    },
    onSuccess: (s) => qc.setQueryData(keys.settlement(trip), s),
  });
}

// ---- company settings (finance)
export const useTaxRates = (enabled = true) =>
  useQuery({ queryKey: keys.taxRates, enabled, queryFn: ({ signal }) => (isRealApi ? real.fetchTaxRates() : request<TaxRate[]>('/api/finance/tax-rates', { signal })) });

export function useSaveTaxRate() {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (v: { rate: Omit<TaxRate, 'version'> & { version: number | null }; isNew: boolean }) =>
      isRealApi
        ? real.saveTaxRate(v.rate, v.isNew)
        : request<TaxRate>(v.isNew ? '/api/finance/tax-rates' : `/api/finance/tax-rates/${enc(v.rate.code)}`, { method: v.isNew ? 'POST' : 'PUT', body: v.rate }),
    onSuccess: () => void qc.invalidateQueries({ queryKey: keys.taxRates }),
  });
}

export const useIssuerProfile = (enabled = true) =>
  useQuery({ queryKey: keys.issuer, enabled, queryFn: ({ signal }) => (isRealApi ? real.fetchIssuer() : request<IssuerProfile>('/api/finance/issuer-profile', { signal })) });

export function useSaveIssuerProfile() {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (p: IssuerProfile) => (isRealApi ? real.saveIssuer(p) : request<IssuerProfile>('/api/finance/issuer-profile', { method: 'PUT', body: p })),
    onSuccess: (p) => qc.setQueryData(keys.issuer, p),
  });
}

// ---- platform administration (key-protected, outside the tenant API)
export const usePlatformTenants = (key: string) =>
  useQuery({
    queryKey: [...keys.tenants, key],
    enabled: !!key,
    retry: false,
    queryFn: ({ signal }) => request<PlatformTenant[]>('/platform/tenants', { signal, headers: { 'X-Platform-Key': key } }),
  });

export function useCreateTenant(key: string) {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (v: NewTenantInput) => request<PlatformTenant>('/platform/tenants', { method: 'POST', body: v, headers: { 'X-Platform-Key': key } }),
    onSuccess: () => void qc.invalidateQueries({ queryKey: keys.tenants }),
  });
}
