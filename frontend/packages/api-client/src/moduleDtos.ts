/**
 * Wire shapes of the office-module API, matching backend/openapi.json (regenerated 2026-12-04, 164 paths). The mocks serve exactly these; `queries/moduleAdapters.ts` maps them to the screens' view models,
 * so a rename on the server is one change there.
 */
import type { Money, Msg } from './types';

/** Notes the server may send as a message code or as text the user typed. */
export type TextOrMsg = string | Msg;

// ---------- partners ----------
export type PartnerStatusDto = 'pendingCheck' | 'approved' | 'blocked';
export interface LaneDto {
  fromCountry: string;
  toCountry: string;
  trips: number;
  priceMin: Money | null;
  priceMax: Money | null;
}
export interface PartnerListItemDto {
  id: string;
  name: string;
  city: string;
  country: string;
  contactName: string | null;
  phone: string | null;
  email: string | null;
  fleetDescription: string | null;
  status: PartnerStatusDto;
  statusNote?: TextOrMsg | null;
  trips90: number;
  onTimePercent: number | null;
  documentsPercent: number | null;
  mainLane: LaneDto | null;
  lanes: LaneDto[];
  cmrPolicy: { validUntil: string; note: string | null; expiringSoon: boolean } | null;
  licenceValidUntil: string | null;
  /** year the carrier joined the network */
  since: number | null;
  version?: number;
}
export interface PartnerOfferDto {
  id: string;
  tripId: string;
  tripNumber: string;
  price: Money;
  note?: string | null;
  status: 'offered' | 'accepted' | 'declined';
  declineReason?: string | null;
  createdAt: string;
}
/** The detail wraps the list item in `partner`. */
export interface PartnerDetailDto {
  partner: PartnerListItemDto;
  rating: { code: string; value: number }[];
  documents: { id: string; typeCode: string; validUntil: string | null; status: 'valid' | 'expiring' | 'expired' | 'missing' }[];
  documentRequests: { id: string; typeCodes: string[]; note?: string | null; status: 'open' | 'fulfilled'; requestedAt: string }[];
  lastTrips: { tripId: string; number: string; fromCountry?: string; toCountry?: string; completedAt: string; onTime: boolean; documentsComplete?: boolean }[];
  offers: PartnerOfferDto[];
}
export interface UpdatePartnerDto {
  fleetDescription: string | null;
  contactName: string | null;
  phone: string | null;
  email: string | null;
  cmrPolicy: { validUntil: string; note: string | null } | null;
  licenceValidUntil: string | null;
  version: number;
}
export interface PartnerKpisDto {
  approved: number;
  pendingCheck: number;
  blocked: number;
  avgOnTimePercent: number | null;
  cmrExpiring30d: number;
  trips90?: number;
}

// ---------- code lists (live in the backend) ----------
export interface CodeListDto {
  code: string;
  itemCount: number;
  activeCount?: number;
  extraLabelCode?: string | null;
}

// ---------- banks ----------
export interface BankAccountDto {
  id: string;
  bankName: string;
  currency: string;
  number: string;
  isMain: boolean;
  balance: Money;
  lastStatement: { number: string; date: string } | null;
  openTransactions?: number;
}
export interface BankTransactionDto {
  id: string;
  accountId: string;
  date: string;
  counterpartyName: string;
  counterpartyAccount: string | null;
  reference: string | null;
  description: string | null;
  /** signed: negative is an outgoing payment */
  amount: Money;
  status: 'open' | 'matched' | 'recordedAsCost';
  suggestion: { kind: 'invoice' | 'cost' | 'payroll'; targetId: string; targetNumber: string; partyName: string; amount: Money; confidence: 'high' | 'medium' | 'low'; reasons: string[]; remainingAfter?: Money | null } | null;
  matched: { kind: string; targetId: string; targetNumber: string; costTypeCode?: string | null } | null;
}
export interface BankKpisDto {
  open: number;
  openIncoming: number;
  openOutgoing: number;
  withSuggestion: number;
  matchedThisMonth: number;
  balances: Money[];
  lastStatementDate: string | null;
}
export interface StatementImportDto {
  statementId: string;
  number: string;
  date: string;
  lines: number;
  skippedDuplicates?: number;
  matchedSuggestions: number;
}

// ---------- payroll ----------
export type PayrollStatusDto = 'draft' | 'approved' | 'paid';
export interface PayrollTotalsDto {
  basePay: Money;
  perDiemEur: Money;
  perDiemRsd: Money;
  overtime: Money;
  deductions: Money;
  total: Money;
  daysAbroad: number;
  employees: number;
}
export interface PayrollRunListDto {
  id: string;
  number?: string;
  period: string;
  status: PayrollStatusDto;
  dueDate: string;
  totals?: PayrollTotalsDto;
  approvedAt?: string | null;
  paidAt?: string | null;
}
export interface PayrollLineDto {
  id: string;
  driverId: string;
  driverName: string;
  vehicleLabel: string | null;
  basePay: Money;
  daysAbroadComputed: number;
  daysAbroad: number;
  perDiemEur: Money;
  perDiemRsd: Money;
  overtime: Money;
  deductions: Money;
  deductionNote?: string | null;
  deductionConfirmed: boolean;
  basePayMissing?: boolean;
  daysAbroadOverridden?: boolean;
  openTrips?: string[];
  total: Money;
}
export interface PayrollRunDto {
  id: string;
  number?: string;
  period: string;
  status: PayrollStatusDto;
  dueDate: string;
  approvedAt?: string | null;
  paidAt?: string | null;
  lines: PayrollLineDto[];
  totals?: PayrollTotalsDto;
  /** every warning has params.blocking = "true" | "false"; blocking ones stop approval */
  warnings: Msg[];
  ratesConfirmed: boolean;
  canApprove?: boolean;
}
export interface PayrollSettingsDto {
  perDiemAbroadEur: Money;
  eurRsdRate: string;
  confirmedByAccountant: boolean;
  version?: number;
}

// ---------- foreign VAT refund ----------
export type VatStatusDto = 'draft' | 'submitted' | 'approved' | 'rejected' | 'appeal' | 'paid';
export interface VatRefundListDto {
  id: string;
  number: string;
  country: string;
  periodFrom: string;
  periodTo: string;
  vatRate: number;
  receipts: number;
  gross: Money;
  vat: Money;
  status: VatStatusDto;
  submittedAt?: string | null;
  decidedAt?: string | null;
  deadline: string;
  daysToDeadline?: number;
}
/** The detail wraps the list item in `request`. */
export interface VatRefundDetailDto {
  request: VatRefundListDto;
  lines: { cardTransactionId: string; date: string; description: string; vehicleLabel: string | null; gross: Money; vat: Money; vatRate?: number; category: string; provider?: string }[];
  missingNote?: TextOrMsg | null;
  rejectionReason?: TextOrMsg | null;
  approvedVat?: Money | null;
  appealDeadline?: string | null;
  appealNote?: string | null;
  paidAt?: string | null;
  availableReceipts?: number;
  version?: number;
}

export interface VatRefundKpisDto {
  /** VAT in draft, submitted and appeal claims */
  inProgress: Money;
  approvedUnpaid: Money;
  refundedThisYear: Money;
  drafts: number;
  nextDeadline: string | null;
  /** foreign card receipts with VAT not yet on a claim */
  availableReceipts: number;
}
export interface CardImportResultDto {
  imported: number;
  skippedDuplicates: number;
  errors: Msg[];
}

// ---------- excise refund ----------
export type ExciseStatusDto = 'open' | 'submitted' | 'approved' | 'paid';
export interface ExciseListDto {
  year: number;
  quarter: number;
  status: ExciseStatusDto;
  liters: number;
  receipts: number;
  amount: Money;
  deadline: string;
  submittedAt?: string | null;
  paidAt?: string | null;
}
export interface ExciseDetailDto {
  year: number;
  quarter: number;
  status: ExciseStatusDto;
  rate: Money;
  rateConfirmed: boolean;
  vehicles: { vehicleId: string; label: string; typeDescription: string; category: 'N1' | 'N2' | 'N3'; liters: number; receipts: number; eligibleLiters?: number; amount: Money; warnings: Msg[] }[];
  totalLiters?: number;
  totalReceipts?: number;
  totalAmount?: Money;
  conditions: { code: string; ok: boolean }[];
  periodFrom?: string;
  periodTo?: string;
  deadline: string;
  quarterEnded?: boolean;
  submittedAt?: string | null;
  decidedAt?: string | null;
  approvedAmount?: Money | null;
  paidAt?: string | null;
  version?: number | null;
}
