import { errorProps, isApiError, newIdempotencyKey, useAllocatePayment, useInvoice, useRecordPayment, type Invoice } from '@tms/api-client';
import { Button, ConflictBanner, ErrorState, Field, FlowBar, Input, useToast } from '@tms/ui';
import { useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link, useParams } from 'react-router';
import { Breadcrumbs } from '../components/PageHeader';
import { QueryState } from '../components/QueryState';
import { useFormat } from '../lib/useFormat';
import { parseLocaleNumber } from '../lib/forms';

function PaymentBar({ inv }: { inv: Invoice }) {
  const { t } = useTranslation();
  const f = useFormat();
  const colors = ['bg-chart-1', 'bg-chart-2', 'bg-chart-3'];
  const label = t('invoice.barAria', {
    received: f.amount(inv.received.amount, 0),
    total: f.money(inv.total, 0),
    parts: inv.payments.map((p) => `${p.kind === 'advance' ? t('invoice.advance') : p.reference} ${f.amount(p.applied.amount, 0)}`).join(', '),
  });
  return (
    <div role="img" aria-label={label} className="flex h-7 overflow-hidden rounded-md bg-surface-2 text-xs font-semibold text-chart-fg">
      {inv.payments.map((p, i) => (
        <span
          key={p.reference}
          className={`flex items-center overflow-hidden pl-2 whitespace-nowrap ${colors[i % 3]} ${i > 0 ? 'border-l-2 border-surface' : ''}`}
          style={{ flex: Number(p.applied.amount) }}
        >
          {p.kind === 'advance' ? `${t('invoice.advance')} ${f.amount(p.applied.amount, 0)}` : f.amount(p.applied.amount, 0)}
        </span>
      ))}
      {Number(inv.open.amount) > 0 && <span style={{ flex: Number(inv.open.amount) }} />}
    </div>
  );
}

function AllocateForm({ inv }: { inv: Invoice }) {
  const { t } = useTranslation();
  const f = useFormat();
  const toast = useToast();
  const allocate = useAllocatePayment(inv.number);
  const pay = inv.unallocatedPayments[0];
  const [amount, setAmount] = useState(() => (pay ? f.amount(Math.min(Number(pay.amount.amount), Number(inv.open.amount))) : ''));
  const [error, setError] = useState<string | null>(null);
  const key = useRef(newIdempotencyKey());

  if (!pay)
    return (
      <>
        <p className="m-0 text-[13px] text-muted">{t('invoice.noUnallocated')}</p>
        {Number(inv.open.amount) > 0 && <RecordPaymentForm inv={inv} />}
      </>
    );
  const submit = () => {
    const value = parseLocaleNumber(amount, f.locale);
    if (!value || Number(value) <= 0) return setError(t('invoice.errors.amountRequired'));
    if (Number(value) > Number(pay.amount.amount)) return setError(t('invoice.errors.exceedsPayment', { amount: f.money(pay.amount) }));
    setError(null);
    allocate.mutate(
      { paymentId: pay.id, invoiceNumber: inv.number, amount: value, idempotencyKey: key.current },
      {
        onSuccess: (next) => {
          key.current = newIdempotencyKey();
          toast(next.orderClosed ? t('invoice.closedToast', { order: next.orderNumber }) : t('invoice.appliedToast'));
        },
      },
    );
  };
  return (
    <form
      className="flex flex-col gap-2.5"
      onSubmit={(e) => {
        e.preventDefault();
        submit();
      }}
      noValidate
    >
      <Field label={t('invoice.payment')}>{(p) => <Input {...p} readOnly value={`${pay.id} · ${f.money(pay.amount)} · ${pay.client}`} />}</Field>
      <Field label={t('invoice.toInvoice')}>{(p) => <Input {...p} readOnly value={`${inv.number} · ${t('invoice.openShort', { amount: f.amount(inv.open.amount) })}`} />}</Field>
      <Field label={t('invoice.amount')} error={error ?? undefined}>
        {(p) => <Input {...p} inputMode="decimal" value={amount} onChange={(e) => setAmount(e.target.value)} />}
      </Field>
      <p className="m-0 text-xs text-muted">{t('invoice.sameCurrency')}</p>
      {allocate.isError &&
        (isApiError(allocate.error) && allocate.error.isConflict ? (
          <ConflictBanner requestId={allocate.error.requestId}>{t('invoice.alreadyAllocated')}</ConflictBanner>
        ) : (
          <ErrorState {...errorProps(allocate.error)} />
        ))}
      <Button type="submit" size="xl" aria-disabled={allocate.isPending}>
        {allocate.isPending ? t('invoice.applying') : t('invoice.apply')}
      </Button>
    </form>
  );
}

function InvoiceView({ inv }: { inv: Invoice }) {
  const { t } = useTranslation();
  const f = useFormat();
  return (
    <>
      <title>{`${inv.number} · TMS`}</title>
      <Breadcrumbs items={[{ label: t('nav.finance'), to: '/finance' }, { label: t('invoiceDraft.crumbInvoices'), to: '/finance' }, { label: inv.number }]} />
      {inv.orderClosed ? (
        <div role="status" className="flex flex-wrap items-center justify-between gap-3 rounded-xl border border-primary-border bg-primary-soft px-5 py-4">
          <div className="flex flex-col gap-1">
            <span className="font-display text-[22px] font-semibold text-ink">✓ {t('invoice.orderClosed', { order: inv.orderNumber })}</span>
            <span className="text-primary-ink">{t('invoice.orderClosedBody', { amount: f.money(inv.open) })}</span>
          </div>
          <Button asChild variant="secondary" size="xl">
            <Link to="/">{t('invoice.backToOverview')}</Link>
          </Button>
        </div>
      ) : (
        <div className="flex flex-wrap items-end justify-between gap-3">
          <div>
            <h1 className="m-0 font-display text-[28px] font-semibold">{t('invoice.title', { number: inv.number })}</h1>
            <p className="mt-1 mb-0 text-muted">{t('invoice.openSubtitle', { client: inv.client, order: inv.orderNumber, amount: f.money(inv.open) })}</p>
          </div>
        </div>
      )}
      {inv.orderClosed && (
        <FlowBar
          segments={[
            { key: 'plan', state: 'done', label: t('order.flow.plan.confirmed') },
            { key: 'execution', state: 'done', label: t('invoice.flow.delivered', { date: f.date(inv.issuedAt) }) },
            { key: 'documents', state: 'done', label: t('order.flow.documentsLabel', { accepted: 2, required: 2 }) },
            { key: 'billing', state: 'done', label: f.money(inv.total) },
          ]}
        />
      )}
      <div className="flex flex-wrap items-start gap-5">
        <section aria-labelledby="inv-title" className="flex min-w-0 flex-[2_1_560px] flex-col gap-3.5 rounded-xl border border-border bg-surface px-5 py-[18px]">
          <div className="flex flex-wrap items-baseline justify-between gap-2">
            <h2 id="inv-title" className="m-0 text-base font-semibold">
              {t('invoice.heading', { number: inv.number, amount: f.money(inv.total) })}
            </h2>
            <span className="text-[13px] text-muted">
              {t('invoice.meta', { issued: f.date(inv.issuedAt) })}
              {inv.pdfReady ? ` · ${t('invoice.pdfReady')}` : ''}
              {inv.sentAt ? ` · ${t('invoice.sent', { date: f.date(inv.sentAt) })}` : ''}
            </span>
          </div>
          <div className="flex flex-wrap items-center gap-2 text-[13px]">
            <span className="text-muted">{t('invoice.downloadPdf')}:</span>
            {(['sr', 'en'] as const).map((lang) => (
              <Button key={lang} asChild variant="secondary" size="md">
                <a href={`/api/invoices/${inv.id ?? inv.number}/pdf?language=${lang}`} target="_blank" rel="noreferrer" data-testid={`pdf-${lang}`}>
                  PDF · {t(`invoice.pdfLanguage.${lang}`)}
                </a>
              </Button>
            ))}
            {inv.taxBreakdown?.map((x) => (
              <span key={x.taxRateCode} className="text-muted">
                · {t(`tax.kind.${x.kind}`, { percent: f.number(x.percent) })}: {f.money(x.tax)}
              </span>
            ))}
          </div>
          <PaymentBar inv={inv} />
          <table className="w-full border-collapse text-sm">
            <thead>
              <tr className="text-left text-xs text-muted">
                <th scope="col" className="py-2 font-medium">{t('invoice.cols.payment')}</th>
                <th scope="col" className="font-medium">{t('invoice.cols.date')}</th>
                <th scope="col" className="text-right font-medium">{t('invoice.cols.applied')}</th>
                <th scope="col" className="text-right font-medium">{t('invoice.cols.remaining')}</th>
              </tr>
            </thead>
            <tbody>
              {inv.payments.map((p, i) => (
                <tr key={p.reference} className="border-t border-border-subtle">
                  <td className="py-2.5">{(p.kind === 'advance' ? t('invoice.advanceFrom', { number: p.reference }) : t('invoice.paymentRef', { number: p.reference }))}</td>
                  <td>{f.date(p.date)}</td>
                  <td className="tabular text-right">{f.amount(p.applied.amount)}</td>
                  <td className={`tabular text-right ${i === inv.payments.length - 1 ? 'font-bold' : ''}`}>
                    {i === inv.payments.length - 1 ? f.money(p.remaining) : f.amount(p.remaining.amount)}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
          <p className="m-0 text-xs text-muted">{t('invoice.summary', { received: f.money(inv.received), credit: f.money(inv.clientCredit) })}</p>
        </section>
        <aside aria-labelledby="alloc-title" className="flex min-w-0 flex-[1_1_300px] flex-col gap-2.5 rounded-xl border border-border bg-surface px-[18px] py-4">
          <h2 id="alloc-title" className="m-0 text-base font-semibold">
            {t('invoice.allocateTitle')}
          </h2>
          <AllocateForm key={`${inv.unallocatedPayments[0]?.id ?? 'none'}-${inv.open.amount}-${f.locale}`} inv={inv} />
        </aside>
      </div>
    </>
  );
}

export function InvoicePage() {
  const { number = '' } = useParams();
  return <QueryState query={useInvoice(number)}>{(inv) => <InvoiceView inv={inv} />}</QueryState>;
}

function RecordPaymentForm({ inv }: { inv: Invoice }) {
  const { t } = useTranslation();
  const f = useFormat();
  const toast = useToast();
  const record = useRecordPayment(inv.number);
  const [amount, setAmount] = useState(() => f.amount(inv.open.amount));
  const [date, setDate] = useState(() => new Date().toISOString().slice(0, 10));
  const [reference, setReference] = useState('');
  const [error, setError] = useState<string | null>(null);
  return (
    <form
      className="flex flex-col gap-2.5 border-t border-border-subtle pt-3"
      noValidate
      onSubmit={(e) => {
        e.preventDefault();
        const value = parseLocaleNumber(amount, f.locale);
        if (!value || Number(value) <= 0) return setError(t('invoice.errors.amountRequired'));
        setError(null);
        record.mutate({ amount: value, receivedOn: date, reference }, { onSuccess: () => toast(t('invoice.paymentRecorded')) });
      }}
    >
      <h3 className="m-0 text-sm font-semibold">{t('invoice.recordPayment')}</h3>
      <Field label={`${t('invoice.amount')} (${inv.total.currency})`} error={error ?? undefined}>
        {(p) => <Input {...p} inputMode="decimal" value={amount} onChange={(e) => setAmount(e.target.value)} />}
      </Field>
      <Field label={t('invoice.receivedOn')}>{(p) => <Input {...p} type="date" value={date} onChange={(e) => setDate(e.target.value)} />}</Field>
      <Field label={t('invoice.reference')}>{(p) => <Input {...p} value={reference} onChange={(e) => setReference(e.target.value)} />}</Field>
      {record.isError && <ErrorState {...errorProps(record.error)} />}
      <Button type="submit" variant="secondary" size="xl" aria-disabled={record.isPending}>
        {t('invoice.recordPayment')}
      </Button>
    </form>
  );
}
