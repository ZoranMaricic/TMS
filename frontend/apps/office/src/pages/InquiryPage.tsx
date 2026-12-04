import { errorProps, newIdempotencyKey, useCreateOrderFromQuote, useInquiry, useNewQuoteVersion, useQuoteVersionAction, type Inquiry, type QuoteVersion } from '@tms/api-client';
import { Button, Card, CardTitle, ErrorState, Field, Input, Textarea, useToast } from '@tms/ui';
import { Tabs } from 'radix-ui';
import { useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate, useParams } from 'react-router';
import { PageHeader } from '../components/PageHeader';
import { QueryState } from '../components/QueryState';
import { useFormat } from '../lib/useFormat';
import { useLineLabel } from '../lib/useLineLabel';

function QuoteVersionPanel({ inquiry, v }: { inquiry: Inquiry; v: QuoteVersion }) {
  const { t } = useTranslation();
  const f = useFormat();
  const lineLabel = useLineLabel();
  const toast = useToast();
  const newVersion = useNewQuoteVersion(inquiry.number);
  const versionAction = useQuoteVersionAction(inquiry.number);
  const latest = Math.max(...inquiry.quote.versions.map((x) => x.version));
  const hasDraft = inquiry.quote.versions.some((x) => x.status === 'draft');

  return (
    <div className="flex flex-col gap-3.5">
      <div
        role="status"
        className={
          v.status === 'accepted'
            ? 'rounded-[10px] border border-primary-border bg-primary-soft px-3 py-2.5 text-[13px] text-primary-ink'
            : 'rounded-[10px] border border-border bg-surface-2 px-3 py-2.5 text-[13px] text-ink'
        }
      >
        {v.status === 'accepted' ? (
          <>
            <strong>{t('inquiry.acceptedLocked', { version: v.version, date: f.date(v.decidedAt!) })}</strong>{' '}
            {t('inquiry.acceptedHint', { next: latest + 1, version: v.version })}
          </>
        ) : v.status === 'rejected' ? (
          t('inquiry.rejectedInfo', { version: v.version, date: f.date(v.decidedAt!) })
        ) : (
          t('inquiry.draftInfo', { version: v.version })
        )}
      </div>
      <table className="w-full border-collapse text-sm">
        <caption className="sr-only">{t('inquiry.linesCaption', { version: v.version })}</caption>
        <thead>
          <tr className="text-left text-xs text-muted">
            <th scope="col" className="py-2 font-medium">
              {t('inquiry.service')}
            </th>
            <th scope="col" className="font-medium">
              {t('inquiry.quantity')}
            </th>
            <th scope="col" className="text-right font-medium">
              {t('inquiry.price')}
            </th>
          </tr>
        </thead>
        <tbody>
          {v.lines.map((l, i) => (
            <tr key={i} className="border-t border-border-subtle">
              <td className="py-2.5">{lineLabel(l)}</td>
              <td>{t(`units.${l.quantity.unit}`, { count: Number(l.quantity.value) })}</td>
              <td className="tabular text-right">{f.money(l.price)}</td>
            </tr>
          ))}
          <tr className="border-t-2 border-ink font-bold">
            <td className="py-2.5">{t('inquiry.totalNet')}</td>
            <td />
            <td className="tabular text-right">{f.money(v.total)}</td>
          </tr>
        </tbody>
      </table>
      <dl className="m-0 grid grid-cols-3 gap-3 text-[13px]">
        <div>
          <dt className="text-muted">{t('inquiry.currency')}</dt>
          <dd className="m-0 font-semibold">{v.total.currency}</dd>
        </div>
        <div>
          <dt className="text-muted">{t('inquiry.validUntil')}</dt>
          <dd className="m-0 font-semibold">{f.longDate(v.validUntil).replace(/ \d{4}\.?$/, '')}</dd>
        </div>
        <div>
          <dt className="text-muted">{t('inquiry.advance')}</dt>
          <dd className="m-0 font-semibold">{v.advance ? t(`inquiry.advanceDue.${v.advance.due}`, { percent: v.advance.percent }) : t('inquiry.noAdvance')}</dd>
        </div>
      </dl>
      <p className="m-0 text-xs text-muted">{t('inquiry.taxNote')}</p>
      {newVersion.isError && <ErrorState {...errorProps(newVersion.error)} />}
      {versionAction.isError && <ErrorState {...errorProps(versionAction.error)} />}
      <div className="flex flex-wrap gap-2 border-t border-border-subtle pt-3.5">
        <Button
          variant="secondary"
          size="xl"
          aria-disabled={hasDraft || newVersion.isPending}
          aria-describedby={hasDraft ? 'new-version-reason' : undefined}
          onClick={() =>
            newVersion.mutate(v.version, {
              onSuccess: () => toast(t('inquiry.versionCreated', { version: latest + 1 })),
            })
          }
        >
          {newVersion.isPending ? t('inquiry.creatingVersion') : t('inquiry.makeVersion', { version: latest + 1 })}
        </Button>
        {v.status === 'draft' && (
          <Button size="xl" aria-disabled={versionAction.isPending} onClick={() => versionAction.mutate({ version: v.version, action: 'send' }, { onSuccess: () => toast(t('inquiry.sent', { version: v.version })) })}>
            {t('inquiry.sendVersion')}
          </Button>
        )}
        {v.status === 'sent' && (
          <Button size="xl" aria-disabled={versionAction.isPending} onClick={() => versionAction.mutate({ version: v.version, action: 'accept' }, { onSuccess: () => toast(t('inquiry.accepted', { version: v.version })) })}>
            {t('inquiry.acceptVersion')}
          </Button>
        )}
        <Button asChild variant="secondary" size="xl">
          <a href={`/api/sales/quotes/${inquiry.quote.number}/versions/${v.version}/pdf`} download={`${inquiry.quote.number}-v${v.version}.pdf`}>
            {t('inquiry.downloadPdf')}
          </a>
        </Button>
        {hasDraft && (
          <span id="new-version-reason" className="self-center text-xs text-muted">
            {t('inquiry.draftExists')}
          </span>
        )}
      </div>
    </div>
  );
}

function InquiryView({ inquiry }: { inquiry: Inquiry }) {
  const { t } = useTranslation();
  const f = useFormat();
  const navigate = useNavigate();
  const create = useCreateOrderFromQuote();
  const accepted = inquiry.quote.versions.find((v) => v.status === 'accepted');
  const [tab, setTab] = useState(String(accepted?.version ?? inquiry.quote.versions.at(-1)!.version));
  const keyRef = useRef<string | null>(null);

  const createOrder = () => {
    if (inquiry.createdOrder) return navigate(`/orders/${inquiry.createdOrder}`);
    if (!accepted) return;
    keyRef.current ??= newIdempotencyKey();
    create.mutate(
      { quote: inquiry.quote.number, version: accepted.version, idempotencyKey: keyRef.current },
      { onSuccess: ({ number }) => navigate(`/sales/orders/${number}/draft`) },
    );
  };

  return (
    <>
      <title>{`${t('inquiry.title', { number: inquiry.number, client: inquiry.client.name })} · TMS`}</title>
      <PageHeader
        crumbs={[{ label: t('nav.groups.sales') }, { label: t('nav.inquiries'), to: '/sales' }, { label: inquiry.number }]}
        title={t('inquiry.title', { number: inquiry.number, client: inquiry.client.name })}
        subtitle={t('inquiry.subtitle', {
          date: f.date(inquiry.receivedAt),
          person: inquiry.salesperson,
          route: `${inquiry.origin} → ${inquiry.destination}`,
        })}
        actions={
          <div className="flex flex-col items-end gap-0.5">
            <Button
              size="xl"
              onClick={createOrder}
              aria-disabled={(!accepted && !inquiry.createdOrder) || create.isPending}
              aria-describedby={!accepted ? 'create-order-reason' : undefined}
            >
              {inquiry.createdOrder ? t('inquiry.openOrder', { number: inquiry.createdOrder }) : create.isPending ? t('inquiry.creatingOrder') : t('inquiry.createOrder', { version: accepted?.version ?? '' })}
            </Button>
            {!accepted && (
              <span id="create-order-reason" className="text-xs text-warn-ink">
                {t('inquiry.noAccepted')}
              </span>
            )}
          </div>
        }
      />
      {create.isError && <ErrorState {...errorProps(create.error)} />}
      <div className="flex flex-wrap items-start gap-5">
        <Card aria-labelledby="inq-title" className="flex flex-[1_1_360px] flex-col gap-3.5">
          <CardTitle id="inq-title">{t('inquiry.whatClientWants')}</CardTitle>
          <Field label={t('inquiry.client')}>{(p) => <Input {...p} defaultValue={inquiry.client.name} />}</Field>
          <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
            <Field label={t('inquiry.loading')}>{(p) => <Input {...p} defaultValue={inquiry.origin} />}</Field>
            <Field label={t('inquiry.unloading')}>{(p) => <Input {...p} defaultValue={inquiry.destination} />}</Field>
            <Field label={t('inquiry.cargo')}>{(p) => <Input {...p} defaultValue={t('units.pallet', { count: inquiry.pallets })} />}</Field>
            <Field label={t('inquiry.weight')}>{(p) => <Input {...p} inputMode="decimal" defaultValue={inquiry.weightKg ? f.number(inquiry.weightKg) : ''} />}</Field>
            <Field label={t('inquiry.loadingWindow')}>
              {(p) => <Input {...p} defaultValue={`${f.date(inquiry.loadingWindow.from)} ${f.timeRange(inquiry.loadingWindow.from, inquiry.loadingWindow.to)}`} />}
            </Field>
            <Field label={t('inquiry.unloadingBy')}>{(p) => <Input {...p} defaultValue={f.dateTime(inquiry.unloadingBy)} />}</Field>
          </div>
          <details className="text-[13px]">
            <summary className="cursor-pointer font-semibold text-link">{t('inquiry.special')}</summary>
            <p className="mt-2 mb-0 text-muted">{inquiry.specialRequirements.length ? inquiry.specialRequirements.join(', ') : t('inquiry.noneSpecified')}</p>
          </details>
          <Field label={t('inquiry.clientNote')}>{(p) => <Textarea {...p} rows={3} defaultValue={inquiry.clientNote} />}</Field>
        </Card>

        <Card aria-labelledby="quote-title" className="flex flex-[1.4_1_480px] flex-col gap-3.5">
          <Tabs.Root value={tab} onValueChange={setTab} className="flex flex-col gap-3.5">
            <div className="flex flex-wrap items-center justify-between gap-2">
              <CardTitle id="quote-title">{t('inquiry.quote', { number: inquiry.quote.number })}</CardTitle>
              <Tabs.List aria-label={t('inquiry.versions')} className="flex gap-1 rounded-lg bg-surface-2 p-[3px]">
                {inquiry.quote.versions.map((v) => (
                  <Tabs.Trigger
                    key={v.version}
                    value={String(v.version)}
                    className="h-8 rounded-md border-0 bg-transparent px-3 font-[inherit] text-[13px] text-muted data-[state=active]:bg-surface data-[state=active]:font-semibold data-[state=active]:text-ink data-[state=active]:shadow-[0_1px_2px_rgba(0,0,0,.08)]"
                  >
                    v{v.version} · {t(`inquiry.status.${v.status}`)}
                  </Tabs.Trigger>
                ))}
              </Tabs.List>
            </div>
            {inquiry.quote.versions.map((v) => (
              <Tabs.Content key={v.version} value={String(v.version)} className="outline-none">
                <QuoteVersionPanel inquiry={inquiry} v={v} />
              </Tabs.Content>
            ))}
          </Tabs.Root>
        </Card>
      </div>
    </>
  );
}

export function InquiryPage() {
  const { number = '' } = useParams();
  const query = useInquiry(number);
  return <QueryState query={query}>{(inquiry) => <InquiryView inquiry={inquiry} />}</QueryState>;
}
