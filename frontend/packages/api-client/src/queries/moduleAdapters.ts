/** DTO → view model mappings for the office modules (see moduleDtos.ts for the wire shapes). */
import type {
  BankAccountDto,
  BankTransactionDto,
  CodeListDto,
  ExciseDetailDto,
  ExciseListDto,
  LaneDto,
  PartnerDetailDto,
  PartnerKpisDto,
  PartnerListItemDto,
  PayrollLineDto,
  PayrollRunDto,
  PayrollRunListDto,
  PayrollSettingsDto,
  VatRefundDetailDto,
  VatRefundListDto,
} from '../moduleDtos';
import type {
  BankAccount,
  BankTransaction,
  Carrier,
  CarrierDetail,
  CarrierKpis,
  CarrierLane,
  CarrierStatus,
  CodeListSummary,
  ExciseRefund,
  ExciseSummary,
  PayrollLine,
  PayrollRun,
  PayrollRunSummary,
  PayrollSettings,
  VatRefund,
  VatRefundDetail,
} from '../moduleTypes';
import type { Money, Msg } from '../types';

const amountOf = (v: Money | string | number | null | undefined) => (v == null ? '0' : typeof v === 'object' ? v.amount : String(v));
const sum = (xs: string[]) => xs.reduce((a, x) => a + Number(x), 0).toFixed(2);

// ---------- partners
const STATUS: Record<PartnerListItemDto['status'], CarrierStatus> = { approved: 'active', pendingCheck: 'pending', blocked: 'blocked' };
export const toCarrierStatusDto = (s: CarrierStatus) => (Object.keys(STATUS) as PartnerListItemDto['status'][]).find((k) => STATUS[k] === s)!;
const toLane = (l: LaneDto): CarrierLane => ({ from: l.fromCountry, to: l.toCountry, trips90d: l.trips, priceMin: l.priceMin, priceMax: l.priceMax });

export function toCarrier(d: PartnerListItemDto): Carrier {
  const lanes = d.lanes.length ? d.lanes : d.mainLane ? [d.mainLane] : [];
  return {
    id: d.id,
    name: d.name,
    country: d.country,
    city: d.city,
    contactName: d.contactName ?? '',
    phone: d.phone ?? '',
    email: d.email ?? '',
    fleet: d.fleetDescription ?? '',
    status: STATUS[d.status],
    memberSince: d.since ?? null,
    lanes: lanes.map(toLane),
    trips90d: d.trips90,
    onTimePercent: d.onTimePercent,
    docsOnTimePercent: d.documentsPercent,
    cmrInsuranceValidTo: d.cmrPolicy?.validUntil ?? null,
    cmrExpiringSoon: d.cmrPolicy?.expiringSoon ?? false,
    licenseValidTo: d.licenceValidUntil,
    note: d.statusNote ?? null,
    cmrNote: d.cmrPolicy?.note ?? null,
    version: d.version ?? null,
  };
}
export const toCarrierDetail = (d: PartnerDetailDto): CarrierDetail => ({
  ...toCarrier(d.partner),
  rating: d.rating ?? [],
  documents: (d.documents ?? []).map((x) => ({ id: x.id, typeCode: x.typeCode, validUntil: x.validUntil, state: x.status })),
  lastTrips: (d.lastTrips ?? []).map((x) => ({ tripId: x.tripId, number: x.number, completedAt: x.completedAt, onTime: x.onTime })),
  offers: (d.offers ?? []).map((o) => ({ id: o.id, tripNumber: o.tripNumber, price: o.price, state: o.status, declineReason: o.declineReason ?? null })),
});
export const toCarrierKpis = (k: PartnerKpisDto): CarrierKpis => ({ active: k.approved, pending: k.pendingCheck, blocked: k.blocked, avgOnTimePercent: k.avgOnTimePercent, cmrExpiring30d: k.cmrExpiring30d });

// ---------- code lists
export const toCodeList = (d: CodeListDto): CodeListSummary => ({ code: d.code, itemCount: d.itemCount, activeCount: d.activeCount, extraLabelCode: d.extraLabelCode ?? null });

// ---------- banks
export const toBankAccount = (d: BankAccountDto): BankAccount => ({ id: d.id, bankName: d.bankName, number: d.number, currency: d.currency, balance: d.balance, primary: d.isMain, lastStatement: d.lastStatement });
export const toBankTransaction = (d: BankTransactionDto): BankTransaction => ({
  id: d.id,
  accountId: d.accountId,
  date: d.date,
  counterparty: d.counterpartyName,
  counterpartyAccount: d.counterpartyAccount,
  reference: d.reference ?? '',
  description: d.description ?? '',
  amount: d.amount,
  state: d.status,
  suggestion: d.suggestion && {
    kind: d.suggestion.kind,
    targetId: d.suggestion.targetId,
    documentNumber: d.suggestion.targetNumber,
    counterparty: d.suggestion.partyName,
    amount: d.suggestion.amount,
    confidence: d.suggestion.confidence,
    reasons: d.suggestion.reasons ?? [],
  },
  matched: d.matched,
});

// ---------- payroll
export const toPayrollSummary = (d: PayrollRunListDto): PayrollRunSummary => ({ id: d.id, month: d.period, state: d.status, dueDate: d.dueDate });
const toPayrollLine = (l: PayrollLineDto): PayrollLine => ({
  id: l.id,
  driverId: l.driverId,
  driverName: l.driverName,
  vehicle: l.vehicleLabel,
  baseSalary: amountOf(l.basePay),
  daysAbroad: l.daysAbroad,
  daysAbroadComputed: l.daysAbroadComputed,
  perDiemEur: amountOf(l.perDiemEur),
  perDiemRsd: amountOf(l.perDiemRsd),
  overtime: amountOf(l.overtime),
  deductions: amountOf(l.deductions),
  deductionNote: l.deductionNote ?? null,
  deductionConfirmed: l.deductionConfirmed,
  total: amountOf(l.total),
});
/** Payroll money is in RSD; warnings carry a bare amount, so the currency is added for formatting. */
const withRsd = (m: Msg): Msg => (m.params?.amount && !m.params.currency ? { ...m, params: { ...m.params, currency: 'RSD' } } : m);
export function toPayrollRun(d: PayrollRunDto): PayrollRun {
  const lines = d.lines.map(toPayrollLine);
  const t = d.totals;
  return {
    ...toPayrollSummary(d),
    approvedAt: d.approvedAt ?? null,
    paidAt: d.paidAt ?? null,
    lines,
    totals: t
      ? { baseSalary: t.basePay.amount, perDiemRsd: t.perDiemRsd.amount, overtime: t.overtime.amount, deductions: t.deductions.amount, total: t.total.amount, daysAbroad: t.daysAbroad }
      : {
          baseSalary: sum(lines.map((l) => l.baseSalary)),
          perDiemRsd: sum(lines.map((l) => l.perDiemRsd)),
          overtime: sum(lines.map((l) => l.overtime)),
          deductions: sum(lines.map((l) => l.deductions)),
          total: sum(lines.map((l) => l.total)),
          daysAbroad: lines.reduce((a, l) => a + l.daysAbroad, 0),
        },
    warnings: (d.warnings ?? []).map(withRsd),
    ratesConfirmed: d.ratesConfirmed,
    canApprove: d.canApprove ?? true,
  };
}
export const toPayrollSettings = (d: PayrollSettingsDto): PayrollSettings => ({
  perDiemAbroadEur: amountOf(d.perDiemAbroadEur),
  eurRsdRate: String(d.eurRsdRate),
  confirmed: d.confirmedByAccountant,
});

// ---------- VAT refund
export const toVatRefund = (d: VatRefundListDto): VatRefund => ({
  id: d.id,
  number: d.number,
  country: d.country,
  periodFrom: d.periodFrom,
  periodTo: d.periodTo,
  vatRate: d.vatRate,
  receiptsCount: d.receipts,
  gross: d.gross,
  vat: d.vat,
  state: d.status,
  deadline: d.deadline,
  submittedAt: d.submittedAt ?? null,
  decidedAt: d.decidedAt ?? null,
});
export const toVatRefundDetail = (d: VatRefundDetailDto): VatRefundDetail => ({
  ...toVatRefund(d.request),
  receipts: d.lines.map((l) => ({ id: l.cardTransactionId, date: l.date, description: l.description, vehicle: l.vehicleLabel ?? '', gross: l.gross, vat: l.vat, category: l.category })),
  issue: d.missingNote ?? null,
  rejection: d.rejectionReason ?? null,
  approvedVat: d.approvedVat ?? null,
  appealDeadline: d.appealDeadline ?? null,
  availableReceipts: d.availableReceipts ?? null,
});

// ---------- excise
export const exciseKey = (year: number, quarter: number) => `${year}-Q${quarter}`;
export const parseExciseKey = (key: string) => {
  const m = /^(\d{4})-Q([1-4])$/.exec(key);
  return m ? { year: Number(m[1]), quarter: Number(m[2]) } : null;
};
export const toExciseSummary = (d: ExciseListDto): ExciseSummary => ({ key: exciseKey(d.year, d.quarter), year: d.year, quarter: d.quarter, state: d.status, liters: d.liters, receipts: d.receipts, amount: d.amount, deadline: d.deadline });
export function toExciseRefund(d: ExciseDetailDto, year: number, quarter: number): ExciseRefund {
  const lines = d.vehicles.map((v) => ({ vehicleId: v.vehicleId, plate: v.label, vehicleType: v.typeDescription, category: v.category, liters: v.liters, receipts: v.receipts, amount: amountOf(v.amount), warnings: v.warnings ?? [] }));
  return {
    key: exciseKey(d.year ?? year, d.quarter ?? quarter),
    year: d.year ?? year,
    quarter: d.quarter ?? quarter,
    state: d.status,
    rate: d.rate,
    rateConfirmed: d.rateConfirmed,
    deadline: d.deadline,
    lines,
    totals: {
      liters: d.totalLiters ?? lines.reduce((a, l) => a + l.liters, 0),
      receipts: d.totalReceipts ?? lines.reduce((a, l) => a + l.receipts, 0),
      amount: d.totalAmount?.amount ?? sum(lines.map((l) => l.amount)),
      warnings: lines.reduce((a, l) => a + l.warnings.length, 0),
    },
    checks: d.conditions ?? [],
    quarterEnded: d.quarterEnded ?? true,
  };
}
