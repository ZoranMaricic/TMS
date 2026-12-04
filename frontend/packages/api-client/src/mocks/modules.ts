/**
 * Mock data + routes for the office modules (partners, code lists, banks, payroll, foreign VAT refund, excise).
 * Routes and shapes follow backend/openapi.json (moduleDtos.ts); codes follow backend/MESSAGE-CODES.md §12–13.
 * Mock "today" is 2026-12-01. Names, descriptions and fleet text are master data and stay as entered (Serbian).
 */
import { delay, http, HttpResponse, type JsonBodyType } from 'msw';
import type {
  BankAccountDto,
  BankTransactionDto,
  ExciseDetailDto,
  ExciseListDto,
  LaneDto,
  PartnerDetailDto,
  PartnerListItemDto,
  PayrollLineDto,
  PayrollRunDto,
  VatRefundDetailDto,
  VatRefundListDto,
} from '../moduleDtos';
import type { CodeListItem, CodeListKey } from '../moduleTypes';
import type { Money, Msg } from '../types';
import { mockConfig } from './config';
import { db } from './db';

const TODAY = '2026-12-01';
const msg = (code: string, params: Record<string, string> = {}): Msg => ({ code, params });
/** Mock records are flat; the API nests the list item in the detail (`partner`, `request`). */
type PartnerRec = PartnerListItemDto & Omit<PartnerDetailDto, 'partner'>;
type VatRec = VatRefundListDto & Omit<VatRefundDetailDto, 'request'>;
const m = (amount: number, currency: string): Money => ({ amount: amount.toFixed(2), currency });
const lane = (fromCountry: string, toCountry: string, trips: number, min: number, max: number): LaneDto => ({ fromCountry, toCountry, trips, priceMin: m(min, 'EUR'), priceMax: m(max, 'EUR') });
const days = (from: string, to: string) => Math.round((Date.parse(`${to}T00:00:00Z`) - Date.parse(`${from}T00:00:00Z`)) / 86_400_000);

// ---------------------------------------------------------------- partners
type DocRow = [typeCode: string, validUntil: string | null];
function docStatus(validUntil: string | null): PartnerRec['documents'][number]['status'] {
  if (!validUntil) return 'missing';
  const d = days(TODAY, validUntil);
  return d < 0 ? 'expired' : d <= 30 ? 'expiring' : 'valid';
}
interface P {
  id: string;
  name: string;
  country: string;
  city: string;
  contactName: string;
  phone: string;
  email: string;
  fleet: string;
  status: PartnerRec['status'];
  since: number;
  lanes: LaneDto[];
  trips90: number;
  onTime: number | null;
  docs: number | null;
  damages?: number;
  cmr: string | null;
  licence: string | null;
  contract?: string | null;
  atp?: string | null | undefined;
  trips?: [string, string, boolean][];
  note?: string;
}
function partner(p: P): PartnerRec {
  const docRows: DocRow[] = [
    ['D10', p.cmr],
    ['D11', p.licence],
    ['D13', p.contract === undefined ? '2027-12-31' : p.contract],
    ...(p.atp !== undefined ? ([['D14', p.atp]] as DocRow[]) : []),
  ];
  return {
    id: p.id,
    name: p.name,
    city: p.city,
    country: p.country,
    contactName: p.contactName,
    phone: p.phone,
    email: p.email,
    fleetDescription: p.fleet,
    status: p.status,
    statusNote: p.note ?? null,
    trips90: p.trips90,
    onTimePercent: p.onTime,
    documentsPercent: p.docs,
    mainLane: p.lanes[0] ?? null,
    lanes: p.lanes,
    cmrPolicy: p.cmr ? { validUntil: p.cmr, note: null, expiringSoon: docStatus(p.cmr) !== 'valid' } : null,
    licenceValidUntil: p.licence,
    since: p.since,
    version: 1,
    rating: [
      { code: 'onTime', value: p.onTime ?? 0 },
      { code: 'documents', value: p.docs ?? 0 },
      { code: 'trips90', value: p.trips90 },
    ],
    documents: docRows.map(([typeCode, validUntil]) => ({ id: `${p.id}-${typeCode}`, typeCode, validUntil, status: docStatus(validUntil) })),
    documentRequests: [],
    // c-01 has one open offer, so the accept / decline flow can be shown
    lastTrips: (p.trips ?? []).map(([number, completedAt, onTime]) => ({ tripId: number, number, completedAt: `${completedAt}T15:00:00+00:00`, onTime, documentsComplete: true })),
    offers: p.id === 'c-01' ? [{ id: 'of-c01-1', tripId: 'T-0421', tripNumber: 'T-0421', price: m(1050, 'EUR'), note: null, status: 'offered', declineReason: null, createdAt: '2026-11-30T09:00:00+00:00' }] : [],
  };
}
function partners(): PartnerRec[] {
  return [
    partner({ id: 'c-01', name: 'Petrović Trans d.o.o.', country: 'RS', city: 'Smederevo', contactName: 'Zoran Petrović', phone: '+381 26 611 300', email: 'dispo@petrovictrans.example', fleet: '12 tegljača · cerada', status: 'approved', since: 2021, lanes: [lane('RS', 'HU', 14, 980, 1120), lane('RS', 'RO', 6, 720, 860), lane('RS', 'RS', 9, 380, 460)], trips90: 29, onTime: 96, docs: 97, cmr: '2027-03-31', licence: '2028-06-30', trips: [['T-0392', '2026-11-26', true], ['T-0386', '2026-11-19', true]] }),
    partner({ id: 'c-02', name: 'Dunav Cargo d.o.o.', country: 'RS', city: 'Subotica', contactName: 'Zoran Ilić', phone: '+381 24 555 010', email: 'cargo@dunav.example', fleet: '8 tegljača · cerada, 2 hladnjače', status: 'approved', since: 2022, lanes: [lane('RS', 'AT', 8, 1350, 1520), lane('RS', 'DE', 3, 2100, 2350)], trips90: 14, onTime: 89, docs: 84, damages: 1, cmr: '2026-12-20', licence: '2027-09-30', trips: [['T-0398', '2026-11-28', false]] }),
    partner({ id: 'c-03', name: 'Adria Freight d.o.o.', country: 'HR', city: 'Zagreb', contactName: 'Marina Kovač', phone: '+385 1 640 2210', email: 'dispo@adriafreight.example', fleet: '20 tegljača · cerada, mega', status: 'approved', since: 2023, lanes: [lane('RS', 'HR', 11, 640, 760), lane('RS', 'SI', 5, 880, 990)], trips90: 18, onTime: 91, docs: 92, cmr: '2027-01-15', licence: '2027-11-30', trips: [['T-0388', '2026-11-21', true]] }),
    partner({ id: 'c-04', name: 'Rila Logistics EOOD', country: 'BG', city: 'Plovdiv', contactName: 'Petar Dimitrov', phone: '+359 32 640 118', email: 'ops@rila.example', fleet: '15 tegljača · cerada', status: 'approved', since: 2022, lanes: [lane('RS', 'BG', 9, 690, 820), lane('BG', 'RS', 4, 610, 700)], trips90: 13, onTime: 93, docs: 95, cmr: '2027-05-20', licence: '2027-05-20', trips: [['T-0412', '2026-11-30', true]] }),
    partner({ id: 'c-05', name: 'Vardar Trans DOOEL', country: 'MK', city: 'Skoplje', contactName: 'Goran Stojanovski', phone: '+389 2 3110 455', email: 'vardar@vardartrans.example', fleet: '6 tegljača · cerada', status: 'approved', since: 2024, lanes: [lane('RS', 'MK', 7, 540, 620), lane('RS', 'GR', 2, 1180, 1260)], trips90: 9, onTime: 87, docs: 78, damages: 1, cmr: '2026-12-12', licence: '2027-02-28', trips: [['T-0401', '2026-11-27', true]] }),
    partner({ id: 'c-06', name: 'Vukić Trans d.o.o.', country: 'RS', city: 'Čačak', contactName: 'Nenad Vukić', phone: '+381 32 340 221', email: 'nenad@vukictrans.example', fleet: '4 tegljača · cerada', status: 'approved', since: 2020, lanes: [lane('RS', 'RS', 12, 360, 420), lane('RS', 'BA', 4, 480, 560)], trips90: 16, onTime: 95, docs: 98, cmr: '2027-08-31', licence: '2028-01-31', trips: [['T-0405', '2026-11-29', true]] }),
    partner({ id: 'c-07', name: 'Sava Trans Logistik d.o.o.', country: 'RS', city: 'Šabac', contactName: 'Ivana Marković', phone: '+381 15 300 812', email: 'ivana@savatrans.example', fleet: '3 hladnjače', status: 'pendingCheck', since: 2026, lanes: [lane('RS', 'ME', 3, 820, 900)], trips90: 3, onTime: 82, docs: 70, cmr: '2027-04-30', licence: '2027-04-30', atp: null, note: 'Nedostaje ATP sertifikat.' }),
    partner({ id: 'c-08', name: 'Tisa Kargo d.o.o.', country: 'RS', city: 'Novi Bečej', contactName: 'Dejan Kiš', phone: '+381 23 771 450', email: 'dejan@tisakargo.example', fleet: '5 tegljača · cerada', status: 'pendingCheck', since: 2026, lanes: [lane('RS', 'RO', 2, 700, 760)], trips90: 0, onTime: null, docs: null, cmr: '2027-02-14', licence: '2027-10-31', contract: null, note: 'Okvirni ugovor još nije potpisan.' }),
    partner({ id: 'c-09', name: 'Drina Express d.o.o.', country: 'BA', city: 'Bijeljina', contactName: 'Mladen Savić', phone: '+387 55 210 330', email: 'mladen@drinaexpress.example', fleet: '7 tegljača · cerada', status: 'blocked', since: 2023, lanes: [lane('RS', 'BA', 5, 420, 510)], trips90: 5, onTime: 74, docs: 61, damages: 2, cmr: '2026-10-31', licence: '2027-03-31', trips: [['T-0371', '2026-10-30', false]], note: 'Istekla CMR polisa, dve prijave štete.' }),
  ];
}
const listItem = ({ rating: _r, documents: _d, documentRequests: _q, lastTrips: _l, offers: _o, ...rest }: PartnerRec): PartnerListItemDto => rest;
const partnerDetail = (p: PartnerRec): PartnerDetailDto => ({ partner: listItem(p), rating: p.rating, documents: p.documents, documentRequests: p.documentRequests, lastTrips: p.lastTrips, offers: p.offers });

// ---------------------------------------------------------------- code lists
/** Same list codes and extra-column labels as the backend catalog (Catalog.cs). */
const EXTRA: Record<CodeListKey, string | null> = { goodsTypes: 'handling', vehicleBodies: 'capacity', costTypes: 'ledgerAccount', delayReasons: 'responsibility', documentTypes: 'requiredFor', units: 'symbol', borderCrossings: 'border', currencies: 'exchangeRate', packaging: null, equipment: null };
const RAW_CODES: Record<CodeListKey, [string, string, string, number][]> = {
  goodsTypes: [['R01', 'Generalni teret na paletama', '—', 214], ['R02', 'Prehrambeni proizvodi', '+2…+8 °C', 86], ['R03', 'Smrznuta roba', '−25…−18 °C', 31], ['R04', 'Građevinski materijal', '—', 44], ['R05', 'Čelik i metalni profili', '—', 52], ['R06', 'Hemikalije (ADR)', 'ADR kl. 3, 8', 9], ['R07', 'Ambalaža i plastika', '—', 73], ['R08', 'Voće i povrće', '+4…+10 °C', 27]],
  vehicleBodies: [['V01', 'Tegljač + cerada 13,6 m', '33 pal · 24 t', 168], ['V02', 'Tegljač + mega cerada', '33 pal · 100 m³', 21], ['V03', 'Tegljač + hladnjača', '33 pal · 22 t', 40], ['V04', 'Solo cerada 7,2 m', '18 pal · 9 t', 57], ['V05', 'Solo cerada 6,2 m', '15 pal · 7,5 t', 38], ['V06', 'Kombi do 3,5 t', '8 pal · 1,2 t', 12], ['V07', 'Tegljač + labudica', 'do 40 t', 0]],
  costTypes: [['T01', 'Gorivo', '5130', 412], ['T02', 'Putarine', '5390', 288], ['T03', 'Dnevnice vozača (inostranstvo)', '5290', 96], ['T04', 'Prevoznik (podugovarač)', '5410', 177], ['T05', 'Servis i održavanje', '5330', 41], ['T06', 'Pretovar i skladištenje', '5390', 19], ['T07', 'Carinsko posredovanje', '5390', 33], ['T08', 'Parking i trajekt', '5390', 22], ['T09', 'Kazne i penali', '5790', 3], ['T10', 'Osiguranje tereta', '5850', 14]],
  delayReasons: [['K01', 'Čekanje na graničnom prelazu', 'Spoljni', 38], ['K02', 'Kašnjenje utovara kod pošiljaoca', 'Klijent', 24], ['K03', 'Kvar vozila', 'Prevoznik', 7], ['K04', 'Saobraćajna gužva / nezgoda', 'Spoljni', 15], ['K05', 'Nepotpuna dokumentacija', 'Interno', 6], ['K06', 'Vremenski uslovi', 'Spoljni', 4], ['K07', 'Zabrana kretanja (praznik, vikend)', 'Spoljni', 3]],
  documentTypes: [['D01', 'CMR', 'Međunarodni', 302], ['D02', 'Potpisan CMR (POD)', 'Sve ture', 288], ['D03', 'Otpremnica', 'Domaći', 190], ['D04', 'Nalog klijenta', 'Svi nalozi', 340], ['D05', 'Izvozna deklaracija (EAD)', 'Izvoz', 64], ['D06', 'T1 tranzitni dokument', 'Tranzit', 21], ['D07', 'Termograf ispis', 'Hladnjača', 37], ['D08', 'Ulazna faktura prevoznika', 'Podugovarač', 177], ['D09', 'ADR uputstvo', 'ADR', 9], ['D10', 'CMR polisa osiguranja', 'Prevoznik', 61], ['D11', 'Licenca za prevoz (EU/CEMT)', 'Prevoznik', 58], ['D12', 'Rešenje o registraciji (APR)', 'Prevoznik', 40], ['D13', 'Okvirni ugovor', 'Prevoznik', 34], ['D14', 'ATP sertifikat', 'Hladnjača', 6]],
  units: [['pallet', 'Paleta (EUR)', 'pal', 520], ['kg', 'Kilogram', 'kg', 498], ['ldm', 'Utovarni metar', 'LDM', 211], ['m3', 'Kubni metar', 'm³', 46], ['pcs', 'Komad', 'kom', 88], ['km', 'Kilometar', 'km', 310]],
  borderCrossings: [['G01', 'Horgoš', 'RS – HU', 74], ['G02', 'Kelebija', 'RS – HU', 21], ['G03', 'Batrovci', 'RS – HR', 39], ['G04', 'Vatin', 'RS – RO', 18], ['G05', 'Gradina', 'RS – BG', 26], ['G06', 'Preševo', 'RS – MK', 15], ['G07', 'Sremska Rača', 'RS – BA', 12], ['G08', 'Dobrakovo', 'RS – ME', 8]],
  currencies: [['RSD', 'Srpski dinar', '1,0000', 412], ['EUR', 'Evro', '117,1520', 389], ['HUF', 'Mađarska forinta', '0,3050', 22], ['BAM', 'Konvertibilna marka', '59,8970', 9]],
  packaging: [['P01', 'EUR paleta 120×80', '—', 402], ['P02', 'Industrijska paleta 120×100', '—', 61], ['P03', 'Kartonske kutije', '—', 37]],
  equipment: [['E01', 'Trake za vezivanje', '—', 120], ['E02', 'Protivklizne podloge', '—', 44], ['E03', 'Termograf', '—', 31]],
};
function codeLists(): Record<CodeListKey, CodeListItem[]> {
  const out = {} as Record<CodeListKey, CodeListItem[]>;
  for (const k of Object.keys(RAW_CODES) as CodeListKey[])
    out[k] = RAW_CODES[k].map(([code, name, extra, usageCount]) => ({ id: `${k}-${code}`, list: k, code, name, extra: extra === '—' ? null : extra, usageCount, active: !(k === 'vehicleBodies' && code === 'V07'), version: 1 }));
  return out;
}

// ---------------------------------------------------------------- banks
const ACCOUNTS: BankAccountDto[] = [
  { id: 'acc-rsd', bankName: 'Banca Intesa', number: '160-0000000012345-67', currency: 'RSD', balance: m(4812430.55, 'RSD'), isMain: true, lastStatement: { number: '214', date: TODAY } },
  { id: 'acc-eur', bankName: 'Banca Intesa', number: 'RS35 1600 0000 0123 4567 89', currency: 'EUR', balance: m(86240.18, 'EUR'), isMain: false, lastStatement: { number: '98', date: TODAY } },
];
function transactions(): BankTransactionDto[] {
  type Sug = NonNullable<BankTransactionDto['suggestion']>;
  const sug = (kind: Sug['kind'], targetNumber: string, partyName: string, amount: Money, confidence: Sug['confidence'], reasons: string[]): Sug => ({ kind, targetId: `id-${targetNumber}`, targetNumber, partyName, amount, confidence, reasons, remainingAfter: null });
  const t = (id: string, accountId: string, date: string, counterpartyName: string, reference: string, amount: Money, rest: Partial<BankTransactionDto> = {}): BankTransactionDto => ({
    id,
    accountId,
    date,
    counterpartyName,
    counterpartyAccount: null,
    reference,
    description: null,
    amount,
    status: 'open',
    suggestion: null,
    matched: null,
    ...rest,
  });
  return [
    t('bt-1', 'acc-eur', TODAY, '[Klijent]', '97 F-2026-0104', m(1240, 'EUR'), { suggestion: sug('invoice', 'F-2026-0104', '[Klijent]', m(1240, 'EUR'), 'high', ['referenceMatches', 'amountEqualsOpen', 'partyMatches']) }),
    t('bt-2', 'acc-rsd', TODAY, 'Agroprom Bačka d.o.o.', 'AB-11/26-061', m(18472, 'RSD'), { suggestion: sug('invoice', 'F-2026-0102', 'Agroprom Bačka d.o.o.', m(30472, 'RSD'), 'medium', ['partyMatches', 'partialPayment']) }),
    t('bt-3', 'acc-eur', '2026-11-30', 'Profilplast NS d.o.o.', 'uplata po fakturi', m(400, 'EUR'), { suggestion: sug('invoice', 'F-2026-0099', 'Profilplast NS d.o.o.', m(400, 'EUR'), 'medium', ['partyMatches', 'amountMatches']) }),
    t('bt-4', 'acc-rsd', '2026-11-30', 'NIS a.d. · kartica', 'zbirni obračun 11/2', m(-284120.4, 'RSD'), { description: 'Kartice za gorivo, novembar' }),
    t('bt-5', 'acc-eur', '2026-11-30', 'Petrović Trans d.o.o.', 'UF-26-0388', m(-820, 'EUR'), { status: 'matched', matched: { kind: 'cost', targetId: 'id-UF-26-0388', targetNumber: 'UF-26-0388' } }),
    t('bt-6', 'acc-rsd', '2026-11-29', 'Šumadija Pak d.o.o.', '97 0412-26', m(96500, 'RSD')),
    t('bt-7', 'acc-rsd', '2026-11-14', 'Plate · zbirni nalog', 'plata 10/2026', m(-1846300, 'RSD'), { status: 'matched', matched: { kind: 'payroll', targetId: 'pr-2026-10', targetNumber: '2026-10' } }),
    t('bt-8', 'acc-eur', '2026-11-27', 'Frigo Sistem d.o.o.', 'F-2026-0097', m(2260, 'EUR'), { status: 'matched', matched: { kind: 'invoice', targetId: 'id-F-2026-0097', targetNumber: 'F-2026-0097' } }),
  ];
}

// ---------------------------------------------------------------- payroll
const RATE = 117.152;
const PER_DIEM = 45;
type PayRow = [driverId: string, name: string, vehicle: string, base: number, days: number, overtime: number, deductions: number, note?: string];
function run(id: string, period: string, status: PayrollRunDto['status'], dueDate: string, rows: PayRow[], warnings: Msg[], paidAt: string | null = null): PayrollRunDto {
  const lines: PayrollLineDto[] = rows.map(([driverId, driverName, vehicleLabel, base, d, overtime, deductions, note]) => {
    const perDiemRsd = Math.round(d * PER_DIEM * RATE);
    return {
      id: `${id}-${driverId}`,
      driverId,
      driverName,
      vehicleLabel,
      basePay: m(base, 'RSD'),
      daysAbroadComputed: d,
      daysAbroad: d,
      perDiemEur: m(d * PER_DIEM, 'EUR'),
      perDiemRsd: m(perDiemRsd, 'RSD'),
      overtime: m(overtime, 'RSD'),
      deductions: m(deductions, 'RSD'),
      deductionNote: note ?? null,
      deductionConfirmed: !deductions,
      total: m(base + overtime + perDiemRsd - deductions, 'RSD'),
    };
  });
  return { id, number: `PL-${period.slice(2, 4)}-${period.slice(5)}`, period, status, dueDate, approvedAt: status === 'draft' ? null : dueDate, paidAt, perDiemRate: m(PER_DIEM, 'EUR'), eurRsdRate: RATE.toFixed(4), lines, warnings, ratesConfirmed: status !== 'draft', canApprove: false } as PayrollRunDto;
}
function payrollRuns(): PayrollRunDto[] {
  return [
    run(
      'pr-2026-11',
      '2026-11',
      'draft',
      '2026-12-10',
      [
        ['d-1', 'S. Nikolić', 'NS-042-AT', 98000, 18, 6200, 0],
        ['d-2', 'M. Lazić', 'NS-456-BB', 98000, 12, 0, 0],
        ['d-3', 'M. Petrović', 'BG-123-AA', 86000, 0, 9800, 0],
        ['d-4', 'S. Ilić', 'KG-789-CC', 86000, 2, 4100, 0],
        ['d-5', 'D. Popović', 'BG-245-ML', 98000, 15, 0, 12000, 'Kazna za parkiranje, Beč, 04.11.'],
        ['d-6', 'M. Jovanović', 'NS-118-PK', 102000, 11, 2300, 0],
      ],
      [msg('payroll_open_trips', { driver: 'S. Nikolić', trips: 'T-0415,T-0416', blocking: 'false' })],
    ),
    run('pr-2026-10', '2026-10', 'paid', '2026-11-10', [['d-1', 'S. Nikolić', 'NS-042-AT', 98000, 16, 4800, 0], ['d-2', 'M. Lazić', 'NS-456-BB', 98000, 13, 2200, 0], ['d-3', 'M. Petrović', 'BG-123-AA', 86000, 0, 7600, 0], ['d-4', 'S. Ilić', 'KG-789-CC', 86000, 3, 2900, 0], ['d-5', 'D. Popović', 'BG-245-ML', 98000, 17, 0, 0], ['d-6', 'M. Jovanović', 'NS-118-PK', 102000, 14, 1800, 0]], [], '2026-11-14'),
  ];
}

// ---------------------------------------------------------------- VAT refunds
const vatOf = (gross: number, rate: number) => Math.round((gross / (100 + rate)) * rate * 100) / 100;
type Rcpt = [date: string, description: string, vehicle: string, gross: number, category?: string];
function refund(id: string, number: string, country: string, from: string, to: string, rate: number, status: VatRec['status'], rows: Rcpt[], extra: Partial<VatRec> = {}): VatRec {
  const v: VatRec = {
    id,
    number,
    country,
    periodFrom: from,
    periodTo: to,
    vatRate: rate,
    receipts: 0,
    gross: m(0, 'EUR'),
    vat: m(0, 'EUR'),
    status,
    submittedAt: null,
    decidedAt: null,
    deadline: `${Number(to.slice(0, 4)) + 1}-06-30`,
    lines: [],
    missingNote: null,
    rejectionReason: null,
    approvedVat: null,
    appealDeadline: null,
    availableReceipts: 0,
    ...extra,
  };
  setLines(
    v,
    rows.map(([date, description, vehicleLabel, gross, category], i) => ({ cardTransactionId: `${id}-ct${i + 1}`, date, description, vehicleLabel, gross: m(gross, 'EUR'), vat: m(vatOf(gross, rate), 'EUR'), category: category ?? (description.startsWith('Gorivo') ? 'fuel' : description.startsWith('Putarina') ? 'toll' : 'service') })),
  );
  return v;
}
function setLines(v: VatRec, lines: VatRec['lines']) {
  v.lines = lines;
  v.receipts = lines.length;
  v.gross = m(lines.reduce((a, l) => a + Number(l.gross.amount), 0), 'EUR');
  v.vat = m(lines.reduce((a, l) => a + Number(l.vat.amount), 0), 'EUR');
}
function vatRefunds(): VatRec[] {
  return [
    refund('vr-hu2', 'PV-26-HU2', 'HU', '2026-07-01', '2026-09-30', 27, 'draft', [['2026-07-08', 'Gorivo · DKV kartica · Segedin', 'NS-042-AT', 612.4], ['2026-07-22', 'Putarina (HU-GO) · e-matrica', 'KG-789-CC', 188.0], ['2026-08-05', 'Gorivo · DKV kartica · Kečkemet', 'NS-042-AT', 701.9], ['2026-08-19', 'Gorivo · DKV kartica · Budimpešta', 'NS-118-PK', 655.3], ['2026-09-09', 'Servis kočnica · Segedin', 'KG-789-CC', 940.0], ['2026-09-23', 'Putarina (HU-GO) · e-matrica', 'NS-042-AT', 214.5]], { missingNote: 'Za račun servisa nedostaje original sa PIB-om firme.' }),
    refund('vr-hr1', 'PV-26-HR1', 'HR', '2026-01-01', '2026-06-30', 25, 'submitted', [['2026-02-11', 'Gorivo · DKV kartica · Županja', 'NS-456-BB', 488.2], ['2026-03-30', 'Putarina · ENC', 'NS-456-BB', 132.6], ['2026-05-14', 'Gorivo · DKV kartica · Lipovac', 'KG-789-CC', 534.9], ['2026-06-02', 'Putarina · ENC', 'KG-789-CC', 118.4]], { submittedAt: '2026-08-28' }),
    refund('vr-at1', 'PV-26-AT1', 'AT', '2026-01-01', '2026-06-30', 20, 'approved', [['2026-01-19', 'Gorivo · DKV kartica · Nickelsdorf', 'KG-789-CC', 702.0], ['2026-03-04', 'Putarina · GO-Box', 'KG-789-CC', 410.5], ['2026-04-27', 'Gorivo · DKV kartica · Beč', 'NS-042-AT', 655.0], ['2026-06-16', 'Putarina · GO-Box', 'NS-042-AT', 388.2]], { submittedAt: '2026-07-15', decidedAt: '2026-10-21' }),
    refund('vr-si1', 'PV-26-SI1', 'SI', '2026-01-01', '2026-06-30', 22, 'paid', [['2026-02-25', 'Gorivo · DKV kartica · Obrežje', 'NS-456-BB', 512.0], ['2026-05-07', 'Putarina · DarsGo', 'NS-456-BB', 296.4]], { submittedAt: '2026-07-10', decidedAt: '2026-09-30' }),
    refund('vr-hu1', 'PV-26-HU1', 'HU', '2026-01-01', '2026-06-30', 27, 'rejected', [['2026-03-12', 'Gorivo · kartica · Röszke', 'NS-042-AT', 590.0], ['2026-04-18', 'Parking · Budimpešta', 'NS-042-AT', 42.0, 'parking']], { submittedAt: '2026-07-02', decidedAt: '2026-10-08', rejectionReason: 'Račun za parking nije na ime firme.', appealDeadline: '2026-12-08' }),
  ];
}
/** Unassigned fuel-card receipts that add-card-receipts picks up, by country. */
/** Foreign card receipts not on a claim yet (the card import adds to this pool). */
type Card = { country: string; date: string; description: string; vehicle: string; gross: number; category: string; vatRate: number | null };
function cardPool(): Card[] {
  return [
    { country: 'DE', date: '2026-08-04', description: 'Gorivo · DKV kartica · Passau', vehicle: 'NS-042-AT', gross: 540.0, category: 'fuel', vatRate: null },
    { country: 'DE', date: '2026-08-18', description: 'Putarina · Toll Collect', vehicle: 'NS-042-AT', gross: 120.0, category: 'toll', vatRate: null },
    { country: 'HU', date: '2026-11-06', description: 'Gorivo · DKV kartica · Röszke', vehicle: 'KG-789-CC', gross: 488.0, category: 'fuel', vatRate: null },
  ];
}
const CARD_CATEGORIES = ['fuel', 'toll', 'service', 'parking', 'other'];
/** Parses the backend's card CSV: header row, comma-separated, ISO dates, dot decimals. */
function parseCards(text: string): { cards: Card[]; errors: Msg[] } {
  const [head, ...rows] = text.replace(/^\uFEFF/, '').split(/\r?\n/).filter((l) => l.trim());
  const cols = (head ?? '').split(',').map((c) => c.trim());
  const cards: Card[] = [];
  const errors: Msg[] = [];
  rows.forEach((line, i) => {
    const cell = (name: string) => line.split(',')[cols.indexOf(name)]?.trim() ?? '';
    const row = String(i + 2);
    const bad = (column: string) => errors.push(msg('csv_invalid_value', { row, column }));
    if (!/^\d{4}-\d{2}-\d{2}$/.test(cell('date'))) return bad('date');
    if (!(Number(cell('gross')) > 0)) return bad('gross');
    if (cell('country').length !== 2) return bad('country');
    if (!CARD_CATEGORIES.includes(cell('category'))) return bad('category');
    cards.push({ country: cell('country').toUpperCase(), date: cell('date'), description: cell('description'), vehicle: cell('vehicle').toUpperCase(), gross: Number(cell('gross')), category: cell('category'), vatRate: cell('vatRate') ? Number(cell('vatRate')) : null });
  });
  return { cards, errors };
}

// ---------------------------------------------------------------- excise
type ExRow = [plate: string, type: string, category: 'N1' | 'N2' | 'N3', liters: number, receipts: number, withoutPlate: number];
const VEHICLES: [string, string, 'N1' | 'N2' | 'N3'][] = [['NS-042-AT', 'Tegljač MAN TGX', 'N3'], ['NS-456-BB', 'Tegljač Scania R450', 'N3'], ['KG-789-CC', 'Tegljač Volvo FH', 'N3'], ['NS-118-PK', 'Tegljač Mercedes Actros', 'N3'], ['BG-123-AA', 'Solo DAF LF', 'N2'], ['BG-245-ML', 'Solo Iveco Eurocargo', 'N2']];
interface Excise extends ExciseDetailDto {
  year: number;
  quarter: number;
  mileage: boolean;
  signed: boolean;
}
function quarter(year: number, q: number, status: ExciseDetailDto['status'], rate: number, data: [number, number, number][], confirmed: boolean): Excise {
  const rows: ExRow[] = data.map((d, i) => [VEHICLES[i]![0], VEHICLES[i]![1], VEHICLES[i]![2], d[0], d[1], d[2]]);
  const e: Excise = {
    year,
    quarter: q,
    status,
    rate: m(rate, 'RSD'),
    rateConfirmed: status !== 'open',
    vehicles: rows.map(([label, typeDescription, category, liters, receipts, withoutPlate]) => ({
      vehicleId: `v-${label}`,
      label,
      typeDescription,
      category,
      liters,
      receipts,
      amount: m(liters * rate, 'RSD'),
      warnings: withoutPlate ? [msg('excise_receipts_without_plate', { count: String(withoutPlate) })] : [],
    })),
    conditions: [],
    deadline: q === 4 ? `${year + 1}-01-31` : `${year}-${String(q * 3 + 1).padStart(2, '0')}-31`,
    // mock "today" is 2026-12-01, so only the current quarter (Q4 2026) hasn't ended
    quarterEnded: !(year === 2026 && q === 4),
    approvedAmount: status === 'paid' ? m(data.reduce((a, d) => a + d[0] * rate, 0), 'RSD') : null,
    mileage: confirmed,
    signed: confirmed,
  };
  return withConditions(e);
}
function withConditions(e: Excise): Excise {
  e.conditions = [
    { code: 'receiptsWithPlate', ok: e.vehicles.every((v) => v.warnings.length === 0) },
    { code: 'vehiclesN2N3', ok: e.vehicles.every((v) => v.category !== 'N1') },
    { code: 'mileageRecords', ok: e.mileage },
    { code: 'specificationSigned', ok: e.signed },
  ];
  return e;
}
function exciseRefunds(): Excise[] {
  return [
    quarter(2026, 4, 'open', 11.25, [[7420, 31, 0], [6980, 28, 2], [8105, 33, 0], [7790, 30, 0], [2210, 14, 0], [1880, 12, 1]], false),
    quarter(2026, 3, 'open', 11.25, [[10230, 41, 0], [9870, 39, 0], [11420, 44, 0], [10650, 42, 0], [3120, 19, 0], [2760, 17, 0]], true),
    quarter(2026, 2, 'paid', 11.1, [[9980, 40, 0], [10110, 40, 0], [10890, 43, 0], [9720, 38, 0], [2980, 18, 0], [2640, 16, 0]], true),
  ];
}
const exciseList = (e: Excise): ExciseListDto => ({ year: e.year, quarter: e.quarter, status: e.status, liters: e.vehicles.reduce((a, v) => a + v.liters, 0), receipts: e.vehicles.reduce((a, v) => a + v.receipts, 0), amount: m(e.vehicles.reduce((a, v) => a + Number(v.amount.amount), 0), 'RSD'), deadline: e.deadline });
const exciseDetail = ({ mileage: _m, signed: _s, ...rest }: Excise): ExciseDetailDto => ({
  ...rest,
  rateConfirmed: rest.status !== 'open' || modState().exciseSettings.confirmed,
  totalLiters: rest.vehicles.reduce((a, v) => a + v.liters, 0),
  totalReceipts: rest.vehicles.reduce((a, v) => a + v.receipts, 0),
  totalAmount: m(rest.vehicles.reduce((a, v) => a + Number(v.amount.amount), 0), 'RSD'),
});

// ---------------------------------------------------------------- state + routes
interface ModState {
  partners: PartnerRec[];
  codes: Record<CodeListKey, CodeListItem[]>;
  tx: BankTransactionDto[];
  payroll: PayrollRunDto[];
  vat: VatRec[];
  excise: Excise[];
  payrollSettings: { confirmed: boolean; version: number };
  exciseSettings: { confirmed: boolean; version: number };
  cards: Card[];
  seq: number;
}
let state: (ModState & { owner: unknown }) | null = null;
/** Resets with the mock db (resetDb creates a new db object). */
export function modState(): ModState {
  if (!state || state.owner !== db) state = { owner: db, partners: partners(), codes: codeLists(), tx: transactions(), payroll: payrollRuns(), vat: vatRefunds(), excise: exciseRefunds(), payrollSettings: { confirmed: false, version: 1 }, exciseSettings: { confirmed: false, version: 1 }, cards: cardPool(), seq: 1 };
  return state;
}

const wait = () => (mockConfig.latency ? delay(mockConfig.latency) : Promise.resolve());
const ok = (body: unknown, status = 200) => HttpResponse.json(body as JsonBodyType, { status });
const problem = (status: number, code: string, params: Record<string, string> = {}) =>
  HttpResponse.json({ type: `https://tms.example/problems/${code}`, status, title: code, code, params, requestId: `req_${Date.now().toString(36)}` } as JsonBodyType, {
    status,
    headers: { 'Content-Type': 'application/problem+json' },
  });
const notFound = (entity: string, id: unknown) => problem(404, 'not_found', { entity, id: String(id) });
const norm = (s: string) => s.toLowerCase().replace(/đ/g, 'dj').normalize('NFD').replace(/[̀-ͯ]/g, '');
const body = async <T>(r: Request): Promise<T> => ((await r.json().catch(() => ({}))) ?? {}) as T;
const csv = (name: string, rows: (string | number | null)[][]) =>
  new HttpResponse(`\uFEFF${rows.map((r) => r.map((c) => c ?? '').join(';')).join('\r\n')}`, { headers: { 'Content-Type': 'text/csv; charset=utf-8', 'Content-Disposition': `attachment; filename="${name}"` } });
const vatSummary = ({ lines: _l, missingNote: _m, rejectionReason: _r, approvedVat: _a, appealDeadline: _d, appealNote: _n, paidAt: _p, availableReceipts: _x, version: _v, ...rest }: VatRec): VatRefundListDto => rest;
const vatDetail = (v: VatRec): VatRefundDetailDto => ({ request: vatSummary(v), lines: v.lines, missingNote: v.missingNote, rejectionReason: v.rejectionReason, approvedVat: v.approvedVat, appealDeadline: v.appealDeadline, paidAt: v.paidAt ?? null, availableReceipts: v.availableReceipts });
/** Totals, blocking warnings and canApprove are derived on every read, like the server does. */
function payrollView(r: PayrollRunDto): PayrollRunDto {
  const sumOf = (f: (l: PayrollLineDto) => Money, cur = 'RSD') => m(r.lines.reduce((a, l) => a + Number(f(l).amount), 0), cur);
  const draft = r.status === 'draft';
  const confirmed = !draft || modState().payrollSettings.confirmed;
  const warnings: Msg[] = draft
    ? [
        ...(confirmed ? [] : [msg('payroll_rates_unconfirmed', { perDiem: PER_DIEM.toFixed(2), rate: RATE.toFixed(4), blocking: 'true' })]),
        ...r.lines.filter((l) => Number(l.deductions.amount) > 0 && !l.deductionConfirmed).map((l) => msg('payroll_deduction_unconfirmed', { driver: l.driverName, amount: l.deductions.amount, note: l.deductionNote ?? '', blocking: 'true' })),
        ...r.warnings.filter((w) => w.params.blocking === 'false'),
      ]
    : [];
  return {
    ...r,
    warnings,
    ratesConfirmed: confirmed,
    canApprove: draft && !warnings.some((w) => w.params.blocking === 'true'),
    totals: { basePay: sumOf((l) => l.basePay), perDiemEur: sumOf((l) => l.perDiemEur, 'EUR'), perDiemRsd: sumOf((l) => l.perDiemRsd), overtime: sumOf((l) => l.overtime), deductions: sumOf((l) => l.deductions), total: sumOf((l) => l.total), daysAbroad: r.lines.reduce((a, l) => a + l.daysAbroad, 0), employees: r.lines.length },
  };
}
const payrollSummary = (r: PayrollRunDto) => {
  const v = payrollView(r);
  return { id: v.id, number: v.number, period: v.period, status: v.status, dueDate: v.dueDate, totals: v.totals, approvedAt: v.approvedAt ?? null, paidAt: v.paidAt ?? null };
};

export const moduleHandlers = [
  // ---- partners
  http.get('/api/partners', async ({ request }) => {
    await wait();
    const p = new URL(request.url).searchParams;
    const q = norm(p.get('search') ?? '');
    const status = p.get('status');
    return ok(modState().partners.filter((c) => (!status || c.status === status) && (!q || norm([c.name, c.city, c.contactName].join(' ')).includes(q))).map(listItem));
  }),
  http.get('/api/partners/kpis', async () => {
    await wait();
    const all = modState().partners;
    const rated = all.filter((c) => c.trips90 > 0 && c.onTimePercent !== null && c.status !== 'blocked');
    const trips = rated.reduce((a, c) => a + c.trips90, 0);
    return ok({
      approved: all.filter((c) => c.status === 'approved').length,
      pendingCheck: all.filter((c) => c.status === 'pendingCheck').length,
      blocked: all.filter((c) => c.status === 'blocked').length,
      avgOnTimePercent: trips ? Math.round(rated.reduce((a, c) => a + (c.onTimePercent ?? 0) * c.trips90, 0) / trips) : null,
      cmrExpiring30d: all.filter((c) => c.status !== 'blocked' && c.cmrPolicy?.expiringSoon).length,
      trips90: all.reduce((a, c) => a + c.trips90, 0),
    });
  }),
  http.post('/api/partners/invite', async ({ request }) => {
    await wait();
    const b = await body<{ name?: string; country?: string; email?: string; city?: string; contactName?: string; phone?: string }>(request);
    if (!b.name?.trim()) return problem(422, 'name_required');
    if (!b.email || !/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(b.email)) return problem(422, 'invalid_email');
    const s = modState();
    const p = partner({ id: `c-new-${++s.seq}`, name: b.name.trim(), country: b.country ?? 'RS', city: b.city ?? '', contactName: b.contactName ?? '', phone: b.phone ?? '', email: b.email, fleet: '', status: 'pendingCheck', since: 2026, lanes: [], trips90: 0, onTime: null, docs: null, cmr: null, licence: null, contract: null });
    s.partners.push(p);
    return ok(partnerDetail(p), 201);
  }),
  http.put('/api/partners/:id', async ({ params, request }) => {
    await wait();
    const p = modState().partners.find((x) => x.id === params.id);
    if (!p) return notFound('partner', params.id);
    const b = await body<{ fleetDescription?: string | null; contactName?: string | null; phone?: string | null; email?: string | null; cmrPolicy?: { validUntil: string; note: string | null } | null; licenceValidUntil?: string | null; version?: number }>(request);
    if (b.version !== undefined && b.version !== p.version) return problem(409, 'concurrency_conflict', { currentVersion: String(p.version) });
    if (b.email && !/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(b.email)) return problem(422, 'invalid_email');
    Object.assign(p, {
      fleetDescription: b.fleetDescription ?? null,
      contactName: b.contactName ?? null,
      phone: b.phone ?? null,
      email: b.email ?? null,
      cmrPolicy: b.cmrPolicy ? { validUntil: b.cmrPolicy.validUntil, note: b.cmrPolicy.note, expiringSoon: docStatus(b.cmrPolicy.validUntil) !== 'valid' } : null,
      licenceValidUntil: b.licenceValidUntil ?? null,
      version: (p.version ?? 0) + 1,
    });
    p.documents = p.documents.map((d) => (d.typeCode === 'D10' ? { ...d, validUntil: b.cmrPolicy?.validUntil ?? null, status: docStatus(b.cmrPolicy?.validUntil ?? null) } : d.typeCode === 'D11' ? { ...d, validUntil: b.licenceValidUntil ?? null, status: docStatus(b.licenceValidUntil ?? null) } : d));
    return ok(partnerDetail(p));
  }),
  http.post('/api/partners/:id/offers/:offerId/:decision', async ({ params, request }) => {
    await wait();
    const p = modState().partners.find((x) => x.id === params.id);
    const o = p?.offers.find((x) => x.id === params.offerId);
    if (!p || !o) return notFound('offer', params.offerId);
    if (o.status !== 'offered') return problem(409, 'offer_closed', { status: o.status });
    const b = await body<{ reason?: string }>(request);
    if (params.decision === 'accept') Object.assign(o, { status: 'accepted', decidedAt: new Date().toISOString() });
    else if (params.decision === 'decline') Object.assign(o, { status: 'declined', declineReason: b.reason ?? null, decidedAt: new Date().toISOString() });
    else return notFound('action', params.decision);
    return ok(o);
  }),
  http.get('/api/partners/:id', async ({ params }) => {
    await wait();
    const p = modState().partners.find((x) => x.id === params.id);
    return p ? ok(partnerDetail(p)) : notFound('partner', params.id);
  }),
  http.post('/api/partners/:id/:action', async ({ params, request }) => {
    await wait();
    const p = modState().partners.find((x) => x.id === params.id);
    if (!p) return notFound('partner', params.id);
    const b = await body<{ reason?: string; typeCodes?: string[]; note?: string; tripId?: string; price?: Money }>(request);
    switch (params.action) {
      case 'approve':
        Object.assign(p, { status: 'approved', statusNote: null });
        return ok(partnerDetail(p));
      case 'block':
        if (!b.reason?.trim()) return problem(422, 'reason_required');
        Object.assign(p, { status: 'blocked', statusNote: b.reason.trim() });
        return ok(partnerDetail(p));
      case 'send-to-check':
        if (!b.reason?.trim()) return problem(422, 'reason_required');
        Object.assign(p, { status: 'pendingCheck', statusNote: b.reason.trim() });
        return ok(partnerDetail(p));
      case 'document-requests':
        if (!b.typeCodes?.length) return problem(422, 'document_types_required');
        p.documentRequests.push({ id: `dr-${Date.now().toString(36)}`, typeCodes: b.typeCodes, note: b.note ?? null, status: 'open', requestedAt: new Date().toISOString() });
        return ok(p.documentRequests.at(-1));
      case 'offers': {
        if (p.status !== 'approved') return problem(422, 'carrier_not_approved', { party: p.name, status: p.status });
        if (!b.tripId) return problem(422, 'trip_required');
        if (!b.price || !(Number(b.price.amount) > 0)) return problem(422, 'price_required');
        const offer = { id: `of-${Date.now().toString(36)}`, tripId: b.tripId, tripNumber: b.tripId, price: b.price, status: 'offered' as const, createdAt: new Date().toISOString() };
        p.offers.push(offer);
        return ok(offer);
      }
      default:
        return notFound('action', params.action);
    }
  }),

  // ---- code lists
  http.get('/api/code-lists', async () => {
    await wait();
    const codes = modState().codes;
    return ok((Object.keys(codes) as CodeListKey[]).map((code) => ({ code, itemCount: codes[code].length, activeCount: codes[code].filter((i) => i.active).length, extraLabelCode: EXTRA[code] ?? null })));
  }),
  http.get('/api/code-lists/:key/items', async ({ params }) => {
    await wait();
    const items = modState().codes[params.key as CodeListKey];
    return items ? ok(items) : problem(404, 'not_found', { entity: 'codeList', id: String(params.key) });
  }),
  http.post('/api/code-lists/:key/items', async ({ params, request }) => {
    await wait();
    const items = modState().codes[params.key as CodeListKey];
    if (!items) return problem(404, 'not_found', { entity: 'codeList', id: String(params.key) });
    const b = await body<{ code?: string; name?: string; extra?: string | null }>(request);
    const code = (b.code ?? '').trim();
    const name = (b.name ?? '').trim();
    if (!/^[A-Za-z0-9._-]{1,20}$/.test(code)) return problem(422, 'invalid_code', { code });
    if (!name) return problem(422, 'name_required');
    if (items.some((i) => i.code.toLowerCase() === code.toLowerCase())) return problem(409, 'code_exists', { code, list: String(params.key) });
    const item: CodeListItem = { id: `${String(params.key)}-${code}`, code, name, list: String(params.key), extra: (b.extra ?? '').trim() || null, usageCount: 0, active: true, version: 1 };
    items.push(item);
    return ok(item, 201);
  }),
  http.put('/api/code-lists/:key/items/:id', async ({ params, request }) => {
    await wait();
    const item = modState().codes[params.key as CodeListKey]?.find((i) => i.id === params.id);
    if (!item) return problem(404, 'not_found', { entity: 'codeListItem', id: String(params.id) });
    const b = await body<Partial<CodeListItem>>(request);
    if (b.version !== undefined && b.version !== item.version) return problem(409, 'concurrency_conflict', { currentVersion: String(item.version) });
    Object.assign(item, { name: b.name ?? item.name, extra: b.extra ?? item.extra, active: b.active ?? item.active, version: item.version + 1 });
    return ok(item);
  }),

  // ---- banks
  http.get('/api/finance/bank-accounts', async () => {
    await wait();
    return ok(ACCOUNTS);
  }),
  http.get('/api/finance/bank-transactions/kpis', async () => {
    await wait();
    const tx = modState().tx;
    const open = tx.filter((t) => t.status === 'open');
    return ok({
      open: open.length,
      openIncoming: open.filter((t) => Number(t.amount.amount) > 0).length,
      openOutgoing: open.filter((t) => Number(t.amount.amount) < 0).length,
      withSuggestion: open.filter((t) => t.suggestion).length,
      matchedThisMonth: tx.filter((t) => t.status !== 'open' && t.date >= '2026-11-01').length,
      balances: ACCOUNTS.map((a) => a.balance),
      lastStatementDate: TODAY,
    });
  }),
  http.get('/api/finance/bank-transactions', async ({ request }) => {
    await wait();
    const p = new URL(request.url).searchParams;
    const acc = p.get('accountId');
    const st = p.get('status');
    const unmatched = p.get('unmatched') === 'true';
    return ok(modState().tx.filter((t) => (!acc || t.accountId === acc) && (!st || t.status === st) && (!unmatched || t.status === 'open')));
  }),
  http.post('/api/finance/bank-statements', async ({ request }) => {
    await wait();
    const fd = await request.formData().catch(() => null);
    const accountId = fd?.get('accountId');
    const acc = ACCOUNTS.find((a) => a.id === accountId);
    if (!acc) return problem(422, 'account_required');
    return ok({ statementId: `st-${Date.now().toString(36)}`, number: String(Number(acc.lastStatement?.number ?? 0) + 1), date: TODAY, lines: 0, skippedDuplicates: 0, matchedSuggestions: 0 });
  }),
  http.post('/api/finance/bank-transactions/:id/:action', async ({ params, request }) => {
    await wait();
    const t = modState().tx.find((x) => x.id === params.id);
    if (!t) return notFound('bankTransaction', params.id);
    if (t.status !== 'open') return problem(409, 'already_matched', { document: t.matched?.targetNumber ?? '' });
    const b = await body<{ invoiceId?: string; costId?: string; costTypeCode?: string; description?: string }>(request);
    if (params.action === 'match') {
      if (!b.invoiceId || t.suggestion?.targetId !== b.invoiceId) return notFound('invoice', b.invoiceId ?? '');
      Object.assign(t, { status: 'matched', matched: { kind: 'invoice', targetId: b.invoiceId, targetNumber: t.suggestion.targetNumber } });
    } else if (params.action === 'match-cost') {
      if (!b.costId || t.suggestion?.targetId !== b.costId) return notFound('cost', b.costId ?? '');
      Object.assign(t, { status: 'matched', matched: { kind: 'cost', targetId: b.costId, targetNumber: t.suggestion.targetNumber } });
    } else if (params.action === 'record-cost') {
      if (Number(t.amount.amount) >= 0) return problem(422, 'not_outgoing');
      if (!b.costTypeCode) return problem(422, 'cost_type_required');
      Object.assign(t, { status: 'recordedAsCost', matched: { kind: 'cost', targetId: `cost-${t.id}`, targetNumber: b.costTypeCode } });
    } else return notFound('action', params.action);
    return ok(t);
  }),

  // ---- payroll
  http.get('/api/finance/payroll/runs', async () => {
    await wait();
    return ok(modState().payroll.map(payrollSummary));
  }),
  http.get('/api/finance/payroll/settings', async () => {
    await wait();
    const st = modState().payrollSettings;
    return ok({ perDiemAbroadEur: m(PER_DIEM, 'EUR'), eurRsdRate: RATE.toFixed(4), confirmedByAccountant: st.confirmed, confirmedBy: null, version: st.version });
  }),
  http.put('/api/finance/payroll/settings', async ({ request }) => {
    await wait();
    const st = modState().payrollSettings;
    const b = await body<{ confirmedByAccountant?: boolean; version?: number }>(request);
    if (b.version !== undefined && b.version !== st.version) return problem(409, 'concurrency_conflict', { currentVersion: String(st.version) });
    Object.assign(st, { confirmed: !!b.confirmedByAccountant, version: st.version + 1 });
    return ok({ perDiemAbroadEur: m(PER_DIEM, 'EUR'), eurRsdRate: RATE.toFixed(4), confirmedByAccountant: st.confirmed, confirmedBy: st.confirmed ? 'Jelena Ilić' : null, version: st.version });
  }),
  http.put('/api/finance/payroll/runs/:id/lines/:lineId', async ({ params, request }) => {
    await wait();
    const r = modState().payroll.find((x) => x.id === params.id);
    const l = r?.lines.find((x) => x.id === params.lineId);
    if (!r || !l) return notFound('payrollLine', params.lineId);
    if (r.status !== 'draft') return problem(409, 'payroll_not_draft', { period: r.period, status: r.status });
    const b = await body<{ daysAbroad?: number; overtime?: string; deductions?: string; deductionNote?: string | null; deductionConfirmed?: boolean }>(request);
    const days = b.daysAbroad ?? l.daysAbroad;
    const perDiemRsd = Math.round(days * PER_DIEM * RATE);
    const overtime = Number(b.overtime ?? l.overtime.amount);
    const deductions = Number(b.deductions ?? l.deductions.amount);
    Object.assign(l, {
      daysAbroad: days,
      daysAbroadOverridden: days !== l.daysAbroadComputed,
      perDiemEur: m(days * PER_DIEM, 'EUR'),
      perDiemRsd: m(perDiemRsd, 'RSD'),
      overtime: m(overtime, 'RSD'),
      deductions: m(deductions, 'RSD'),
      deductionNote: b.deductionNote ?? l.deductionNote,
      deductionConfirmed: b.deductionConfirmed ?? l.deductionConfirmed,
      total: m(Number(l.basePay.amount) + overtime + perDiemRsd - deductions, 'RSD'),
    });
    return ok(payrollView(r));
  }),
  http.get('/api/finance/payroll/runs/:id', async ({ params }) => {
    await wait();
    const r = modState().payroll.find((x) => x.id === params.id);
    return r ? ok(payrollView(r)) : notFound('payrollRun', params.id);
  }),
  http.get('/api/finance/payroll/runs/:id/:file', async ({ params }) => {
    const r = modState().payroll.find((x) => x.id === params.id);
    if (!r) return notFound('payrollRun', params.id);
    if (params.file === 'export')
      return csv(`payroll-${r.period}.csv`, [['driver', 'vehicle', 'basePay', 'daysAbroad', 'perDiemRsd', 'overtime', 'deductions', 'total'], ...r.lines.map((l) => [l.driverName, l.vehicleLabel, l.basePay.amount, l.daysAbroad, l.perDiemRsd.amount, l.overtime.amount, l.deductions.amount, l.total.amount])]);
    if (params.file === 'payment-order') {
      if (r.status === 'draft') return problem(409, 'payroll_not_approved', { period: r.period });
      return csv(`payment-order-${r.period}.csv`, [['recipient', 'amount', 'currency', 'purpose'], ...r.lines.map((l) => [l.driverName, l.total.amount, 'RSD', `Zarada ${r.period}`])]);
    }
    return notFound('file', params.file);
  }),
  http.post('/api/finance/payroll/runs/:id/:action', async ({ params }) => {
    await wait();
    const r = modState().payroll.find((x) => x.id === params.id);
    if (!r) return notFound('payrollRun', params.id);
    if (params.action === 'approve') {
      if (r.status !== 'draft') return problem(409, 'payroll_not_draft', { period: r.period, status: r.status });
      const blocking = payrollView(r).warnings.filter((w) => w.params.blocking === 'true');
      if (blocking.length) return problem(422, 'payroll_has_blocking_warnings', { warnings: blocking.map((w) => w.code).join(',') });
      Object.assign(r, { status: 'approved', approvedAt: new Date().toISOString() });
    } else if (params.action === 'mark-paid') {
      if (r.status !== 'approved') return problem(409, 'payroll_not_approved', { period: r.period });
      Object.assign(r, { status: 'paid', paidAt: TODAY });
    } else if (params.action === 'recalculate') {
      if (r.status !== 'draft') return problem(409, 'payroll_not_draft', { period: r.period });
    } else return notFound('action', params.action);
    return ok(payrollView(r));
  }),

  // ---- VAT refunds
  http.get('/api/finance/vat-refunds/kpis', async () => {
    await wait();
    const { vat, cards } = modState();
    const eur = (xs: VatRec[], f: (v: VatRec) => Money) => m(xs.reduce((a, v) => a + Number(f(v).amount), 0), 'EUR');
    const drafts = vat.filter((v) => v.status === 'draft');
    return ok({
      inProgress: eur(vat.filter((v) => ['draft', 'submitted', 'appeal'].includes(v.status)), (v) => v.vat),
      approvedUnpaid: eur(vat.filter((v) => v.status === 'approved'), (v) => v.approvedVat ?? v.vat),
      refundedThisYear: eur(vat.filter((v) => v.status === 'paid'), (v) => v.approvedVat ?? v.vat),
      drafts: drafts.length,
      nextDeadline: drafts.map((v) => v.deadline).sort()[0] ?? null,
      availableReceipts: cards.length,
    });
  }),
  http.post('/api/finance/card-transactions/import', async ({ request }) => {
    await wait();
    const file = (await request.formData()).get('file');
    if (!(file instanceof File)) return problem(422, 'file_required');
    const { cards, errors } = parseCards(await file.text());
    if (!cards.length) return HttpResponse.json({ type: 'https://tms.example/problems/csv_no_valid_rows', status: 422, title: 'csv_no_valid_rows', code: 'csv_no_valid_rows', params: {}, errors } as JsonBodyType, { status: 422, headers: { 'Content-Type': 'application/problem+json' } });
    const st = modState();
    const key = (c: Card) => [c.country, c.date, c.description, c.vehicle, c.gross].join('|');
    const known = new Set([...st.cards.map(key), ...st.vat.flatMap((v) => v.lines.map((l) => [v.country, l.date, l.description, l.vehicleLabel, Number(l.gross.amount)].join('|')))]);
    const fresh = cards.filter((c) => !known.has(key(c)));
    st.cards.push(...fresh);
    return ok({ imported: fresh.length, skippedDuplicates: cards.length - fresh.length, errors });
  }),
  http.get('/api/finance/vat-refunds', async ({ request }) => {
    await wait();
    const st = new URL(request.url).searchParams.get('status');
    return ok(modState().vat.filter((v) => !st || v.status === st).map(vatSummary));
  }),
  http.post('/api/finance/vat-refunds', async ({ request }) => {
    await wait();
    const b = await body<{ country?: string; periodFrom?: string; periodTo?: string }>(request);
    if (!b.country || !b.periodFrom || !b.periodTo) return problem(422, 'bad_request');
    if (b.periodFrom > b.periodTo) return problem(422, 'invalid_period');
    if (b.periodTo >= TODAY) return problem(422, 'vat_refund_period_not_ended', { periodTo: b.periodTo });
    const s = modState();
    const rates: Record<string, number> = { HU: 27, HR: 25, AT: 20, SI: 22, DE: 19, BG: 20, RO: 19, IT: 22 };
    const v = refund(`vr-new-${++s.seq}`, `PV-${b.periodTo.slice(2, 4)}-${b.country}${s.seq + 2}`, b.country, b.periodFrom, b.periodTo, rates[b.country] ?? 20, 'draft', []);
    s.vat.unshift(v);
    return ok(vatDetail(v));
  }),
  http.get('/api/finance/vat-refunds/:id', async ({ params }) => {
    await wait();
    const v = modState().vat.find((x) => x.id === params.id);
    return v ? ok(vatDetail(v)) : notFound('vatRefund', params.id);
  }),
  http.delete('/api/finance/vat-refunds/:id/lines/:line', async ({ params }) => {
    await wait();
    const v = modState().vat.find((x) => x.id === params.id);
    if (!v) return notFound('vatRefund', params.id);
    if (v.status !== 'draft') return problem(409, 'vat_refund_not_draft', { number: v.number });
    setLines(v, v.lines.filter((l) => l.cardTransactionId !== params.line));
    return ok(vatDetail(v));
  }),
  http.post('/api/finance/vat-refunds/:id/:action', async ({ params, request }) => {
    await wait();
    const v = modState().vat.find((x) => x.id === params.id);
    if (!v) return notFound('vatRefund', params.id);
    const b = await body<{ note?: string; approved?: boolean; approvedVat?: string; reason?: string }>(request);
    switch (params.action) {
      case 'add-card-receipts': {
        if (v.status !== 'draft') return problem(409, 'vat_refund_not_draft', { number: v.number });
        const st = modState();
        const fresh = st.cards.filter((c) => c.country === v.country && c.date >= v.periodFrom && c.date <= v.periodTo);
        st.cards = st.cards.filter((c) => !fresh.includes(c));
        const added = fresh.map((c, i) => ({ cardTransactionId: `${v.id}-card${v.lines.length + i + 1}`, date: c.date, description: c.description, vehicleLabel: c.vehicle, gross: m(c.gross, 'EUR'), vat: m(vatOf(c.gross, c.vatRate ?? v.vatRate), 'EUR'), category: c.category }));
        setLines(v, [...v.lines, ...added]);
        return ok(vatDetail(v));
      }
      case 'submit':
        if (v.status !== 'draft') return problem(409, 'vat_refund_not_draft', { number: v.number });
        if (v.lines.length === 0) return problem(422, 'receipts_required');
        Object.assign(v, { status: 'submitted', submittedAt: TODAY, missingNote: null });
        return ok(vatDetail(v));
      case 'decision':
        if (v.status !== 'submitted' && v.status !== 'appeal') return problem(409, 'vat_refund_not_submitted', { number: v.number });
        Object.assign(v, b.approved ? { status: 'approved', decidedAt: TODAY, approvedVat: b.approvedVat ? m(Number(b.approvedVat), v.vat.currency) : v.vat, rejectionReason: null } : { status: 'rejected', decidedAt: TODAY, rejectionReason: b.reason ?? null });
        return ok(vatDetail(v));
      case 'appeal':
        if (v.status !== 'rejected') return problem(409, 'vat_refund_not_rejected', { number: v.number });
        if (!b.note?.trim()) return problem(422, 'note_required');
        Object.assign(v, { status: 'appeal', appealNote: b.note.trim() });
        return ok(vatDetail(v));
      case 'mark-paid':
        if (v.status !== 'approved') return problem(409, 'vat_refund_not_approved', { number: v.number });
        Object.assign(v, { status: 'paid', paidAt: new Date().toISOString() });
        return ok(vatDetail(v));
      default:
        return notFound('action', params.action);
    }
  }),

  // ---- excise refunds
  http.get('/api/finance/excise-refunds', async ({ request }) => {
    await wait();
    const year = new URL(request.url).searchParams.get('year');
    return ok(modState().excise.filter((e) => !year || e.year === Number(year)).map(exciseList));
  }),
  http.get('/api/finance/excise-refunds/:year/:quarter', async ({ params }) => {
    await wait();
    const e = modState().excise.find((x) => x.year === Number(params.year) && x.quarter === Number(params.quarter));
    return e ? ok(exciseDetail(e)) : notFound('exciseRefund', `${String(params.year)}-Q${String(params.quarter)}`);
  }),
  http.get('/api/finance/excise-settings', async () => {
    await wait();
    const st = modState().exciseSettings;
    return ok({ ratePerLiter: m(11.25, 'RSD'), confirmedByAccountant: st.confirmed, confirmedBy: null, version: st.version });
  }),
  http.put('/api/finance/excise-settings', async ({ request }) => {
    await wait();
    const st = modState().exciseSettings;
    const b = await body<{ confirmedByAccountant?: boolean; version?: number }>(request);
    if (b.version !== undefined && b.version !== st.version) return problem(409, 'concurrency_conflict', { currentVersion: String(st.version) });
    Object.assign(st, { confirmed: !!b.confirmedByAccountant, version: st.version + 1 });
    return ok({ ratePerLiter: m(11.25, 'RSD'), confirmedByAccountant: st.confirmed, confirmedBy: st.confirmed ? 'Jelena Ilić' : null, version: st.version });
  }),
  http.get('/api/finance/excise-refunds/:year/:quarter/specification', async ({ params }) => {
    const e = modState().excise.find((x) => x.year === Number(params.year) && x.quarter === Number(params.quarter));
    if (!e) return notFound('exciseRefund', `${String(params.year)}-Q${String(params.quarter)}`);
    return csv(`excise-${e.year}-Q${e.quarter}.csv`, [['vehicle', 'type', 'category', 'liters', 'receipts', 'amount'], ...e.vehicles.map((v) => [v.label, v.typeDescription, v.category, v.liters, v.receipts, v.amount.amount])]);
  }),
  http.post('/api/finance/excise-refunds/:year/:quarter/:action', async ({ params, request }) => {
    await wait();
    const e = modState().excise.find((x) => x.year === Number(params.year) && x.quarter === Number(params.quarter));
    if (!e) return notFound('exciseRefund', `${String(params.year)}-Q${String(params.quarter)}`);
    if (params.action === 'confirm') {
      if (e.status !== 'open') return problem(409, 'excise_wrong_status', { year: String(e.year), quarter: String(e.quarter), status: e.status });
      const b = await body<{ mileageRecords?: boolean; specificationSigned?: boolean }>(request);
      Object.assign(e, { mileage: !!b.mileageRecords, signed: !!b.specificationSigned });
      withConditions(e);
      return ok(exciseDetail(e));
    }
    if (params.action === 'submit') {
      if (e.status !== 'open') return problem(409, 'excise_wrong_status', { year: String(e.year), quarter: String(e.quarter), status: e.status });
      const failed = e.conditions.filter((c) => !c.ok).map((c) => c.code);
      if (failed.length) return problem(422, 'excise_conditions_not_met', { failed: failed.join(',') });
      if (!e.quarterEnded) return problem(422, 'excise_quarter_not_ended', { periodTo: `${e.year}-12-31` });
      if (!modState().exciseSettings.confirmed) return problem(422, 'excise_rate_unconfirmed', { rate: '11.25' });
      Object.assign(e, { status: 'submitted', submittedAt: new Date().toISOString() });
      return ok(exciseDetail(e));
    }
    if (params.action === 'decision') {
      if (e.status !== 'submitted') return problem(409, 'excise_wrong_status', { year: String(e.year), quarter: String(e.quarter), status: e.status });
      const b = await body<{ approved?: boolean; approvedAmount?: string; note?: string }>(request);
      const total = e.vehicles.reduce((a, v) => a + Number(v.amount.amount), 0);
      Object.assign(e, b.approved ? { status: 'approved', decidedAt: new Date().toISOString(), approvedAmount: m(b.approvedAmount ? Number(b.approvedAmount) : total, 'RSD') } : { status: 'open', decidedAt: new Date().toISOString() });
      return ok(exciseDetail(e));
    }
    if (params.action === 'mark-paid') {
      if (e.status !== 'approved') return problem(409, 'excise_wrong_status', { year: String(e.year), quarter: String(e.quarter), status: e.status });
      Object.assign(e, { status: 'paid', paidAt: new Date().toISOString() });
      return ok(exciseDetail(e));
    }
    return notFound('action', params.action);
  }),
];
