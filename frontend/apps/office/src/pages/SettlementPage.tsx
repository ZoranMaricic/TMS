import { errorProps, isApiError, useCloseSettlement, useRecordCost, useLinkIncomingInvoice, useSettlement, type AmountSource, type Settlement } from '@tms/api-client';
import { AmountWithSource, Badge, Button, Card, CardTitle, ConflictBanner, ErrorState, Field, Input, SourceBadge, useToast } from '@tms/ui';
import { useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link, useParams } from 'react-router';
import { PageHeader } from '../components/PageHeader';
import { QueryState } from '../components/QueryState';
import { useFormat } from '../lib/useFormat';
import { parseLocaleNumber } from '../lib/forms';

function SettlementView({ s }: { s: Settlement }) {
  const { t } = useTranslation();
  const f = useFormat();
  const toast = useToast();
  const close = useCloseSettlement(s.tripNumber);
  const closed = s.status === 'closed';

  return (
    <>
      <title>{`${t('settlement.title', { trip: s.tripNumber })} · TMS`}</title>
      <PageHeader
        crumbs={[{ label: t('nav.groups.finance') }, { label: t('settlement.crumb'), to: '/finance' }, { label: s.tripNumber }]}
        title={t('settlement.title', { trip: s.tripNumber })}
        badge={<Badge>{t(`settlement.status.${s.status}`, { version: s.version })}</Badge>}
        subtitle={t('settlement.subtitle', { route: s.route.join(' → '), carrier: t(`settlementCarrier.${s.carrierType}`, { name: s.carrier }), order: s.orderNumber, date: f.date(s.completedAt) })}
        actions={
          <div className="flex flex-col items-end gap-0.5">
            <Button
              size="xl"
              aria-disabled={closed || close.isPending}
              aria-describedby="close-hint"
              onClick={() => close.mutate(s.version, { onSuccess: () => toast(t('settlement.closedToast', { trip: s.tripNumber })) })}
            >
              {closed ? `✓ ${t('settlement.closedButton')}` : close.isPending ? t('settlement.closing') : t('settlement.close')}
            </Button>
            <span id="close-hint" className="text-xs text-muted">
              {t('settlement.closeHint')}
            </span>
          </div>
        }
      />
      {close.isError &&
        (isApiError(close.error) && close.error.isConflict ? (
          <ConflictBanner requestId={close.error.requestId} />
        ) : (
          <ErrorState {...errorProps(close.error)} />
        ))}
      <div className="grid grid-cols-1 gap-3 md:grid-cols-3">
        <div className="rounded-xl border border-border bg-surface p-4">
          <div className="text-[13px] text-muted">{t('settlement.allocatedSales')}</div>
          <AmountWithSource money={s.allocatedSales.money} parts={s.allocatedSales.parts} valueClassName="font-display text-[26px] font-semibold" />
          <div className="text-xs text-muted">
            {t('settlement.orderShare', { total: f.amount(s.allocatedSales.orderTotal.amount, 0), parts: s.allocatedSales.parts.map((p) => f.amount(p, 0)).join(' + ') })}
          </div>
        </div>
        <div className="rounded-xl border border-border bg-surface p-4">
          <div className="text-[13px] text-muted">{t('settlement.costBasis')}</div>
          <div className="tabular font-display text-[26px] font-semibold">{f.money(s.costBasis.money)}</div>
          <div className={s.costBasis.incomingInvoicePending ? 'text-xs text-warn-ink' : 'text-xs text-muted'}>
            {s.costBasis.sources.map((src) => t(`common:amountSource.${src}`).toLowerCase()).join(' + ')}
            {s.costBasis.incomingInvoicePending ? ` · ${t('settlement.invoicePending')}` : ''}
          </div>
        </div>
        <div className="rounded-xl border border-border bg-surface p-4">
          <div className="text-[13px] text-muted">{t('settlement.contribution')}</div>
          <div className="tabular font-display text-[26px] font-semibold">{f.money(s.contribution)}</div>
          <div className="text-xs text-muted">{t('settlement.notNetProfit')}</div>
        </div>
      </div>
      <div className="flex flex-wrap items-start gap-5">
        <Card className="flex flex-[2_1_560px] flex-col gap-3">
          <CardTitle>{t('settlement.costsTitle')}</CardTitle>
          <table className="w-full border-collapse text-sm">
            <thead>
              <tr className="text-left text-xs text-muted">
                <th scope="col" className="py-2 font-medium">{t('settlement.cols.cost')}</th>
                <th scope="col" className="font-medium">{t('settlement.cols.basis')}</th>
                <th scope="col" className="text-right font-medium">{t('settlement.cols.amount')}</th>
                <th scope="col" className="text-right font-medium">{t('settlement.cols.onTrip')}</th>
              </tr>
            </thead>
            <tbody>
              {s.costs.map((c) => (
                <tr key={c.id} className={`border-t border-border-subtle ${c.allocated ? '' : 'text-muted'}`}>
                  <td className="py-2.5">{c.description}</td>
                  <td>
                    <SourceBadge source={c.source} />
                  </td>
                  <td className="tabular text-right">{f.amount(c.amount.amount)}</td>
                  <td className="tabular text-right font-semibold">{c.allocated ? f.amount(c.allocated.amount) : '—'}</td>
                </tr>
              ))}
              <tr className="border-t-2 border-ink font-bold">
                <td className="py-2.5">{t('settlement.totalOnTrip')}</td>
                <td />
                <td />
                <td className="tabular text-right">{f.money(s.totalAllocated)}</td>
              </tr>
            </tbody>
          </table>
          <p className="m-0 text-xs text-muted">{t('settlement.unallocated', { amount: f.money(s.unallocated) })}</p>
          {!closed && <AddCostForm trip={s.tripNumber} currency={s.allocatedSales.money.currency} />}
        </Card>
        <IncomingInvoicePanel s={s} />
      </div>
    </>
  );
}

export function SettlementPage() {
  const { trip = '' } = useParams();
  return <QueryState query={useSettlement(trip)}>{(s) => <SettlementView s={s} />}</QueryState>;
}

function AddCostForm({ trip, currency }: { trip: string; currency: string }) {
  const { t } = useTranslation();
  const f = useFormat();
  const toast = useToast();
  const record = useRecordCost(trip);
  const [description, setDescription] = useState('');
  const [amount, setAmount] = useState('');
  const [basis, setBasis] = useState<AmountSource>('contracted');
  const [error, setError] = useState<string | null>(null);
  return (
    <details className="text-[13px]">
      <summary className="cursor-pointer font-semibold text-link">{t('settlement.addCost')}</summary>
      <form
        className="mt-3 grid grid-cols-1 gap-3 md:grid-cols-[2fr_1fr_1fr_auto] md:items-end"
        noValidate
        onSubmit={(e) => {
          e.preventDefault();
          const value = parseLocaleNumber(amount, f.locale);
          if (!description.trim()) return setError(t('settlement.costErrors.description'));
          if (!value || Number(value) <= 0) return setError(t('settlement.costErrors.amount'));
          setError(null);
          record.mutate(
            { description: description.trim(), amount: value, basis },
            {
              onSuccess: () => {
                toast(t('settlement.costAdded'));
                setDescription('');
                setAmount('');
              },
            },
          );
        }}
      >
        <Field label={t('settlement.cols.cost')}>{(p) => <Input {...p} value={description} onChange={(e) => setDescription(e.target.value)} />}</Field>
        <Field label={`${t('settlement.cols.amount')} (${currency})`}>{(p) => <Input {...p} inputMode="decimal" value={amount} onChange={(e) => setAmount(e.target.value)} />}</Field>
        <Field label={t('settlement.cols.basis')}>
          {(p) => (
            <select {...p} value={basis} onChange={(e) => setBasis(e.target.value as AmountSource)} className="box-border h-10 w-full rounded-lg border border-input bg-surface px-2.5 font-[inherit] text-sm text-ink">
              {(['estimate', 'contracted', 'actual'] as const).map((b) => (
                <option key={b} value={b}>
                  {t(`common:amountSource.${b}`)}
                </option>
              ))}
            </select>
          )}
        </Field>
        <Button type="submit" aria-disabled={record.isPending}>
          {t('settlement.saveCost')}
        </Button>
        {error && <p role="alert" className="m-0 text-warn-ink md:col-span-4">{error}</p>}
        {record.isError && <ErrorState className="md:col-span-4" {...errorProps(record.error)} />}
      </form>
    </details>
  );
}

function IncomingInvoicePanel({ s }: { s: Settlement }) {
  const { t } = useTranslation();
  const f = useFormat();
  const toast = useToast();
  const link = useLinkIncomingInvoice(s.tripNumber);
  const fileRef = useRef<HTMLInputElement>(null);
  const [dragOver, setDragOver] = useState(false);
  const [file, setFile] = useState<File | null>(null);
  const [number, setNumber] = useState(s.incomingInvoice?.invoiceNumber ?? '');
  const [amount, setAmount] = useState(s.incomingInvoice?.amount ? f.amount(s.incomingInvoice.amount) : '');
  const [currency, setCurrency] = useState(s.costBasis.money.currency);
  // only costs allocated to this trip can be settled by the carrier's invoice
  const tripCosts = s.costs.filter((c) => c.allocated);
  const [costId, setCostId] = useState(() => (tripCosts.find((c) => c.source !== 'actual') ?? tripCosts[0])?.id ?? '');
  const [reason, setReason] = useState('');
  const cost = s.costs.find((c) => c.id === costId);
  const parsedAmount = amount ? parseLocaleNumber(amount, f.locale) : null;
  const differs = !!cost && !!parsedAmount && Number(parsedAmount) !== Number(cost.amount.amount);
  const linked = s.incomingInvoice?.invoiceNumber && s.incomingInvoice.amount;

  const submit = () => {
    const value = amount ? parseLocaleNumber(amount, f.locale) : null;
    if (!file && !number && !value && !s.incomingInvoice) return;
    link.mutate(
      { file: file ?? undefined, invoiceNumber: number || undefined, amount: value ?? undefined, currency, costId: costId || undefined, reason: differs ? reason.trim() : undefined },
      {
        onSuccess: (next) => {
          setFile(null);
          toast(next.incomingInvoice?.invoiceNumber && next.incomingInvoice.amount ? t('settlement.invoiceLinked', { amount: f.money(next.costBasis.money) }) : t('settlement.invoiceStored'));
        },
      },
    );
  };

  return (
    <aside aria-labelledby="incoming-title" className="flex min-w-0 flex-[1_1_300px] flex-col gap-2.5 rounded-xl border border-border bg-surface px-[18px] py-4">
      <h2 id="incoming-title" className="m-0 text-base font-semibold">
        {t('settlement.incomingTitle')}
      </h2>
      {linked ? (
        <div role="status" className="rounded-[10px] border border-primary-border bg-primary-soft px-3 py-2.5 text-[13px] text-primary-ink">
          ✓ {t('settlement.incomingLinkedFull', { number: s.incomingInvoice!.invoiceNumber, amount: f.money({ amount: s.incomingInvoice!.amount!, currency }) })}
        </div>
      ) : (
        <>
          <div
            onDragOver={(e) => {
              e.preventDefault();
              setDragOver(true);
            }}
            onDragLeave={() => setDragOver(false)}
            onDrop={(e) => {
              e.preventDefault();
              setDragOver(false);
              setFile(e.dataTransfer.files[0] ?? null);
            }}
            className={`rounded-[10px] border-2 border-dashed p-4 text-center text-[13px] text-muted ${dragOver ? 'border-primary bg-primary-soft' : 'border-border-strong'}`}
          >
            {file ? (
              <span className="text-ink">{t('settlement.fileChosen', { file: file.name })}</span>
            ) : s.incomingInvoice ? (
              <span className="text-ink">{t('settlement.fileStored', { file: s.incomingInvoice.fileName })}</span>
            ) : (
              <>
                {t('settlement.dropPdf')}{' '}
                <Button variant="ghost" className="font-semibold" onClick={() => fileRef.current?.click()}>
                  {t('settlement.pickFile')}
                </Button>
              </>
            )}
            <input ref={fileRef} type="file" accept="application/pdf,image/*" className="sr-only" tabIndex={-1} aria-hidden="true" data-testid="incoming-file" onChange={(e) => setFile(e.target.files?.[0] ?? null)} />
          </div>
          <form
            className="grid grid-cols-[1fr_1fr_90px] items-end gap-2"
            noValidate
            onSubmit={(e) => {
              e.preventDefault();
              submit();
            }}
          >
            <Field label={t('settlement.forCost')} className="col-span-3">
              {(p) => (
                <select {...p} value={costId} onChange={(e) => setCostId(e.target.value)} className="box-border h-10 w-full rounded-lg border border-input bg-surface px-2 font-[inherit] text-sm text-ink">
                  {tripCosts.map((c) => (
                    <option key={c.id} value={c.id}>
                      {c.description} · {f.money(c.amount)} · {t(`common:amountSource.${c.source}`)}
                    </option>
                  ))}
                </select>
              )}
            </Field>
            <Field label={t('settlement.invoiceNumber')}>{(p) => <Input {...p} value={number} onChange={(e) => setNumber(e.target.value)} />}</Field>
            <Field label={t('settlement.invoiceAmount')}>{(p) => <Input {...p} inputMode="decimal" value={amount} onChange={(e) => setAmount(e.target.value)} />}</Field>
            <Field label={t('draft.fields.currency')}>
              {(p) => (
                <select {...p} value={currency} onChange={(e) => setCurrency(e.target.value)} className="box-border h-10 w-full rounded-lg border border-input bg-surface px-2 font-[inherit] text-sm text-ink">
                  {['EUR', 'RSD', 'USD'].map((c) => (
                    <option key={c}>{c}</option>
                  ))}
                </select>
              )}
            </Field>
            {differs && (
              <Field label={t('settlement.differenceReason')} hint={t('settlement.differenceHint', { cost: f.money(cost!.amount) })} className="col-span-3">
                {(p) => <Input {...p} value={reason} onChange={(e) => setReason(e.target.value)} />}
              </Field>
            )}
            <Button type="submit" className="col-span-3" aria-disabled={link.isPending || (differs && !reason.trim())}>
              {link.isPending ? t('settlement.uploading') : t('settlement.linkInvoice')}
            </Button>
          </form>
          <p className="m-0 text-xs text-muted">{t('settlement.linkLater')}</p>
        </>
      )}
      {link.isError && <ErrorState {...errorProps(link.error)} />}
      <p className="m-0 text-[13px]">{t('settlement.linkExplain', { amount: f.money(s.costBasis.money) })}</p>
      <div className="rounded-[10px] border border-warn-border bg-warn-soft px-3 py-2.5 text-[13px] text-warn-ink-strong">{t('settlement.mismatch')}</div>
      {s.readyForInvoicing && (
        <Link to={`/finance/invoices/draft/${s.orderNumber}`} className="text-[13px] font-semibold">
          {t('settlement.readyForInvoice')} →
        </Link>
      )}
    </aside>
  );
}
