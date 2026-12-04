import { downloadFile, errorProps, exciseSpecification, useConfirmExcise, useConfirmExciseRate, useExciseAction, useExciseDecision, useExciseQuarters, useExciseRefund, useMe, type ExciseRefund } from '@tms/api-client';
import { Button, cn, Dialog, Field, Input, PageSkeleton, Pill, useToast, type PillTone } from '@tms/ui';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useSearchParams } from 'react-router';
import { Chips, KpiStrip, ModuleHeader, Note, QueryGate, SectionTitle } from '../../components/module/ModuleKit';
import { card, num, table, td, tfootCell, th, useErrorText } from '../../lib/moduleKit';
import { useFormat } from '../../lib/useFormat';
import { useMessage } from '../../lib/useMessage';

const stateTone: Record<ExciseRefund['state'], PillTone> = { open: 'info', submitted: 'progress', approved: 'info', paid: 'success' };
const day = (iso: string) => `${iso.slice(0, 10)}T12:00:00Z`;
const quarterLabel = (year: number, quarter: number) => `Q${quarter} ${year}`;
/** Conditions the accountant confirms by hand; the others the server derives from receipts and vehicles. */
const MANUAL = ['mileageRecords', 'specificationSigned'] as const;

export function ExcisePage() {
  const { t } = useTranslation();
  const quarters = useExciseQuarters();
  const [params, setParams] = useSearchParams();
  return (
    <div className="flex flex-col gap-5">
      <title>{`${t('excise.title')} · TMS`}</title>
      <QueryGate query={quarters}>
        {(list) => {
          const sorted = [...list].sort((a, b) => b.key.localeCompare(a.key));
          const q = sorted.find((x) => x.key === params.get('quarter'))?.key ?? sorted[0]?.key ?? null;
          return (
            <>
              {q && (
                <div className="flex justify-end">
                  <Chips label={t('excise.quarterLabel')} value={q} onChange={(k) => setParams({ quarter: k })} items={sorted.map((x) => ({ key: x.key, label: quarterLabel(x.year, x.quarter) }))} />
                </div>
              )}
              {q ? <QuarterView quarterKey={q} /> : <ModuleHeader title={t('excise.title')} subtitle={t('excise.none')} />}
            </>
          );
        }}
      </QueryGate>
    </div>
  );
}

function QuarterView({ quarterKey }: { quarterKey: string }) {
  const { t } = useTranslation();
  const f = useFormat();
  const msg = useMessage();
  const toast = useToast();
  const errText = useErrorText();
  const me = useMe();
  const canWrite = !!me.data?.permissions.includes('finance.write');
  const q = useExciseRefund(quarterKey);
  const act = useExciseAction();
  const [deciding, setDeciding] = useState(false);
  const confirmRate = useConfirmExciseRate();
  if (q.isPending) return <PageSkeleton rows={4} />;
  if (!q.data) return null;
  const e = q.data;
  const label = quarterLabel(e.year, e.quarter);
  const rsd = (a: string) => f.money({ amount: a, currency: 'RSD' });
  const checkName = (code: string) => t(`excise.check.${code}`, { defaultValue: code });
  const fixCount = e.lines.filter((l) => l.warnings.length > 0).length;
  const subtitle = e.state === 'open' ? t('excise.note', { due: f.date(day(e.deadline)) }) : t(`excise.noteState.${e.state}`);
  const exportSpec = () =>
    downloadFile(exciseSpecification(e), `excise-${e.key}.csv`).then(
      () => toast(t('excise.toast.exported'), 'success'),
      () => toast(t('common:errors.unknown'), 'error'),
    );
  const run = (a: 'submit' | 'mark-paid') =>
    act.mutate(
      { e, action: a },
      {
        onSuccess: () => toast(t(a === 'submit' ? 'excise.toast.submitted' : 'excise.toast.paid', { quarter: label }), 'success'),
        onError: (x) => {
          const p = errorProps(x);
          if (p.code === 'excise_conditions_not_met')
            toast(
              t('excise.conditionsNotMet', {
                failed: (p.params?.failed ?? '')
                  .split(',')
                  .filter(Boolean)
                  .map(checkName)
                  .join('; '),
              }),
              'error',
            );
          else toast(errText(x), 'error');
        },
      },
    );

  return (
    <>
      <ModuleHeader title={t('excise.titleQuarter', { quarter: label })} badge={<Pill tone={stateTone[e.state]}>{t(`excise.state.${e.state}`)}</Pill>} subtitle={subtitle} />
      {!e.rateConfirmed && e.state === 'open' && (
        <Note tone="info" testId="excise-rate">
          <span className="flex flex-wrap items-center justify-between gap-2">
            {t('excise.rateUnconfirmed', { rate: f.amount(e.rate.amount, 2) })}
            {canWrite && (
              <Button
                size="sm"
                variant="secondary"
                aria-disabled={confirmRate.isPending || undefined}
                onClick={() => confirmRate.mutate(undefined, { onSuccess: () => toast(t('excise.toast.rateConfirmed'), 'success'), onError: (x) => toast(errText(x), 'error') })}
              >
                {t('excise.confirmRate')}
              </Button>
            )}
          </span>
        </Note>
      )}
      <KpiStrip
        label={t('excise.kpiLabel')}
        items={[
          { label: t('excise.kpi.liters'), value: t('excise.liters', { value: f.number(e.totals.liters) }), sub: t('excise.kpi.vehicles', { count: e.lines.length }) },
          { label: t('excise.kpi.amount'), value: rsd(e.totals.amount), sub: t('excise.kpi.rate', { rate: f.amount(e.rate.amount, 2) }), tone: 'accent' },
          { label: t('excise.kpi.toFix'), value: f.number(fixCount), sub: fixCount ? t('excise.kpi.toFixSub') : t('excise.kpi.allGood'), tone: fixCount ? 'warn' : 'success' },
          { label: t('excise.kpi.due'), value: f.date(day(e.deadline)), sub: t('excise.kpi.dueSub') },
        ]}
      />
      <div className="flex flex-wrap items-start gap-5">
        <div className={`${card} min-w-0 flex-[999_1_560px] overflow-x-auto`}>
          <table className={table}>
            <caption className="sr-only">{t('excise.titleQuarter', { quarter: label })}</caption>
            <thead>
              <tr>
                {(['plate', 'type', 'liters', 'receipts', 'amount', 'check'] as const).map((c) => (
                  <th key={c} scope="col" className={cn(th, ['liters', 'receipts', 'amount'].includes(c) && 'text-right')}>
                    {t(`excise.cols.${c}`)}
                  </th>
                ))}
              </tr>
            </thead>
            <tbody>
              {e.lines.map((l) => (
                <tr key={l.vehicleId} data-testid="excise-row">
                  <th scope="row" className={`${td} id-mono text-left font-medium`}>
                    {l.plate}
                  </th>
                  <td className={td}>
                    {l.vehicleType}
                    <div className="text-[12.5px] text-muted">{t('excise.category', { category: l.category })}</div>
                  </td>
                  <td className={`${td} ${num}`}>{f.number(l.liters)}</td>
                  <td className={`${td} ${num}`}>{l.receipts}</td>
                  <td className={`${td} ${num} font-semibold`}>{f.amount(l.amount, 2)}</td>
                  <td className={td}>
                    {l.warnings.length ? (
                      <span className="flex flex-col items-start gap-1">
                        {l.warnings.map((w, i) => (
                          <Pill key={i} tone="warn">
                            {msg(w, 'modmsg')}
                          </Pill>
                        ))}
                      </span>
                    ) : (
                      <Pill tone="success">{t('excise.ok')}</Pill>
                    )}
                  </td>
                </tr>
              ))}
            </tbody>
            <tfoot>
              <tr>
                <th scope="row" colSpan={2} className={`${tfootCell} text-left`}>
                  {t('excise.total')}
                </th>
                <td className={`${tfootCell} ${num}`}>{f.number(e.totals.liters)}</td>
                <td className={`${tfootCell} ${num}`}>{e.totals.receipts}</td>
                <td className={`${tfootCell} ${num}`}>{f.amount(e.totals.amount, 2)}</td>
                <td className={tfootCell} />
              </tr>
            </tfoot>
          </table>
        </div>
        <aside aria-label={t('excise.conditions')} className={`${card} flex flex-[1_1_280px] flex-col gap-3 p-5`} data-testid="excise-checks">
          <SectionTitle>{t('excise.conditions')}</SectionTitle>
          <ul className="m-0 flex list-none flex-col gap-2 p-0 text-[13.5px]">
            {e.checks.map((c) => (
              <li key={c.code} className="flex items-start gap-2">
                <span aria-hidden="true" className={cn('mt-px inline-flex h-5 w-5 shrink-0 items-center justify-center rounded-full text-xs font-bold', c.ok ? 'bg-success-soft text-success-ink' : 'bg-warn-soft text-warn-ink')}>
                  {c.ok ? '✓' : '!'}
                </span>
                <span>
                  {checkName(c.code)}
                  <span className={cn('block text-[12.5px]', c.ok ? 'text-success-ink' : 'text-warn-ink')}>{t(c.ok ? 'excise.checkOk' : 'excise.checkMissing')}</span>
                </span>
              </li>
            ))}
          </ul>
          {canWrite && e.state === 'open' && <ConfirmForm e={e} />}
          <p className="m-0 text-[13px] text-muted">{t('excise.rateLine', { rate: f.amount(e.rate.amount, 2) })}</p>
          <div className="flex flex-col gap-2">
            {canWrite && e.state === 'open' && e.quarterEnded && (
              <Button size="sm" aria-disabled={act.isPending || undefined} onClick={() => run('submit')}>
                {t('excise.submit')}
              </Button>
            )}
            {e.state === 'open' && !e.quarterEnded && (
              <p className="m-0 text-[13px] text-muted" data-testid="excise-not-ended">
                {t('excise.notEnded')}
              </p>
            )}
            {canWrite && e.state === 'submitted' && (
              <Button size="sm" onClick={() => setDeciding(true)}>
                {t('excise.recordDecision')}
              </Button>
            )}
            {canWrite && e.state === 'approved' && (
              <Button size="sm" aria-disabled={act.isPending || undefined} onClick={() => run('mark-paid')}>
                {t('excise.markPaid')}
              </Button>
            )}
            <Button size="sm" variant="secondary" onClick={() => void exportSpec()}>
              {t('excise.exportCsv')}
            </Button>
          </div>
        </aside>
      </div>
      {deciding && <DecisionDialog e={e} label={label} onClose={() => setDeciding(false)} />}
    </>
  );
}

/** The tax office's decision on a submitted quarter: approved with an amount, or returned with a note. */
function DecisionDialog({ e, label, onClose }: { e: ExciseRefund; label: string; onClose: () => void }) {
  const { t } = useTranslation();
  const toast = useToast();
  const errText = useErrorText();
  const decide = useExciseDecision();
  const [approved, setApproved] = useState(true);
  const [amount, setAmount] = useState(e.totals.amount);
  const [note, setNote] = useState('');
  const [err, setErr] = useState<string | undefined>();
  return (
    <Dialog open onOpenChange={(o) => !o && onClose()} title={t('excise.decision.title', { quarter: label })}>
      <form
        noValidate
        className="mt-3 flex flex-col gap-3"
        onSubmit={(ev) => {
          ev.preventDefault();
          const n = Number(amount.replace(',', '.'));
          if (approved && !(n >= 0 && n <= Number(e.totals.amount))) return setErr(t('excise.decision.amountInvalid'));
          decide.mutate(approved ? { e, approved, approvedAmount: n.toFixed(2), note: note.trim() || undefined } : { e, approved, note: note.trim() || undefined }, {
            onSuccess: () => {
              toast(t(approved ? 'excise.toast.approved' : 'excise.toast.returned', { quarter: label }), 'success');
              onClose();
            },
            onError: (x) => setErr(errText(x)),
          });
        }}
      >
        <fieldset className="m-0 flex flex-col gap-2 border-0 p-0">
          <legend className="mb-1 text-[13px] font-medium">{t('excise.decision.outcome')}</legend>
          {[true, false].map((ok) => (
            <label key={String(ok)} className="flex items-center gap-2 text-[13.5px]">
              <input type="radio" name="outcome" checked={approved === ok} onChange={() => (setApproved(ok), setErr(undefined))} />
              {t(ok ? 'excise.decision.approved' : 'excise.decision.returned')}
            </label>
          ))}
        </fieldset>
        {approved && (
          <Field label={t('excise.decision.amount')} error={err}>
            {(p) => <Input {...p} inputMode="decimal" value={amount} onChange={(x) => (setAmount(x.target.value), setErr(undefined))} />}
          </Field>
        )}
        <Field label={t('excise.decision.note')} error={approved ? undefined : err}>
          {(p) => <textarea {...p} rows={3} value={note} onChange={(x) => (setNote(x.target.value), setErr(undefined))} className="rounded-lg border border-input-border bg-surface px-3 py-2 text-sm text-ink" />}
        </Field>
        <div className="flex justify-end gap-2">
          <Button type="button" size="sm" variant="secondary" onClick={onClose}>
            {t('common:cancel')}
          </Button>
          <Button type="submit" size="sm" aria-disabled={decide.isPending || undefined}>
            {t('excise.decision.save')}
          </Button>
        </div>
      </form>
    </Dialog>
  );
}

/** The two conditions the accountant confirms by hand (mileage records, signed specification). */
function ConfirmForm({ e }: { e: ExciseRefund }) {
  const { t } = useTranslation();
  const toast = useToast();
  const errText = useErrorText();
  const confirm = useConfirmExcise();
  const initial = Object.fromEntries(MANUAL.map((k) => [k, !!e.checks.find((c) => c.code === k)?.ok])) as Record<(typeof MANUAL)[number], boolean>;
  const [v, setV] = useState(initial);
  const changed = MANUAL.some((k) => v[k] !== initial[k]);
  return (
    <form
      className="flex flex-col gap-2 rounded-lg bg-surface-2 px-3 py-2.5"
      onSubmit={(ev) => {
        ev.preventDefault();
        confirm.mutate({ e, ...v }, { onSuccess: () => toast(t('excise.toast.confirmed'), 'success'), onError: (x) => toast(errText(x), 'error') });
      }}
    >
      <span className="text-[13px] font-medium">{t('excise.confirmTitle')}</span>
      {MANUAL.map((k) => (
        <label key={k} className="flex items-start gap-2 text-[13px]">
          <input type="checkbox" className="mt-0.5" checked={v[k]} onChange={(x) => setV((cur) => ({ ...cur, [k]: x.target.checked }))} />
          {t(`excise.confirm.${k}`)}
        </label>
      ))}
      <Button type="submit" size="sm" variant="secondary" aria-disabled={!changed || confirm.isPending || undefined}>
        {t('excise.confirmSave')}
      </Button>
    </form>
  );
}
