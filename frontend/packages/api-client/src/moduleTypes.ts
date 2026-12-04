/**
 * View models for the office modules: carrier network, code lists, banks, payroll, foreign VAT refund and
 * excise refund. The wire shapes are in `moduleDtos.ts` (the backend's planned API); `queries/moduleAdapters.ts`
 * maps one to the other.
 */
import type { TextOrMsg } from './moduleDtos';
import type { Money, Msg } from './types';

// ---------- carrier network ----------
export type CarrierStatus = 'active' | 'pending' | 'blocked';
export interface CarrierLane {
  from: string;
  to: string;
  trips90d: number;
  priceMin: Money | null;
  priceMax: Money | null;
}
export interface Carrier {
  id: string;
  name: string;
  country: string;
  city: string;
  contactName: string;
  phone: string;
  email: string;
  fleet: string;
  status: CarrierStatus;
  memberSince: number | null;
  lanes: CarrierLane[];
  trips90d: number;
  onTimePercent: number | null;
  docsOnTimePercent: number | null;
  cmrInsuranceValidTo: string | null;
  cmrExpiringSoon: boolean;
  licenseValidTo: string | null;
  note: TextOrMsg | null;
  cmrNote: string | null;
  /** concurrency token for PUT /api/partners/{id} */
  version: number | null;
}
export type CarrierDocState = 'valid' | 'expiring' | 'expired' | 'missing';
export interface CarrierDetail extends Carrier {
  rating: { code: string; value: number }[];
  documents: { id: string; typeCode: string; validUntil: string | null; state: CarrierDocState }[];
  lastTrips: { tripId: string; number: string; completedAt: string; onTime: boolean }[];
  offers: { id: string; tripNumber: string; price: Money; state: 'offered' | 'accepted' | 'declined'; declineReason: string | null }[];
}
export interface CarrierKpis {
  active: number;
  pending: number;
  blocked: number;
  avgOnTimePercent: number | null;
  cmrExpiring30d: number;
}

// ---------- code lists ----------
/** List code (goodsTypes, vehicleBodies, costTypes, …); the UI translates it. Backend: GET /api/code-lists. */
export type CodeListKey = string;
export interface CodeListSummary {
  code: CodeListKey;
  itemCount: number;
  activeCount?: number;
  /** Names the optional third column (handling, capacity, ledgerAccount, …); null = the list has no extra column. */
  extraLabelCode: string | null;
}
export interface CodeListItem {
  id: string;
  list?: string;
  code: string;
  name: string;
  extra: string | null;
  usageCount: number;
  active: boolean;
  version: number;
}

// ---------- banks ----------
export interface BankAccount {
  id: string;
  bankName: string;
  number: string;
  currency: string;
  balance: Money;
  primary: boolean;
  lastStatement: { number: string; date: string } | null;
}
export interface BankSuggestion {
  kind: 'invoice' | 'cost' | 'payroll';
  targetId: string;
  documentNumber: string;
  counterparty: string;
  amount: Money;
  confidence: 'high' | 'medium' | 'low';
  /** reason codes, translated under banks.reason.<code> */
  reasons: string[];
}
export interface BankTransaction {
  id: string;
  accountId: string;
  date: string;
  counterparty: string;
  counterpartyAccount: string | null;
  reference: string;
  description: string;
  /** signed: negative is an outgoing payment */
  amount: Money;
  state: 'open' | 'matched' | 'recordedAsCost';
  suggestion: BankSuggestion | null;
  matched: { kind: string; targetId: string; targetNumber: string } | null;
}

// ---------- payroll ----------
export type PayrollState = 'draft' | 'approved' | 'paid';
export interface PayrollRunSummary {
  id: string;
  month: string;
  state: PayrollState;
  dueDate: string;
}
export interface PayrollLine {
  id: string;
  driverId: string;
  driverName: string;
  vehicle: string | null;
  baseSalary: string;
  daysAbroad: number;
  daysAbroadComputed: number;
  perDiemEur: string;
  perDiemRsd: string;
  overtime: string;
  deductions: string;
  deductionNote: string | null;
  deductionConfirmed: boolean;
  total: string;
}
export interface PayrollRun extends PayrollRunSummary {
  approvedAt: string | null;
  paidAt: string | null;
  lines: PayrollLine[];
  totals: { baseSalary: string; perDiemRsd: string; overtime: string; deductions: string; total: string; daysAbroad: number };
  warnings: Msg[];
  ratesConfirmed: boolean;
  /** false while a blocking warning is open (the server refuses approval) */
  canApprove: boolean;
}
export interface PayrollSettings {
  perDiemAbroadEur: string;
  eurRsdRate: string;
  confirmed: boolean;
}

// ---------- foreign VAT refund ----------
export type VatRefundState = 'draft' | 'submitted' | 'approved' | 'rejected' | 'appeal' | 'paid';
export interface VatRefund {
  id: string;
  number: string;
  country: string;
  periodFrom: string;
  periodTo: string;
  vatRate: number;
  receiptsCount: number;
  gross: Money;
  vat: Money;
  state: VatRefundState;
  deadline: string;
  submittedAt: string | null;
  decidedAt: string | null;
}
export interface VatReceipt {
  id: string;
  date: string;
  description: string;
  vehicle: string;
  gross: Money;
  vat: Money;
  category: string;
}
export interface VatRefundDetail extends VatRefund {
  receipts: VatReceipt[];
  issue: TextOrMsg | null;
  rejection: TextOrMsg | null;
  approvedVat: Money | null;
  appealDeadline: string | null;
  availableReceipts: number | null;
}

// ---------- excise refund ----------
export type ExciseState = 'open' | 'submitted' | 'approved' | 'paid';
export interface ExciseSummary {
  /** "2026-Q4", used in the URL */
  key: string;
  year: number;
  quarter: number;
  state: ExciseState;
  liters: number;
  receipts: number;
  amount: Money;
  deadline: string;
}
export interface ExciseLine {
  vehicleId: string;
  plate: string;
  vehicleType: string;
  category: string;
  liters: number;
  receipts: number;
  amount: string;
  warnings: Msg[];
}
export interface ExciseRefund {
  key: string;
  year: number;
  quarter: number;
  state: ExciseState;
  rate: Money;
  rateConfirmed: boolean;
  deadline: string;
  lines: ExciseLine[];
  totals: { liters: number; receipts: number; amount: string; warnings: number };
  checks: { code: string; ok: boolean }[];
  /** submit is refused until the quarter has ended */
  quarterEnded: boolean;
}
