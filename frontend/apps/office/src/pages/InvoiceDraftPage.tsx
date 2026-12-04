import { errorProps, isApiError, newIdempotencyKey, useIssueInvoice, useInvoiceDraft, useTaxRates, type InvoiceDraft } from '@tms/api-client';
import { Badge, Button, ErrorState, NotFound, useToast } from '@tms/ui';
import { useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link, Navigate, useNavigate, useParams } from 'react-router';
import { PageHeader } from '../components/PageHeader';
import { QueryState } from '../components/QueryState';
import { useFormat } from '../lib/useFormat';
import { useLineLabel } from '../lib/useLineLabel';
import { useMessage } from '../lib/useMessage';

function DraftView({ d, taxRateCode, onTaxRate }: { d: InvoiceDraft; taxRateCode: string; onTaxRate: (c: string) => void }) {
  const { t } = useTranslation();
  const f = useFormat();
  const toast = useToast();
  const navigate = useNavigate();
  const lineLabel = useLineLabel();
  const msg = useMessage();
  const issue = useIssueInvoice();
  const key = useRef(newIdempotencyKey());
  const [confirmOpen, setConfirmOpen] = useState(true);
  const allOk = d.prerequisites.every((p) => p.ok);
  const rates = useTaxRates();
  const step = issue.isSuccess ? 1 : 0;

  const onIssue = () =>
    issue.mutate(
      { orderNumber: d.orderNumber, idempotencyKey: key.current, taxRateCode: taxRateCode || undefined },
      {
        onSuccess: (inv) => {
          toast(t('invoiceDraft.issued', { number: inv.number }));
          navigate(`/finance/invoices/${inv.number}`);
        },
      },
    );

  return (
    <>
      <title>{`${t('invoiceDraft.title')} · TMS`}</title>
      <PageHeader
        crumbs={[{ label: t('nav.groups.finance') }, { label: t('invoiceDraft.crumbInvoices'), to: '/finance' }, { label: t('invoiceDraft.crumb', { order: d.orderNumber }) }]}
        title={t('invoiceDraft.title')}
        badge={<Badge>{t('invoiceDraft.numberOnIssue')}</Badge>}
        subtitle={t('invoiceDraft.subtitle', { client: d.client.name, order: d.orderNumber, currency: d.currency })}
      />
      <div className="flex flex-wrap items-start gap-5">
        <section aria-label={t('invoiceDraft.preview')} className="flex min-w-0 flex-[2_1_600px] flex-col gap-4 rounded-xl border border-border bg-surface px-7 py-6">
          <div className="flex flex-wrap justify-between gap-4 text-[13px]">
            <div>
              <div className="text-muted">{t('invoiceDraft.issuer')}</div>
              <div className="font-semibold">{d.issuer.name}</div>
              <div>
                {d.issuer.address}, {d.issuer.taxId}
              </div>
            </div>
            <div>
              <div className="text-muted">{t('invoiceDraft.buyer')}</div>
              <div className="font-semibold">{d.client.name}</div>
              <div>
                {d.client.address}, {d.client.taxId}
              </div>
            </div>
            <div>
              <div className="text-muted">{t('invoiceDraft.supplyDate')}</div>
              <div className="font-semibold">{f.longDate(d.supplyDate)}</div>
            </div>
          </div>
          <table className="w-full border-collapse text-sm">
            <thead>
              <tr className="text-left text-xs text-muted">
                <th scope="col" className="py-2 font-medium">{t('invoiceDraft.cols.item')}</th>
                <th scope="col" className="font-medium">{t('invoiceDraft.cols.order')}</th>
                <th scope="col" className="text-right font-medium">{t('invoiceDraft.cols.net')}</th>
              </tr>
            </thead>
            <tbody>
              {d.lines.map((l, i) => (
                <tr key={i} className="border-t border-border-subtle">
                  <td className="py-2.5">{l.message ? msg(l.message, 'line') : lineLabel(l)}</td>
                  <td>{l.orderNumber}</td>
                  <td className="tabular text-right">{f.amount(l.net.amount)}</td>
                </tr>
              ))}
              <tr className="border-t border-border-subtle">
                <td className="py-2.5">{t('invoiceDraft.netTotal')}</td>
                <td />
                <td className="tabular text-right">{f.money(d.netTotal)}</td>
              </tr>
              {d.taxBreakdown.map((x) => (
                <tr key={x.taxRateCode} className="border-t border-border-subtle" data-testid="tax-line">
                  <td className="py-2.5">
                    {t(`tax.kind.${x.kind}`, { percent: f.number(x.percent) })}
                    {x.legalBasisCode && <div className="text-xs text-muted">{t(`tax.basis.${x.legalBasisCode}`, { defaultValue: t('tax.basisCode', { code: x.legalBasisCode }) })}</div>}
                  </td>
                  <td className="text-muted">{t('invoiceDraft.taxBase', { amount: f.amount(x.net.amount) })}</td>
                  <td className="tabular text-right">{f.amount(x.tax.amount)}</td>
                </tr>
              ))}
              <tr className="border-t-2 border-ink font-bold">
                <td className="py-2.5">{t('invoiceDraft.total')}</td>
                <td />
                <td className="tabular text-right">{f.money(d.total)}</td>
              </tr>
              {d.advances.map((a) => (
                <tr key={a.invoiceNumber} className="border-t border-border-subtle">
                  <td className="py-2.5">{t('invoiceDraft.advanceApplied', { number: a.invoiceNumber, date: f.date(a.paidAt) })}</td>
                  <td />
                  <td className="tabular text-right">−{f.amount(a.amount.amount)}</td>
                </tr>
              ))}
              <tr className="border-t-2 border-ink text-base font-bold">
                <td className="py-3">{t('invoiceDraft.amountDue')}</td>
                <td />
                <td className="tabular text-right">{f.money(d.amountDue)}</td>
              </tr>
            </tbody>
          </table>
          <p className="m-0 text-xs text-muted">{t('invoiceDraft.advanceOnce', { amount: f.money(d.advances[0]?.amount ?? d.amountDue) })}</p>
        </section>
        <aside className="flex min-w-0 flex-[1_1_300px] flex-col gap-3.5">
          <div className="flex flex-col gap-2 rounded-xl border border-border bg-surface px-[18px] py-4">
            <h2 className="m-0 text-base font-semibold">{t('invoiceDraft.prerequisites')}</h2>
            <ul className="m-0 flex list-none flex-col gap-1.5 p-0 text-sm">
              {d.prerequisites.map((p) => (
                <li key={p.code} className={p.ok ? '' : 'font-semibold text-warn-ink'}>
                  <span aria-hidden="true">{p.ok ? '✓ ' : '! '}</span>
                  <span className="sr-only">{p.ok ? t('draft.itemOk') : t('draft.itemMissing')}: </span>
                  {msg({ code: `${p.code}.${p.ok ? 'ok' : 'failed'}`, params: p.params }, 'precondition')}
                </li>
              ))}
            </ul>
          </div>
          <div className="flex flex-col gap-1.5 rounded-xl border border-border bg-surface px-[18px] py-3">
            <label htmlFor="tax-rate" className="text-[13px] font-medium">
              {t('invoiceDraft.taxRate')}
            </label>
            <select id="tax-rate" value={taxRateCode} onChange={(e) => onTaxRate(e.target.value)} className="box-border h-10 w-full rounded-lg border border-input bg-surface px-2.5 font-[inherit] text-sm text-ink">
              <option value="">{t('invoiceDraft.taxAuto')}</option>
              {(rates.data ?? [])
                .filter((r) => r.isActive)
                .map((r) => (
                  <option key={r.code} value={r.code}>
                    {t(`tax.kind.${r.kind}`, { percent: f.number(r.percent) })} · {r.code}
                  </option>
                ))}
            </select>
          </div>
          {confirmOpen ? (
            <div role="group" aria-labelledby="confirm-title" className="flex flex-col gap-2.5 rounded-xl border-2 border-primary bg-surface px-[18px] py-4 shadow-pop">
              <h2 id="confirm-title" className="m-0 text-base font-semibold">
                {t('invoiceDraft.confirmTitle', { amount: f.money(d.total) })}
              </h2>
              <p className="m-0 text-[13px] leading-normal">
                {t('invoiceDraft.confirmBodyBefore')} <strong>{d.nextNumber}</strong>. {t('invoiceDraft.confirmBodyAfter')}
              </p>
              {issue.isError && <ErrorState {...errorProps(issue.error)} onRetry={onIssue} />}
              <div className="flex flex-wrap gap-2">
                <Button size="xl" onClick={onIssue} aria-disabled={!allOk || d.canIssue === false || issue.isPending}>
                  {issue.isPending ? t('invoiceDraft.issuing') : t('invoiceDraft.issue')}
                </Button>
                <Button size="xl" variant="secondary" onClick={() => setConfirmOpen(false)}>
                  {t('common:cancel')}
                </Button>
              </div>
            </div>
          ) : (
            <Button size="xl" onClick={() => setConfirmOpen(true)}>
              {t('invoiceDraft.reviewAndIssue')}
            </Button>
          )}
          <ol className="m-0 grid list-none grid-cols-3 gap-2 rounded-xl border border-border bg-surface px-[18px] py-3.5 text-center text-xs" aria-label={t('invoiceDraft.pipeline')}>
            {(['issued', 'pdf', 'sent'] as const).map((k, i) => (
              <li key={k}>
                <div className="font-semibold">{t(`invoiceDraft.steps.${k}`)}</div>
                <div className="text-muted">{i < step ? `✓ ${t('invoiceDraft.done')}` : issue.isPending && i === 0 ? t('invoiceDraft.inProgress') : t('invoiceDraft.waiting')}</div>
              </li>
            ))}
          </ol>
        </aside>
      </div>
    </>
  );
}

export function InvoiceDraftPage() {
  const { order = '' } = useParams();
  const [taxRateCode, setTaxRateCode] = useState('');
  const query = useInvoiceDraft(order, taxRateCode || undefined);
  if (query.isError && isApiError(query.error) && query.error.problem.code === 'already_invoiced')
    return <Navigate to={`/finance/invoices/${String(query.error.problem.invoiceNumber)}`} replace />;
  if (query.isError && isApiError(query.error) && query.error.isNotFound) return <NotFound action={<Link to="/finance">←</Link>} />;
  return <QueryState query={query}>{(d) => <DraftView d={d} taxRateCode={taxRateCode} onTaxRate={setTaxRateCode} />}</QueryState>;
}
