import { errorProps, useCreateVatRefund, useImportCardTransactions, useMe, useVatKpis, useRemoveVatReceipt, useVatAction, useVatAppeal, useVatDecision, useVatRefund, useVatRefunds, type VatRefund, type VatRefundDetail } from '@tms/api-client';
import { Button, cn, Dialog, Drawer, Field, Input, PageSkeleton, Pill, useToast, type PillTone } from '@tms/ui';
import { useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useSearchParams } from 'react-router';
import { Chips, KpiStrip, KpiStripSkeleton, ModuleHeader, Note, QueryGate, SectionTitle } from '../../components/module/ModuleKit';
import { card, num, table, td, tfootCell, th, useCountry, useErrorText, useNoteText } from '../../lib/moduleKit';
import { useFormat } from '../../lib/useFormat';
import { useMessage } from '../../lib/useMessage';

type Filter = 'all' | 'open' | 'closed';
const OPEN: VatRefund['state'][] = ['draft', 'submitted', 'approved', 'appeal'];
const stateTone: Record<VatRefund['state'], PillTone> = { draft: 'warn', submitted: 'progress', approved: 'info', paid: 'success', rejected: 'danger', appeal: 'progress' };
const STEPS = ['draft', 'submitted', 'decision', 'paid'] as const;
const COUNTRIES = ['AT', 'BG', 'DE', 'HR', 'HU', 'IT', 'RO', 'SI'];
const day = (iso: string) => `${iso.slice(0, 10)}T12:00:00Z`;
/** A claim covers an ended period, so the form starts with the last full quarter. */
function lastFullQuarter(now = new Date()) {
  const q = Math.floor(now.getMonth() / 3); // current quarter, 0-based
  const year = q === 0 ? now.getFullYear() - 1 : now.getFullYear();
  const pq = q === 0 ? 3 : q - 1;
  const pad = (n: number) => String(n).padStart(2, '0');
  const end = new Date(Date.UTC(year, pq * 3 + 3, 0));
  return { periodFrom: `${year}-${pad(pq * 3 + 1)}-01`, periodTo: `${year}-${pad(pq * 3 + 3)}-${pad(end.getUTCDate())}` };
}


export function VatRefundsPage() {
  const { t } = useTranslation();
  const refunds = useVatRefunds();
  const me = useMe();
  const canWrite = !!me.data?.permissions.includes('finance.write');
  const [creating, setCreating] = useState(false);
  const [importing, setImporting] = useState(false);
  return (
    <div className="flex flex-col gap-5">
      <title>{`${t('vatRefund.title')} · TMS`}</title>
      <ModuleHeader
        title={t('vatRefund.title')}
        subtitle={t('vatRefund.subtitle')}
        actions={
          canWrite && (
            <span className="flex flex-wrap gap-2">
              <Button size="sm" variant="secondary" onClick={() => setImporting(true)}>
                {t('vatRefund.importCards')}
              </Button>
              <Button size="sm" onClick={() => setCreating(true)}>
                {t('vatRefund.new')}
              </Button>
            </span>
          )
        }
      />
      <QueryGate query={refunds}>{(list) => <VatView list={list} canWrite={canWrite} />}</QueryGate>
      {creating && <CreateDialog onClose={() => setCreating(false)} />}
      {importing && <ImportCardsDialog onClose={() => setImporting(false)} />}
    </div>
  );
}

function VatView({ list, canWrite }: { list: VatRefund[]; canWrite: boolean }) {
  const { t } = useTranslation();
  const f = useFormat();
  const country = useCountry();
  const [params, setParams] = useSearchParams();
  const filter = (['open', 'closed'].includes(params.get('state') ?? '') ? params.get('state') : 'all') as Filter;
  const openNumber = params.get('refund');
  const openRefund = list.find((v) => v.number === openNumber) ?? null;
  const set = (k: string, v: string | null) =>
    setParams((p) => {
      const n = new URLSearchParams(p);
      if (v) n.set(k, v);
      else n.delete(k);
      return n;
    });
  const isOpen = (v: VatRefund) => OPEN.includes(v.state);
  const rows = list.filter((v) => filter === 'all' || (filter === 'open' ? isOpen(v) : !isOpen(v)));
  const kq = useVatKpis();
  const k = kq.data;
  const dateCell = (v: VatRefund) => {
    if ((v.state === 'approved' || v.state === 'rejected' || v.state === 'paid') && v.decidedAt) return t('vatRefund.when.decided', { date: f.date(day(v.decidedAt)) });
    if (v.state === 'submitted' && v.submittedAt) return t('vatRefund.when.submitted', { date: f.date(day(v.submittedAt)) });
    return t('vatRefund.when.deadline', { date: f.date(day(v.deadline)) });
  };
  const cols = ['number', 'country', 'period', 'receipts', 'gross', 'vat', 'status', 'date'] as const;

  return (
    <>
      {kq.isPending && <KpiStripSkeleton />}
      {k && (
        <KpiStrip
          label={t('vatRefund.kpiLabel')}
          items={[
            { label: t('vatRefund.kpi.inProgress'), value: f.money(k.inProgress), sub: t('vatRefund.kpi.drafts', { count: k.drafts }), tone: 'warn' },
            { label: t('vatRefund.kpi.approved'), value: f.money(k.approvedUnpaid), sub: t('vatRefund.kpi.awaitingPayment'), tone: 'accent' },
            { label: t('vatRefund.kpi.refunded'), value: f.money(k.refundedThisYear), sub: t('vatRefund.kpi.refundedSub'), tone: 'success' },
            {
              label: t('vatRefund.kpi.available'),
              value: String(k.availableReceipts),
              sub: k.nextDeadline ? t('vatRefund.kpi.nextDeadline', { date: f.date(day(k.nextDeadline)) }) : t('vatRefund.kpi.availableSub'),
            },
          ]}
        />
      )}
      <Chips
        label={t('vatRefund.filterLabel')}
        value={filter}
        onChange={(k) => set('state', k === 'all' ? null : k)}
        items={[
          { key: 'all', label: t('vatRefund.filter.all'), count: list.length },
          { key: 'open', label: t('vatRefund.filter.open'), count: list.filter(isOpen).length },
          { key: 'closed', label: t('vatRefund.filter.closed'), count: list.filter((v) => !isOpen(v)).length },
        ]}
      />
      <div className={`${card} overflow-x-auto`}>
        <table className={table}>
          <caption className="sr-only">{t('vatRefund.title')}</caption>
          <thead>
            <tr>
              {cols.map((c) => (
                <th key={c} scope="col" className={cn(th, ['receipts', 'gross', 'vat'].includes(c) && 'text-right')}>
                  {t(`vatRefund.cols.${c}`)}
                </th>
              ))}
            </tr>
          </thead>
          <tbody>
            {rows.map((v) => (
              <tr key={v.number} data-testid="vat-row">
                <td className={td}>
                  <button type="button" onClick={() => set('refund', v.number)} className="id-mono border-0 bg-transparent p-0 font-semibold text-primary-ink underline-offset-2 hover:underline">
                    {v.number}
                  </button>
                </td>
                <td className={td}>
                  {country(v.country)}
                  <div className="text-[12.5px] text-muted">{t('vatRefund.rate', { rate: v.vatRate })}</div>
                </td>
                <td className={`${td} tabular whitespace-nowrap`}>{`${f.date(day(v.periodFrom))} – ${f.date(day(v.periodTo))}`}</td>
                <td className={`${td} ${num}`}>{v.receiptsCount}</td>
                <td className={`${td} ${num}`}>{f.money(v.gross)}</td>
                <td className={`${td} ${num} font-semibold`}>{f.money(v.vat)}</td>
                <td className={td}>
                  <Pill tone={stateTone[v.state]}>{t(`vatRefund.state.${v.state}`)}</Pill>
                </td>
                <td className={`${td} text-[13px] text-muted`}>{dateCell(v)}</td>
              </tr>
            ))}
          </tbody>
        </table>
        {rows.length === 0 && (
          <p role="status" className="m-0 px-5 py-8 text-center text-muted">
            {t('vatRefund.empty')}
          </p>
        )}
      </div>
      {openRefund && <RefundDrawer refund={openRefund} canWrite={canWrite} onClose={() => set('refund', null)} />}
    </>
  );
}

function Steps({ v }: { v: VatRefundDetail }) {
  const { t } = useTranslation();
  const reached = v.state === 'draft' ? 0 : v.state === 'submitted' ? 1 : v.state === 'paid' ? 3 : 2;
  const decisionLabel = v.state === 'rejected' ? 'rejected' : v.state === 'appeal' ? 'appeal' : 'decision';
  return (
    <ol aria-label={t('vatRefund.stepsLabel')} className="m-0 flex list-none flex-wrap items-center gap-1.5 p-0 text-[13px]">
      {STEPS.map((s, i) => {
        const done = i < reached || (i === reached && (v.state === 'paid' || v.state === 'approved'));
        const current = i === reached && v.state !== 'paid' && v.state !== 'approved';
        const label = t(`vatRefund.steps.${s === 'decision' ? decisionLabel : s}`);
        return (
          <li key={s} aria-current={current ? 'step' : undefined} className="flex items-center gap-1.5">
            <span
              className={cn(
                'inline-flex h-7 items-center gap-1.5 rounded-full border px-2.5 font-medium',
                done ? 'border-success-border bg-success-soft text-success-ink' : current ? 'border-primary bg-primary-soft text-primary-ink' : 'border-border text-muted',
              )}
            >
              <span aria-hidden="true">{done ? '✓' : i + 1}</span>
              {label}
              {done && <span className="sr-only">{t('vatRefund.steps.done')}</span>}
            </span>
            {i < STEPS.length - 1 && (
              <span aria-hidden="true" className="text-muted">
                →
              </span>
            )}
          </li>
        );
      })}
    </ol>
  );
}

function RefundDrawer({ refund, canWrite, onClose }: { refund: VatRefund; canWrite: boolean; onClose: () => void }) {
  const { t } = useTranslation();
  const f = useFormat();
  const note = useNoteText();
  const toast = useToast();
  const errText = useErrorText();
  const country = useCountry();
  const q = useVatRefund(refund.id);
  const action = useVatAction();
  const remove = useRemoveVatReceipt();
  const [dialog, setDialog] = useState<null | 'decision' | 'appeal'>(null);
  const v = q.data;
  const title = `${refund.number} · ${country(refund.country)}`;
  const busy = action.isPending || remove.isPending;
  const run = (a: 'add-card-receipts' | 'submit' | 'mark-paid') =>
    v &&
    action.mutate(
      { refund: v, action: a },
      {
        onSuccess: async () => {
          if (a === 'add-card-receipts') {
            const added = ((await q.refetch()).data?.receipts.length ?? 0) - v.receipts.length;
            toast(added > 0 ? t('vatRefund.toast.added', { count: added }) : t('vatRefund.toast.noneNew'), 'success');
          }
          if (a === 'submit') toast(t('vatRefund.toast.submitted', { number: v.number }), 'success');
          if (a === 'mark-paid') toast(t('vatRefund.toast.paid', { number: v.number }), 'success');
        },
        onError: (e) => toast(errText(e), 'error'),
      },
    );
  const footer =
    canWrite && v ? (
      <div className="flex flex-wrap justify-end gap-2">
        {v.state === 'draft' && (
          <>
            <Button size="sm" variant="secondary" aria-disabled={busy || undefined} onClick={() => run('add-card-receipts')}>
              {t('vatRefund.addFromCards')}
            </Button>
            <Button size="sm" aria-disabled={busy || undefined} onClick={() => run('submit')}>
              {t('vatRefund.submit')}
            </Button>
          </>
        )}
        {(v.state === 'submitted' || v.state === 'appeal') && (
          <Button size="sm" onClick={() => setDialog('decision')}>
            {t('vatRefund.recordDecision')}
          </Button>
        )}
        {v.state === 'rejected' && (
          <Button size="sm" onClick={() => setDialog('appeal')}>
            {t('vatRefund.appeal')}
          </Button>
        )}
        {v.state === 'approved' && (
          <Button size="sm" aria-disabled={busy || undefined} onClick={() => run('mark-paid')}>
            {t('vatRefund.markPaid')}
          </Button>
        )}
      </div>
    ) : null;
  return (
    <Drawer
      open
      onOpenChange={(o) => !o && onClose()}
      title={title}
      testId="vat-drawer"
      header={
        <div className="flex flex-col gap-1">
          <div className="flex flex-wrap items-center gap-2">
            <h2 className="m-0 text-lg font-semibold">{title}</h2>
            <Pill tone={stateTone[(v ?? refund).state]}>{t(`vatRefund.state.${(v ?? refund).state}`)}</Pill>
          </div>
          <p className="m-0 text-[13px] text-muted">{t('vatRefund.periodLine', { from: f.date(day(refund.periodFrom)), to: f.date(day(refund.periodTo)), rate: refund.vatRate })}</p>
        </div>
      }
      footer={footer}
    >
      {!v ? (
        <PageSkeleton rows={3} />
      ) : (
        <div className="flex flex-col gap-4">
          <Steps v={v} />
          {v.issue && <Note title={t('vatRefund.issueTitle')}>{note(v.issue)}</Note>}
          {v.rejection && (v.state === 'rejected' || v.state === 'appeal') && (
            <Note tone="danger" title={t('vatRefund.rejectedTitle')}>
              {note(v.rejection)}
              {v.state === 'rejected' && v.appealDeadline && <span className="mt-1 block">{t('vatRefund.appealBy', { date: f.date(day(v.appealDeadline)) })}</span>}
            </Note>
          )}
          {v.approvedVat && (
            <Note tone="info" title={t('vatRefund.approvedTitle')}>
              {t('vatRefund.approvedVat', { amount: f.money(v.approvedVat) })}
            </Note>
          )}
          <SectionTitle>{t('vatRefund.receipts', { count: v.receipts.length })}</SectionTitle>
          {v.receipts.length === 0 ? (
            <p className="m-0 text-[13.5px] text-muted">{t('vatRefund.noReceipts')}</p>
          ) : (
            <div className="overflow-x-auto rounded-lg border border-border">
              <table className={table}>
                <caption className="sr-only">{t('vatRefund.receipts', { count: v.receipts.length })}</caption>
                <thead>
                  <tr>
                    <th scope="col" className={th}>
                      {t('vatRefund.rcols.date')}
                    </th>
                    <th scope="col" className={th}>
                      {t('vatRefund.rcols.description')}
                    </th>
                    <th scope="col" className={`${th} text-right`}>
                      {t('vatRefund.rcols.gross')}
                    </th>
                    <th scope="col" className={`${th} text-right`}>
                      {t('vatRefund.rcols.vat')}
                    </th>
                    {canWrite && v.state === 'draft' && (
                      <th scope="col" className={`${th} w-10 px-1`}>
                        <span className="sr-only">{t('vatRefund.rcols.action')}</span>
                      </th>
                    )}
                  </tr>
                </thead>
                <tbody>
                  {v.receipts.map((r) => (
                    <tr key={r.id}>
                      <td className={`${td} tabular whitespace-nowrap`}>{f.date(day(r.date))}</td>
                      <td className={td}>
                        {r.description}
                        <div className="text-[12.5px] text-muted">
                          <span className="id-mono">{r.vehicle}</span> · {t(`vatRefund.category.${r.category}`, { defaultValue: r.category })}
                        </div>
                      </td>
                      <td className={`${td} ${num}`}>{f.money(r.gross)}</td>
                      <td className={`${td} ${num}`}>{f.money(r.vat)}</td>
                      {canWrite && v.state === 'draft' && (
                        <td className={`${td} w-10 px-1 py-2 text-right`}>
                          <Button
                            size="sm"
                            variant="quiet"
                            className="h-8 w-8 px-0"
                            title={t('vatRefund.remove')}
                            aria-label={t('vatRefund.removeReceipt', { description: r.description })}
                            aria-disabled={busy || undefined}
                            onClick={() => remove.mutate({ refund: v, receiptId: r.id }, { onSuccess: () => toast(t('vatRefund.toast.removed'), 'success'), onError: (e) => toast(errText(e), 'error') })}
                          >
                            <svg aria-hidden="true" viewBox="0 0 24 24" className="h-4 w-4" fill="none" stroke="currentColor" strokeWidth={2} strokeLinecap="round">
                              <path d="M6 6l12 12M18 6 6 18" />
                            </svg>
                          </Button>
                        </td>
                      )}
                    </tr>
                  ))}
                </tbody>
                <tfoot>
                  <tr>
                    <th scope="row" colSpan={2} className={`${tfootCell} text-left`}>
                      {t('vatRefund.total')}
                    </th>
                    <td className={`${tfootCell} ${num}`}>{f.money(v.gross)}</td>
                    <td className={`${tfootCell} ${num}`}>{f.money(v.vat)}</td>
                    {canWrite && v.state === 'draft' && <td className={tfootCell} />}
                  </tr>
                </tfoot>
              </table>
            </div>
          )}
        </div>
      )}
      {v && dialog === 'decision' && <DecisionDialog refund={v} onClose={() => setDialog(null)} />}
      {v && dialog === 'appeal' && <AppealDialog refund={v} onClose={() => setDialog(null)} />}
    </Drawer>
  );
}

function DecisionDialog({ refund, onClose }: { refund: VatRefundDetail; onClose: () => void }) {
  const { t } = useTranslation();
  const toast = useToast();
  const errText = useErrorText();
  const decide = useVatDecision();
  const [approved, setApproved] = useState(true);
  const [amount, setAmount] = useState(refund.vat.amount);
  const [reason, setReason] = useState('');
  const [err, setErr] = useState<string | undefined>();
  return (
    <Dialog open onOpenChange={(o) => !o && onClose()} title={t('vatRefund.decision.title', { number: refund.number })}>
      <form
        noValidate
        className="mt-3 flex flex-col gap-3"
        onSubmit={(e) => {
          e.preventDefault();
          const n = Number(amount.replace(',', '.'));
          if (approved && !(n >= 0 && n <= Number(refund.vat.amount))) return setErr(t('vatRefund.decision.amountInvalid'));
          if (!approved && !reason.trim()) return setErr(t('vatRefund.decision.reasonRequired'));
          decide.mutate(
            approved ? { refund, approved, approvedVat: { amount: n.toFixed(2), currency: refund.vat.currency } } : { refund, approved, reason: reason.trim() },
            {
              onSuccess: () => {
                toast(t(approved ? 'vatRefund.toast.approved' : 'vatRefund.toast.rejected', { number: refund.number }), 'success');
                onClose();
              },
              onError: (x) => setErr(errText(x)),
            },
          );
        }}
      >
        <fieldset className="m-0 flex flex-col gap-2 border-0 p-0">
          <legend className="mb-1 text-[13px] font-medium">{t('vatRefund.decision.outcome')}</legend>
          {[true, false].map((ok) => (
            <label key={String(ok)} className="flex items-center gap-2 text-[13.5px]">
              <input type="radio" name="outcome" checked={approved === ok} onChange={() => (setApproved(ok), setErr(undefined))} />
              {t(ok ? 'vatRefund.decision.approved' : 'vatRefund.decision.rejected')}
            </label>
          ))}
        </fieldset>
        {approved ? (
          <Field label={t('vatRefund.decision.amount', { currency: refund.vat.currency })} error={err}>
            {(p) => <Input {...p} inputMode="decimal" value={amount} onChange={(e) => (setAmount(e.target.value), setErr(undefined))} />}
          </Field>
        ) : (
          <Field label={t('vatRefund.decision.reason')} error={err}>
            {(p) => <textarea {...p} rows={3} value={reason} onChange={(e) => (setReason(e.target.value), setErr(undefined))} className="rounded-lg border border-input-border bg-surface px-3 py-2 text-sm text-ink" />}
          </Field>
        )}
        <div className="flex justify-end gap-2">
          <Button type="button" size="sm" variant="secondary" onClick={onClose}>
            {t('common:cancel')}
          </Button>
          <Button type="submit" size="sm" aria-disabled={decide.isPending || undefined}>
            {t('vatRefund.decision.save')}
          </Button>
        </div>
      </form>
    </Dialog>
  );
}

function AppealDialog({ refund, onClose }: { refund: VatRefundDetail; onClose: () => void }) {
  const { t } = useTranslation();
  const toast = useToast();
  const errText = useErrorText();
  const appeal = useVatAppeal();
  const [text, setText] = useState('');
  const [err, setErr] = useState<string | undefined>();
  return (
    <Dialog open onOpenChange={(o) => !o && onClose()} title={t('vatRefund.appealDialog.title', { number: refund.number })} description={t('vatRefund.appealDialog.hint')}>
      <form
        noValidate
        className="mt-3 flex flex-col gap-3"
        onSubmit={(e) => {
          e.preventDefault();
          if (!text.trim()) return setErr(t('vatRefund.appealDialog.required'));
          appeal.mutate(
            { refund, note: text.trim() },
            {
              onSuccess: () => {
                toast(t('vatRefund.toast.appeal', { number: refund.number }), 'success');
                onClose();
              },
              onError: (x) => setErr(errText(x)),
            },
          );
        }}
      >
        <Field label={t('vatRefund.appealDialog.note')} error={err}>
          {(p) => <textarea {...p} rows={4} value={text} onChange={(e) => (setText(e.target.value), setErr(undefined))} className="rounded-lg border border-input-border bg-surface px-3 py-2 text-sm text-ink" />}
        </Field>
        <div className="flex justify-end gap-2">
          <Button type="button" size="sm" variant="secondary" onClick={onClose}>
            {t('common:cancel')}
          </Button>
          <Button type="submit" size="sm" aria-disabled={appeal.isPending || undefined}>
            {t('vatRefund.appealDialog.send')}
          </Button>
        </div>
      </form>
    </Dialog>
  );
}

function CreateDialog({ onClose }: { onClose: () => void }) {
  const { t } = useTranslation();
  const toast = useToast();
  const country = useCountry();
  const create = useCreateVatRefund();
  const [, setParams] = useSearchParams();
  const [form, setForm] = useState(() => ({ country: 'HU', ...lastFullQuarter() }));
  const [error, setError] = useState<string | null>(null);
  const set = (k: keyof typeof form) => (e: React.ChangeEvent<HTMLInputElement | HTMLSelectElement>) => {
    setForm((x) => ({ ...x, [k]: e.target.value }));
    setError(null);
  };
  return (
    <Dialog open onOpenChange={(o) => !o && onClose()} title={t('vatRefund.form.title')} description={t('vatRefund.form.description')}>
      <form
        noValidate
        className="mt-3 flex flex-col gap-3"
        onSubmit={(e) => {
          e.preventDefault();
          if (!form.periodFrom || !form.periodTo || form.periodFrom > form.periodTo) return setError(t('common:errors.invalid_period'));
          create.mutate(form, {
            onSuccess: (v) => {
              toast(t('vatRefund.toast.created', { number: v.number }), 'success');
              onClose();
              setParams({ refund: v.number });
            },
            onError: (x) => {
              const p = errorProps(x);
              setError(t(`common:errors.${p.code ?? 'unknown'}`, { ...(p.params ?? {}), defaultValue: t('common:errors.unknown') }));
            },
          });
        }}
      >
        <Field label={t('vatRefund.form.country')}>
          {(p) => (
            <select {...p} value={form.country} onChange={set('country')} className="h-10 rounded-lg border border-input-border bg-surface px-3 text-ink">
              {COUNTRIES.map((c) => (
                <option key={c} value={c}>
                  {country(c)}
                </option>
              ))}
            </select>
          )}
        </Field>
        <div className="grid grid-cols-2 gap-3">
          <Field label={t('vatRefund.form.from')} error={error ?? undefined}>
            {(p) => <Input {...p} type="date" value={form.periodFrom} onChange={set('periodFrom')} />}
          </Field>
          <Field label={t('vatRefund.form.to')}>{(p) => <Input {...p} type="date" value={form.periodTo} onChange={set('periodTo')} />}</Field>
        </div>
        <div className="flex justify-end gap-2">
          <Button type="button" size="sm" variant="secondary" onClick={onClose}>
            {t('common:cancel')}
          </Button>
          <Button type="submit" size="sm" aria-disabled={create.isPending || undefined}>
            {t('vatRefund.form.save')}
          </Button>
        </div>
      </form>
    </Dialog>
  );
}

/** Fuel and toll card exports (DKV, NIS, OMV …) as CSV; the receipts then show up under "Add receipts from cards". */
function ImportCardsDialog({ onClose }: { onClose: () => void }) {
  const { t } = useTranslation();
  const errText = useErrorText();
  const msg = useMessage();
  const imp = useImportCardTransactions();
  const fileRef = useRef<HTMLInputElement>(null);
  const [file, setFile] = useState<File | null>(null);
  const [err, setErr] = useState<string | undefined>();
  const r = imp.data;
  return (
    <Dialog open onOpenChange={(o) => !o && onClose()} title={t('vatRefund.cardImport.title')} description={t('vatRefund.cardImport.hint')}>
      <form
        noValidate
        className="mt-3 flex flex-col gap-3"
        onSubmit={(e) => {
          e.preventDefault();
          if (!file) return setErr(t('common:errors.file_required'));
          imp.mutate(file, { onError: (x) => setErr(errText(x)) });
        }}
      >
        <Field label={t('vatRefund.cardImport.file')} error={err}>
          {(p) => (
            <input
              {...p}
              ref={fileRef}
              type="file"
              accept=".csv,text/csv"
              data-testid="card-file"
              onChange={(e) => (setFile(e.target.files?.[0] ?? null), setErr(undefined), imp.reset())}
              className="text-sm file:mr-3 file:h-9 file:rounded-lg file:border file:border-input-border file:bg-surface file:px-3 file:text-sm file:text-ink"
            />
          )}
        </Field>
        <p className="m-0 text-[12.5px] text-muted">
          {t('vatRefund.cardImport.columns')} <code className="id-mono break-all">date, provider, country, description, category, vehicle, liters, gross, vat, vatRate, currency, plateOnReceipt</code>
        </p>
        {r && (
          <div role="status" className="flex flex-col gap-1 rounded-lg bg-surface-2 px-3 py-2.5 text-[13.5px]" data-testid="card-import-result">
            <span>{t('vatRefund.cardImport.result', { imported: r.imported, skipped: r.skippedDuplicates })}</span>
            {r.errors.length > 0 && (
              <>
                <span className="font-medium text-warn-ink">{t('vatRefund.cardImport.rowErrors', { count: r.errors.length })}</span>
                <ul className="m-0 list-disc pl-5 text-[12.5px]">
                  {r.errors.map((x, i) => (
                    <li key={i}>{msg(x, 'modmsg')}</li>
                  ))}
                </ul>
              </>
            )}
          </div>
        )}
        <div className="flex justify-end gap-2">
          <Button type="button" size="sm" variant="secondary" onClick={onClose}>
            {t(r ? 'vatRefund.cardImport.done' : 'common:cancel')}
          </Button>
          {!r && (
            <Button type="submit" size="sm" aria-disabled={imp.isPending || undefined}>
              {t('vatRefund.cardImport.submit')}
            </Button>
          )}
        </div>
      </form>
    </Dialog>
  );
}
