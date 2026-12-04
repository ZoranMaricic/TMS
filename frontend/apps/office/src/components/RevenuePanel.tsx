import { errorProps, useComputeRevenue, useRevenueAllocations, useSetRevenue, type RevenueAllocation, type RevenueRule } from '@tms/api-client';
import { Button, Card, CardTitle, ErrorState, Field, Input, Skeleton, useToast } from '@tms/ui';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { parseLocaleNumber } from '../lib/forms';
import { useFormat } from '../lib/useFormat';

const RULES: RevenueRule[] = ['equalPerTrip', 'proportionalToCost', 'palletKm'];
const selectClass = 'box-border h-10 w-full rounded-lg border border-input bg-surface px-2.5 font-[inherit] text-sm text-ink';

/** Revenue allocation per trip: computed by a rule (preview, then apply) or edited manually. */
export function RevenuePanel({ order, currency }: { order: string; currency: string }) {
  const { t } = useTranslation();
  const f = useFormat();
  const toast = useToast();
  const current = useRevenueAllocations(order);
  const compute = useComputeRevenue(order);
  const save = useSetRevenue(order);
  const [rule, setRule] = useState<RevenueRule>('equalPerTrip');
  const [direct, setDirect] = useState('');
  const [preview, setPreview] = useState<RevenueAllocation[] | null>(null);
  const [manual, setManual] = useState<Record<string, string> | null>(null);
  const rowKey = (r: RevenueAllocation) => r.tripId ?? 'direct';
  const directValue = () => (direct ? parseLocaleNumber(direct, f.locale) : null);

  return (
    <Card aria-labelledby="revenue-title" className="flex flex-col gap-3">
      <CardTitle id="revenue-title">{t('revenue.title')}</CardTitle>
      {current.isPending ? (
        <Skeleton className="h-20" />
      ) : current.isError ? (
        <ErrorState {...errorProps(current.error)} onRetry={() => void current.refetch()} />
      ) : (
        <table className="w-full border-collapse text-[13px]">
          <thead>
            <tr className="text-left text-xs text-muted">
              <th scope="col" className="py-1.5 font-medium">{t('revenue.cols.trip')}</th>
              <th scope="col" className="text-right font-medium">{t('revenue.cols.current')}</th>
              {preview && <th scope="col" className="text-right font-medium">{t('revenue.cols.preview')}</th>}
            </tr>
          </thead>
          <tbody>
            {current.data.map((r) => (
              <tr key={rowKey(r)} className="border-t border-border-subtle">
                <td className="py-1.5">{r.tripNumber ?? t('revenue.direct')}</td>
                <td className="text-right">
                  {manual ? (
                    <Input
                      aria-label={t('revenue.amountFor', { trip: r.tripNumber ?? t('revenue.direct') })}
                      inputMode="decimal"
                      className="ml-auto h-8 w-32 text-right"
                      value={manual[rowKey(r)] ?? ''}
                      onChange={(e) => setManual({ ...manual, [rowKey(r)]: e.target.value })}
                    />
                  ) : (
                    <span className="tabular">{f.money(r.amount)}</span>
                  )}
                </td>
                {preview && <td className="tabular text-right font-semibold">{f.money(preview.find((p) => rowKey(p) === rowKey(r))?.amount ?? { amount: '0', currency })}</td>}
              </tr>
            ))}
            {preview
              ?.filter((p) => !current.data.some((r) => rowKey(r) === rowKey(p)))
              .map((p) => (
                <tr key={rowKey(p)} className="border-t border-border-subtle">
                  <td className="py-1.5">{p.tripNumber ?? t('revenue.direct')}</td>
                  <td />
                  <td className="tabular text-right font-semibold">{f.money(p.amount)}</td>
                </tr>
              ))}
          </tbody>
        </table>
      )}
      <div className="grid grid-cols-1 items-end gap-3 md:grid-cols-[1fr_160px_auto_auto]">
        <Field label={t('revenue.rule')}>
          {(p) => (
            <select {...p} value={rule} onChange={(e) => setRule(e.target.value as RevenueRule)} className={selectClass}>
              {RULES.map((r) => (
                <option key={r} value={r}>
                  {t(`revenue.rules.${r}`)}
                </option>
              ))}
            </select>
          )}
        </Field>
        <Field label={`${t('revenue.directAmount')} (${currency})`}>{(p) => <Input {...p} inputMode="decimal" value={direct} onChange={(e) => setDirect(e.target.value)} />}</Field>
        <Button variant="secondary" aria-disabled={compute.isPending} onClick={() => compute.mutate({ rule, directAmount: directValue(), apply: false }, { onSuccess: setPreview })}>
          {t('revenue.preview')}
        </Button>
        <Button
          aria-disabled={compute.isPending}
          onClick={() =>
            compute.mutate(
              { rule, directAmount: directValue(), apply: true },
              {
                onSuccess: () => {
                  setPreview(null);
                  toast(t('revenue.applied'));
                },
              },
            )
          }
        >
          {t('revenue.apply')}
        </Button>
      </div>
      <p className="m-0 text-xs text-muted">{t(`revenue.ruleHint.${rule}`)}</p>
      <div className="flex flex-wrap gap-2">
        {manual ? (
          <>
            <Button
              size="md"
              aria-disabled={save.isPending}
              onClick={() =>
                save.mutate(
                  (current.data ?? []).map((r) => ({ tripId: r.tripId, amount: parseLocaleNumber(manual[rowKey(r)] ?? '0', f.locale) ?? '0' })),
                  {
                    onSuccess: () => {
                      setManual(null);
                      toast(t('revenue.saved'));
                    },
                  },
                )
              }
            >
              {t('revenue.saveManual')}
            </Button>
            <Button size="md" variant="secondary" onClick={() => setManual(null)}>
              {t('common:cancel')}
            </Button>
          </>
        ) : (
          <Button size="md" variant="soft" onClick={() => setManual(Object.fromEntries((current.data ?? []).map((r) => [rowKey(r), f.amount(r.amount.amount)])))}>
            {t('revenue.editManual')}
          </Button>
        )}
      </div>
      {(compute.isError || save.isError) && <ErrorState {...errorProps(compute.error ?? save.error)} />}
    </Card>
  );
}
