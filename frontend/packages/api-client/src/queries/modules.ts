/**
 * Hooks for the office modules on the backend's planned routes (moduleDtos.ts). Mocks serve the same routes and
 * shapes; responses are mapped to view models in moduleAdapters.ts. A 404/405/501 on a list route means the
 * server has not shipped the module yet, and the page says so (see `isModuleMissing`).
 */
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { isApiError, request } from '../http';
import type {
  BankAccountDto,
  BankKpisDto,
  CardImportResultDto,
  UpdatePartnerDto,
  VatRefundKpisDto,
  BankTransactionDto,
  CodeListDto,
  ExciseDetailDto,
  ExciseListDto,
  PartnerDetailDto,
  PartnerKpisDto,
  PartnerListItemDto,
  PayrollRunDto,
  PayrollRunListDto,
  PayrollSettingsDto,
  StatementImportDto,
  VatRefundDetailDto,
  VatRefundListDto,
} from '../moduleDtos';
import type { BankTransaction, CodeListItem, CodeListKey, ExciseRefund, PayrollLine, PayrollRun, VatRefund, VatRefundDetail } from '../moduleTypes';
import type { Money } from '../types';
import {
  parseExciseKey,
  toBankAccount,
  toBankTransaction,
  toCarrier,
  toCarrierDetail,
  toCarrierKpis,
  toCodeList,
  toExciseRefund,
  toExciseSummary,
  toPayrollRun,
  toPayrollSettings,
  toPayrollSummary,
  toVatRefund,
  toVatRefundDetail,
} from './moduleAdapters';

export const isModuleMissing = (e: unknown) => isApiError(e) && (e.status === 404 || e.status === 405 || e.status === 501);
const retry = (n: number, e: Error) => !isModuleMissing(e) && n < 1;

export const moduleKeys = {
  partners: ['partners'] as const,
  partner: (id: string) => ['partners', 'one', id] as const,
  codeLists: ['code-lists'] as const,
  codeItems: (k: CodeListKey) => ['code-lists', k] as const,
  bank: ['bank'] as const,
  payroll: ['payroll'] as const,
  payrollRun: (id: string) => ['payroll', 'run', id] as const,
  vat: ['vat-refunds'] as const,
  vatOne: (id: string) => ['vat-refunds', 'one', id] as const,
  excise: ['excise'] as const,
  exciseOne: (key: string) => ['excise', 'one', key] as const,
};
const enc = encodeURIComponent;

/** Downloads a file route (CSV, PDF, XLSX) with the session cookie and saves it. */
export async function downloadFile(path: string, fallbackName: string): Promise<void> {
  const res = await fetch(path, { credentials: 'include' });
  if (!res.ok) throw new Error(`download failed: ${res.status}`);
  const name = /filename="?([^";]+)"?/.exec(res.headers.get('Content-Disposition') ?? '')?.[1] ?? fallbackName;
  const url = URL.createObjectURL(await res.blob());
  const a = document.createElement('a');
  a.href = url;
  a.download = name;
  document.body.appendChild(a);
  a.click();
  a.remove();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
}

/** A mutation that invalidates one module's queries when it succeeds. */
function useModuleMutation<V, R = unknown>(key: readonly unknown[], fn: (v: V) => Promise<R>) {
  const qc = useQueryClient();
  return useMutation({ mutationFn: fn, onSuccess: () => qc.invalidateQueries({ queryKey: key }) });
}

// ---------------------------------------------------------------- partners
export const useCarriers = () =>
  useQuery({ queryKey: [...moduleKeys.partners, 'list'], queryFn: async ({ signal }) => (await request<PartnerListItemDto[]>('/api/partners', { signal })).map(toCarrier), retry });
export const useCarrierKpis = () => useQuery({ queryKey: [...moduleKeys.partners, 'kpis'], queryFn: async ({ signal }) => toCarrierKpis(await request<PartnerKpisDto>('/api/partners/kpis', { signal })) });
export const useCarrier = (id: string | null) =>
  useQuery({ queryKey: moduleKeys.partner(id ?? ''), queryFn: async ({ signal }) => toCarrierDetail(await request<PartnerDetailDto>(`/api/partners/${enc(id ?? '')}`, { signal })), enabled: !!id });

export const useCarrierAction = () =>
  useModuleMutation(moduleKeys.partners, ({ id, action, reason }: { id: string; action: 'approve' | 'block' | 'send-to-check'; reason?: string }) =>
    request(`/api/partners/${enc(id)}/${action}`, { method: 'POST', body: action === 'approve' ? {} : { reason } }),
  );
export const useRequestCarrierDocuments = () =>
  useModuleMutation(moduleKeys.partners, ({ id, typeCodes, note }: { id: string; typeCodes: string[]; note?: string }) =>
    request(`/api/partners/${enc(id)}/document-requests`, { method: 'POST', body: { typeCodes, note } }),
  );
export const useOfferTrip = () =>
  useModuleMutation(moduleKeys.partners, ({ id, tripId, price, note }: { id: string; tripId: string; price: Money; note?: string }) =>
    request(`/api/partners/${enc(id)}/offers`, { method: 'POST', body: { tripId, price, note } }),
  );
export const useInviteCarrier = () =>
  useModuleMutation(moduleKeys.partners, async (input: { name: string; country: string; email: string; city?: string; contactName?: string; phone?: string }) =>
    toCarrierDetail(await request<PartnerDetailDto>('/api/partners/invite', { method: 'POST', body: input })),
  );

/** The office records the carrier's answer: accept assigns the trip to the carrier, decline closes the offer. */
export const useOfferDecision = () =>
  useModuleMutation(moduleKeys.partners, ({ carrierId, offerId, decision, reason }: { carrierId: string; offerId: string; decision: 'accept' | 'decline'; reason?: string }) =>
    request(`/api/partners/${enc(carrierId)}/offers/${enc(offerId)}/${decision}`, { method: 'POST', body: decision === 'decline' ? { reason: reason || undefined } : {} }),
  );
export const useUpdateCarrier = () =>
  useModuleMutation(moduleKeys.partners, ({ id, input }: { id: string; input: UpdatePartnerDto }) => request(`/api/partners/${enc(id)}`, { method: 'PUT', body: input }));

// ---------------------------------------------------------------- code lists
export const useCodeLists = () =>
  useQuery({ queryKey: moduleKeys.codeLists, queryFn: async ({ signal }) => (await request<CodeListDto[]>('/api/code-lists', { signal })).map(toCodeList), retry });
export const useCodeListItems = (key: CodeListKey | null) =>
  useQuery({ queryKey: moduleKeys.codeItems(key ?? ''), queryFn: ({ signal }) => request<CodeListItem[]>(`/api/code-lists/${key}/items`, { signal }), enabled: !!key });

export function useAddCodeItem(key: CodeListKey) {
  return useModuleMutation(moduleKeys.codeLists, (input: { code: string; name: string; extra: string | null }) => request<CodeListItem>(`/api/code-lists/${key}/items`, { method: 'POST', body: input }));
}
export function useUpdateCodeItem(key: CodeListKey) {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (item: CodeListItem) =>
      request<CodeListItem>(`/api/code-lists/${key}/items/${enc(item.id)}`, { method: 'PUT', body: { name: item.name, extra: item.extra, active: item.active, version: item.version } }),
    onMutate: async (item) => {
      await qc.cancelQueries({ queryKey: moduleKeys.codeItems(key) });
      const prev = qc.getQueryData<CodeListItem[]>(moduleKeys.codeItems(key));
      qc.setQueryData<CodeListItem[]>(moduleKeys.codeItems(key), (xs) => xs?.map((x) => (x.id === item.id ? { ...x, active: item.active } : x)));
      return { prev };
    },
    onError: (_e, _v, ctx) => ctx?.prev && qc.setQueryData(moduleKeys.codeItems(key), ctx.prev),
    onSettled: () => qc.invalidateQueries({ queryKey: moduleKeys.codeItems(key) }),
  });
}

// ---------------------------------------------------------------- banks
export const useBankAccounts = () =>
  useQuery({ queryKey: [...moduleKeys.bank, 'accounts'], queryFn: async ({ signal }) => (await request<BankAccountDto[]>('/api/finance/bank-accounts', { signal })).map(toBankAccount), retry });
export const useBankTransactions = (accountId: string | null) =>
  useQuery({
    queryKey: [...moduleKeys.bank, 'tx', accountId ?? 'all'],
    queryFn: async ({ signal }) => (await request<BankTransactionDto[]>('/api/finance/bank-transactions', { query: { accountId: accountId ?? undefined }, signal })).map(toBankTransaction),
  });

export const useBankKpis = () => useQuery({ queryKey: [...moduleKeys.bank, 'kpis'], queryFn: ({ signal }) => request<BankKpisDto>('/api/finance/bank-transactions/kpis', { signal }) });

/** match = suggested invoice, match-cost = suggested cost, match-payroll = suggested payroll run, record-cost = a new cost of the given type. */
export const useBankAction = () =>
  useModuleMutation(moduleKeys.bank, ({ tx, action, costTypeCode, description }: { tx: BankTransaction; action: 'match' | 'match-cost' | 'match-payroll' | 'record-cost'; costTypeCode?: string; description?: string }) =>
    request(`/api/finance/bank-transactions/${enc(tx.id)}/${action}`, {
      method: 'POST',
      body:
        action === 'match'
          ? { invoiceId: tx.suggestion?.targetId }
          : action === 'match-cost'
            ? { costId: tx.suggestion?.targetId }
            : action === 'match-payroll'
              ? { runId: tx.suggestion?.targetId }
              : { costTypeCode, description: description || undefined },
    }),
  );
export const useImportStatement = () =>
  useModuleMutation(moduleKeys.bank, ({ file, accountId }: { file: File; accountId: string }) => {
    const fd = new FormData();
    fd.append('file', file);
    fd.append('accountId', accountId);
    return request<StatementImportDto>('/api/finance/bank-statements', { method: 'POST', body: fd });
  });

// ---------------------------------------------------------------- payroll
export const usePayrollRuns = () =>
  useQuery({ queryKey: [...moduleKeys.payroll, 'list'], queryFn: async ({ signal }) => (await request<PayrollRunListDto[]>('/api/finance/payroll/runs', { signal })).map(toPayrollSummary), retry });
export const usePayrollRun = (id: string | null) =>
  useQuery({ queryKey: moduleKeys.payrollRun(id ?? ''), queryFn: async ({ signal }) => toPayrollRun(await request<PayrollRunDto>(`/api/finance/payroll/runs/${enc(id ?? '')}`, { signal })), enabled: !!id });
export const usePayrollSettings = () =>
  useQuery({ queryKey: [...moduleKeys.payroll, 'settings'], queryFn: async ({ signal }) => toPayrollSettings(await request<PayrollSettingsDto>('/api/finance/payroll/settings', { signal })) });
export const usePayrollAction = () =>
  useModuleMutation(moduleKeys.payroll, ({ run, action }: { run: PayrollRun; action: 'approve' | 'mark-paid' | 'recalculate' }) =>
    request(`/api/finance/payroll/runs/${enc(run.id)}/${action}`, { method: 'POST', body: {} }),
  );
/** Accountant confirms the per diem and EUR rate (needed before approval); the run is recalculated with them. */
export const useConfirmPayrollRates = () =>
  useModuleMutation(moduleKeys.payroll, async ({ run }: { run: PayrollRun }) => {
    const st = await request<PayrollSettingsDto>('/api/finance/payroll/settings');
    await request('/api/finance/payroll/settings', { method: 'PUT', body: { perDiemAbroadEur: st.perDiemAbroadEur.amount, eurRsdRate: st.eurRsdRate, confirmedByAccountant: true, version: st.version } });
    return request(`/api/finance/payroll/runs/${enc(run.id)}/recalculate`, { method: 'POST', body: {} });
  });
/** Confirms one line's deduction, keeping its other values. */
export const useConfirmPayrollDeduction = () =>
  useModuleMutation(moduleKeys.payroll, ({ run, line }: { run: PayrollRun; line: PayrollLine }) =>
    request(`/api/finance/payroll/runs/${enc(run.id)}/lines/${enc(line.id)}`, {
      method: 'PUT',
      body: { daysAbroad: line.daysAbroad, overtime: line.overtime, deductions: line.deductions, deductionNote: line.deductionNote, deductionConfirmed: true },
    }),
  );
export const payrollFile = (run: PayrollRun, kind: 'export' | 'payment-order') => `/api/finance/payroll/runs/${enc(run.id)}/${kind}`;

// ---------------------------------------------------------------- VAT refunds
export const useVatRefunds = () =>
  useQuery({ queryKey: [...moduleKeys.vat, 'list'], queryFn: async ({ signal }) => (await request<VatRefundListDto[]>('/api/finance/vat-refunds', { signal })).map(toVatRefund), retry });
export const useVatRefund = (id: string | null) =>
  useQuery({ queryKey: moduleKeys.vatOne(id ?? ''), queryFn: async ({ signal }) => toVatRefundDetail(await request<VatRefundDetailDto>(`/api/finance/vat-refunds/${enc(id ?? '')}`, { signal })), enabled: !!id });
export const useVatKpis = () => useQuery({ queryKey: [...moduleKeys.vat, 'kpis'], queryFn: ({ signal }) => request<VatRefundKpisDto>('/api/finance/vat-refunds/kpis', { signal }) });
/** Fuel/toll card CSV (date, provider, country, description, category, vehicle, liters, gross, vat, vatRate, currency, plateOnReceipt). */
export const useImportCardTransactions = () =>
  useModuleMutation(moduleKeys.vat, (file: File) => {
    const fd = new FormData();
    fd.append('file', file);
    return request<CardImportResultDto>('/api/finance/card-transactions/import', { method: 'POST', body: fd });
  });
export const useVatAction = () =>
  useModuleMutation(moduleKeys.vat, ({ refund, action }: { refund: VatRefund; action: 'add-card-receipts' | 'submit' | 'mark-paid' }) =>
    request(`/api/finance/vat-refunds/${enc(refund.id)}/${action}`, { method: 'POST', body: {} }),
  );
export const useVatAppeal = () =>
  useModuleMutation(moduleKeys.vat, ({ refund, note }: { refund: VatRefund; note: string }) => request(`/api/finance/vat-refunds/${enc(refund.id)}/appeal`, { method: 'POST', body: { note } }));
export const useVatDecision = () =>
  useModuleMutation(moduleKeys.vat, ({ refund, approved, approvedVat, reason }: { refund: VatRefund; approved: boolean; approvedVat?: Money; reason?: string }) =>
    request(`/api/finance/vat-refunds/${enc(refund.id)}/decision`, { method: 'POST', body: { approved, approvedVat: approvedVat?.amount, reason } }),
  );
export const useRemoveVatReceipt = () =>
  useModuleMutation(moduleKeys.vat, ({ refund, receiptId }: { refund: VatRefundDetail; receiptId: string }) =>
    request(`/api/finance/vat-refunds/${enc(refund.id)}/lines/${enc(receiptId)}`, { method: 'DELETE' }),
  );
export const useCreateVatRefund = () =>
  useModuleMutation(moduleKeys.vat, async (input: { country: string; periodFrom: string; periodTo: string }) =>
    toVatRefund((await request<VatRefundDetailDto>('/api/finance/vat-refunds', { method: 'POST', body: input })).request),
  );

// ---------------------------------------------------------------- excise
export const useExciseQuarters = () =>
  useQuery({ queryKey: [...moduleKeys.excise, 'list'], queryFn: async ({ signal }) => (await request<ExciseListDto[]>('/api/finance/excise-refunds', { signal })).map(toExciseSummary), retry });
export const useExciseRefund = (key: string | null) => {
  const yq = key ? parseExciseKey(key) : null;
  return useQuery({
    queryKey: moduleKeys.exciseOne(key ?? ''),
    queryFn: async ({ signal }) => toExciseRefund(await request<ExciseDetailDto>(`/api/finance/excise-refunds/${yq!.year}/${yq!.quarter}`, { signal }), yq!.year, yq!.quarter),
    enabled: !!yq,
  });
};
export const useConfirmExcise = () =>
  useModuleMutation(moduleKeys.excise, ({ e, mileageRecords, specificationSigned }: { e: ExciseRefund; mileageRecords: boolean; specificationSigned: boolean }) =>
    request(`/api/finance/excise-refunds/${e.year}/${e.quarter}/confirm`, { method: 'POST', body: { mileageRecords, specificationSigned } }),
  );
export const useExciseAction = () =>
  useModuleMutation(moduleKeys.excise, ({ e, action }: { e: ExciseRefund; action: 'submit' | 'mark-paid' }) => request(`/api/finance/excise-refunds/${e.year}/${e.quarter}/${action}`, { method: 'POST', body: {} }));
export const useExciseDecision = () =>
  useModuleMutation(moduleKeys.excise, ({ e, approved, approvedAmount, note }: { e: ExciseRefund; approved: boolean; approvedAmount?: string; note?: string }) =>
    request(`/api/finance/excise-refunds/${e.year}/${e.quarter}/decision`, { method: 'POST', body: { approved, approvedAmount, note } }),
  );
/** Accountant confirms the excise rate per litre (the server refuses a submit until then). */
export const useConfirmExciseRate = () =>
  useModuleMutation(moduleKeys.excise, async () => {
    const st = await request<{ ratePerLiter: Money; version: number }>('/api/finance/excise-settings');
    return request('/api/finance/excise-settings', { method: 'PUT', body: { ratePerLiter: st.ratePerLiter, confirmedByAccountant: true, version: st.version } });
  });
export const exciseSpecification = (e: ExciseRefund) => `/api/finance/excise-refunds/${e.year}/${e.quarter}/specification`;
