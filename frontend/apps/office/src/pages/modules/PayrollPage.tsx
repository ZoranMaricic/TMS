import { downloadFile, payrollFile, useConfirmPayrollDeduction, useConfirmPayrollRates, useMe, usePayrollAction, usePayrollRun, usePayrollRuns, usePayrollSettings, type PayrollRun } from '@tms/api-client';
import { Button, PageSkeleton, Pill, useToast, type PillTone } from '@tms/ui';
import { useTranslation } from 'react-i18next';
import { useSearchParams } from 'react-router';
import { Chips, KpiStrip, ModuleHeader, Note, QueryGate } from '../../components/module/ModuleKit';
import { card, num, table, td, tfootCell, th, useErrorText } from '../../lib/moduleKit';
import { useFormat } from '../../lib/useFormat';
import { useMessage } from '../../lib/useMessage';

const stateTone: Record<PayrollRun['state'], PillTone> = { draft: 'warn', approved: 'info', paid: 'success' };

function useMonthLabel() {
  const { i18n } = useTranslation();
  const fmt = new Intl.DateTimeFormat(i18n.language === 'en' ? 'en-GB' : 'sr-Latn', { month: 'long', year: 'numeric', timeZone: 'UTC' });
  /** `cap` capitalises for stand-alone use (chips); mid-sentence Serbian month names stay lower case. */
  return (month: string, cap = false) => {
    const s = fmt.format(new Date(`${month}-15T12:00:00Z`));
    return cap ? s.charAt(0).toUpperCase() + s.slice(1) : s;
  };
}

export function PayrollPage() {
  const { t } = useTranslation();
  const runs = usePayrollRuns();
  const [params, setParams] = useSearchParams();
  const label = useMonthLabel();
  return (
    <div className="flex flex-col gap-5">
      <title>{`${t('payroll.title')} · TMS`}</title>
      <QueryGate query={runs}>
        {(list) => {
          const sorted = [...list].sort((a, b) => b.month.localeCompare(a.month));
          const current = sorted.find((r) => r.month === params.get('month')) ?? sorted[0] ?? null;
          return (
            <>
              {current && (
                <div className="flex justify-end">
                  <Chips label={t('payroll.monthLabel')} value={current.month} onChange={(m) => setParams({ month: m })} items={sorted.map((r) => ({ key: r.month, label: label(r.month, true) }))} />
                </div>
              )}
              {current ? <RunView id={current.id} /> : <ModuleHeader title={t('payroll.title')} subtitle={t('payroll.none')} />}
            </>
          );
        }}
      </QueryGate>
    </div>
  );
}

function RunView({ id }: { id: string }) {
  const { t } = useTranslation();
  const f = useFormat();
  const msg = useMessage();
  const toast = useToast();
  const errText = useErrorText();
  const label = useMonthLabel();
  const me = useMe();
  const canWrite = !!me.data?.permissions.includes('finance.write');
  const run = usePayrollRun(id);
  const settings = usePayrollSettings();
  const action = usePayrollAction();
  const confirmRates = useConfirmPayrollRates();
  const confirmDeduction = useConfirmPayrollDeduction();
  if (run.isPending) return <PageSkeleton rows={4} />;
  if (!run.data) return null;
  const r = run.data;
  const rsd = (a: string) => f.money({ amount: a, currency: 'RSD' });
  const amt = (a: string) => (Number(a) ? f.amount(a, 2) : '—');
  const pill = r.state === 'paid' && r.paidAt ? t('payroll.state.paidOn', { date: f.date(`${r.paidAt}T12:00:00Z`) }) : t(`payroll.state.${r.state}`);
  const st = settings.data;
  const download = (kind: 'export' | 'payment-order') =>
    downloadFile(payrollFile(r, kind), `${kind}-${r.month}.csv`).then(
      () => toast(t(kind === 'export' ? 'payroll.toast.exported' : 'payroll.toast.paymentOrder'), 'success'),
      () => toast(t('common:errors.unknown'), 'error'),
    );
  const act = (a: 'approve' | 'mark-paid') =>
    action.mutate({ run: r, action: a }, { onSuccess: () => toast(t(a === 'approve' ? 'payroll.toast.approved' : 'payroll.toast.paid', { month: label(r.month) }), 'success'), onError: (e) => toast(errText(e), 'error') });
  const cols = ['driver', 'vehicle', 'base', 'days', 'perDiem', 'overtime', 'deductions', 'total'] as const;

  return (
    <>
      <ModuleHeader
        title={t('payroll.titleMonth', { month: label(r.month) })}
        badge={<Pill tone={stateTone[r.state]}>{pill}</Pill>}
        subtitle={
          r.state === 'paid' && r.paidAt
            ? t('payroll.notePaid', { date: f.date(`${r.paidAt.slice(0, 10)}T12:00:00Z`) })
            : st
              ? t('payroll.note', { due: f.date(`${r.dueDate}T12:00:00Z`), rate: f.money({ amount: st.perDiemAbroadEur, currency: 'EUR' }, 0), fx: f.amount(st.eurRsdRate, 4) })
              : t('payroll.noteDue', { due: f.date(`${r.dueDate}T12:00:00Z`) })
        }
      />
      <KpiStrip
        label={t('payroll.kpiLabel')}
        items={[
          { label: t('payroll.kpi.total'), value: rsd(r.totals.total), sub: t('payroll.kpi.drivers', { count: r.lines.length }) },
          { label: t('payroll.kpi.perDiem'), value: rsd(r.totals.perDiemRsd), sub: t('payroll.kpi.days', { count: r.totals.daysAbroad }) },
          { label: t('payroll.kpi.overtime'), value: rsd(r.totals.overtime), sub: t('payroll.kpi.overtimeSub') },
          { label: t('payroll.kpi.deductions'), value: rsd(r.totals.deductions), sub: Number(r.totals.deductions) ? t('payroll.kpi.deductionsPending') : t('payroll.kpi.none'), tone: Number(r.totals.deductions) ? 'danger' : undefined },
        ]}
      />
      {r.state === 'draft' && !r.ratesConfirmed && (
        <Note tone="info" testId="payroll-rates">
          <span className="flex flex-wrap items-center justify-between gap-2">
            {t('payroll.ratesUnconfirmed')}
            {canWrite && (
              <Button
                size="sm"
                variant="secondary"
                aria-disabled={confirmRates.isPending || undefined}
                onClick={() => confirmRates.mutate({ run: r }, { onSuccess: () => toast(t('payroll.toast.ratesConfirmed'), 'success'), onError: (e) => toast(errText(e), 'error') })}
              >
                {t('payroll.confirmRates')}
              </Button>
            )}
          </span>
        </Note>
      )}
      {r.state !== 'paid' && r.warnings.length > 0 && (
        <Note title={t('payroll.checkBefore')} testId="payroll-warnings">
          <ul className="m-0 flex list-disc flex-col gap-0.5 pl-5">
            {r.warnings.map((w, i) => (
              <li key={i}>
                {msg(w, 'modmsg')}
                {w.params?.blocking === 'true' && <strong className="font-semibold"> {t('payroll.blocking')}</strong>}
              </li>
            ))}
          </ul>
        </Note>
      )}
      <div className={`${card} overflow-x-auto`}>
        <table className={table}>
          <caption className="sr-only">{t('payroll.titleMonth', { month: label(r.month) })}</caption>
          <thead>
            <tr>
              {cols.map((c) => (
                <th key={c} scope="col" className={`${th} ${c === 'driver' || c === 'vehicle' ? '' : 'text-right'}`}>
                  {t(`payroll.cols.${c}`)}
                </th>
              ))}
            </tr>
          </thead>
          <tbody>
            {r.lines.map((l) => (
              <tr key={l.driverId} data-testid="payroll-row">
                <th scope="row" className={`${td} text-left font-medium`}>
                  {l.driverName}
                </th>
                <td className={`${td} id-mono`}>{l.vehicle ?? '—'}</td>
                <td className={`${td} ${num}`}>{amt(l.baseSalary)}</td>
                <td className={`${td} ${num}`}>{l.daysAbroad ? t('payroll.daysShort', { count: l.daysAbroad }) : '—'}</td>
                <td className={`${td} ${num}`}>
                  {amt(l.perDiemRsd)}
                  {Number(l.perDiemEur) > 0 && <div className="text-[12.5px] text-muted">{f.money({ amount: l.perDiemEur, currency: 'EUR' }, 0)}</div>}
                </td>
                <td className={`${td} ${num}`}>{amt(l.overtime)}</td>
                <td className={`${td} ${num} ${Number(l.deductions) ? 'text-danger-ink' : 'text-muted'}`}>
                  {Number(l.deductions) ? `−${f.amount(l.deductions, 2)}` : '—'}
                  {Number(l.deductions) > 0 && !l.deductionConfirmed && (
                    <div className="text-[12.5px] font-medium text-warn-ink">
                      {t('payroll.deductionUnconfirmed')}
                      {canWrite && r.state === 'draft' && (
                        <Button
                          size="sm"
                          variant="quiet"
                          className="ml-1 h-7 px-2"
                          aria-label={t('payroll.confirmDeductionFor', { driver: l.driverName })}
                          aria-disabled={confirmDeduction.isPending || undefined}
                          onClick={() => confirmDeduction.mutate({ run: r, line: l }, { onSuccess: () => toast(t('payroll.toast.deductionConfirmed', { driver: l.driverName }), 'success'), onError: (e) => toast(errText(e), 'error') })}
                        >
                          {t('payroll.confirmDeduction')}
                        </Button>
                      )}
                    </div>
                  )}
                  {l.deductionNote && <div className="max-w-[220px] text-[12.5px] whitespace-normal text-muted">{l.deductionNote}</div>}
                </td>
                <td className={`${td} ${num} font-semibold`}>{f.amount(l.total, 2)}</td>
              </tr>
            ))}
          </tbody>
          <tfoot>
            <tr>
              <th scope="row" colSpan={2} className={`${tfootCell} text-left`}>
                {t('payroll.total')}
              </th>
              <td className={`${tfootCell} ${num}`}>{f.amount(r.totals.baseSalary, 2)}</td>
              <td className={tfootCell} />
              <td className={`${tfootCell} ${num}`}>{f.amount(r.totals.perDiemRsd, 2)}</td>
              <td className={`${tfootCell} ${num}`}>{f.amount(r.totals.overtime, 2)}</td>
              <td className={`${tfootCell} ${num}`}>{Number(r.totals.deductions) ? `−${f.amount(r.totals.deductions, 2)}` : '—'}</td>
              <td className={`${tfootCell} ${num}`}>{f.amount(r.totals.total, 2)}</td>
            </tr>
          </tfoot>
        </table>
      </div>
      <div className="flex flex-wrap justify-end gap-2">
        <Button size="sm" variant="secondary" onClick={() => void download('export')}>
          {t('payroll.export')}
        </Button>
        {r.state !== 'draft' && (
          <Button size="sm" variant="secondary" onClick={() => void download('payment-order')}>
            {t('payroll.paymentOrder')}
          </Button>
        )}
        {canWrite && r.state === 'draft' && r.canApprove && (
          <Button size="sm" aria-disabled={action.isPending || undefined} onClick={() => act('approve')}>
            {t('payroll.approve')}
          </Button>
        )}
        {canWrite && r.state === 'draft' && !r.canApprove && (
          <span className="self-center text-[13px] text-muted" data-testid="payroll-blocked">
            {t('payroll.resolveFirst')}
          </span>
        )}
        {canWrite && r.state === 'approved' && (
          <Button size="sm" aria-disabled={action.isPending || undefined} onClick={() => act('mark-paid')}>
            {t('payroll.markPaid')}
          </Button>
        )}
      </div>
    </>
  );
}
