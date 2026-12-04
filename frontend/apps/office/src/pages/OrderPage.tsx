import { useMe, useOrder, useUpdateLegDistance, type OrderDetail } from '@tms/api-client';
import { AmountWithSource, Badge, Button, Card, CardTitle, cn, FlowBar, InfoTip, Input, useToast, type FlowSegment } from '@tms/ui';
import { useState } from 'react';
import { Tabs } from 'radix-ui';
import { useTranslation } from 'react-i18next';
import { Link, useParams, useSearchParams } from 'react-router';
import { DocumentsPanel } from '../components/DocumentsPanel';
import { OrderProcessPanel } from '../components/OrderProcessPanel';
import { RevenuePanel } from '../components/RevenuePanel';
import { HistoryPanel } from '../components/HistoryPanel';
import { PageHeader } from '../components/PageHeader';
import { QueryState } from '../components/QueryState';
import { useFormat } from '../lib/useFormat';
import { useMessage } from '../lib/useMessage';

const TABS = ['overview', 'cargo', 'trips', 'documents'] as const;
type Tab = (typeof TABS)[number];

function useOrderFlow(order: OrderDetail): FlowSegment[] {
  const { t } = useTranslation();
  const msg = useMessage();
  const { plan, execution, documents, billing } = order.flow;
  const m = order.flowMessages;
  return [
    { key: 'plan', state: plan.state, label: msg(m.plan, 'flowmsg'), detail: t('order.flow.planShort', { trips: plan.trips, legs: plan.legs }), href: '/dispatch' },
    { key: 'execution', state: execution.state, label: msg(m.execution, 'flowmsg'), href: '?tab=cargo' },
    { key: 'documents', state: documents.state, label: msg(m.documents, 'flowmsg'), href: '?tab=documents' },
    {
      key: 'billing',
      state: billing.state,
      label: msg(m.billing, 'flowmsg'),
      href: order.settlementTrip ? `/finance/settlements/${order.settlementTrip}` : undefined,
    },
  ];
}

function RoutePanel({ order }: { order: OrderDetail }) {
  const { t } = useTranslation();
  const f = useFormat();
  const point = (i: number) => {
    const p = order.points[i]!;
    const shape =
      p.event === 'transshipment'
        ? 'rounded-[3px] border-[3px] border-status-done bg-surface'
        : p.reached
          ? 'rounded-full bg-status-done'
          : 'rounded-full border-[3px] border-status-neutral bg-surface';
    return (
      <div className="flex flex-col items-center gap-1.5 text-center">
        <span aria-hidden="true" className={cn('box-border h-3.5 w-3.5', shape)} />
        <span className="font-semibold">{p.place}</span>
        <span className="text-xs text-muted">
          {p.estimated ? t('order.route.eta', { at: f.dateTime(p.at) }) : t(`order.route.${p.event}`, { at: f.dateTime(p.at) })}
        </span>
      </div>
    );
  };
  return (
    <Card aria-labelledby="route-title" className="flex flex-col gap-4">
      <div className="flex flex-wrap items-baseline justify-between gap-2">
        <CardTitle id="route-title">{t('order.route.title')}</CardTitle>
        <span className="text-[13px] text-muted">
          {t('order.route.lot', { lot: order.cargo.lot, pallets: order.cargo.pallets, weight: order.cargo.weightKg ? f.number(order.cargo.weightKg) : '—', count: order.legs.length })}
        </span>
      </div>
      <ol
        className="m-0 grid list-none grid-cols-1 items-center gap-2.5 p-0 md:[grid-template-columns:var(--route-cols)]"
        style={{ '--route-cols': order.points.map(() => 'auto').join(' minmax(0,1fr) ') } as React.CSSProperties}
      >
        {order.points.map((_, i) => (
          <li key={`p${i}`} className="contents">
            {point(i)}
            {order.legs[i] && (
              <div className="flex flex-col gap-1.5">
                <span
                  aria-hidden="true"
                  className="h-1 rounded-sm"
                  style={{
                    background:
                      order.legs[i].status === 'done'
                        ? 'var(--status-done)'
                        : `linear-gradient(90deg, var(--status-progress) ${order.legs[i].progress * 100}%, var(--status-empty) ${order.legs[i].progress * 100}%)`,
                  }}
                />
                <div className="rounded-lg border border-border px-2.5 py-2 text-[13px]">
                  <div className="font-semibold">
                    {t('order.route.leg', { n: order.legs[i].index, trip: order.legs[i].tripNumber })}{' '}
                    {order.legs[i].status === 'done' ? <span aria-label={t('order.route.legDone')}>✓</span> : order.legs[i].status === 'inProgress' ? `· ${t('order.route.legInProgress')}` : ''}
                  </div>
                  <div className="text-muted">
                    {order.legs[i].carrier.type === 'own'
                      ? t('order.route.own', order.legs[i].carrier as { vehicle: string; driver: string })
                      : t('order.route.subcontracted', { name: (order.legs[i].carrier as { name: string }).name })}
                  </div>
                </div>
              </div>
            )}
          </li>
        ))}
      </ol>
    </Card>
  );
}

function FinancePanel({ order }: { order: OrderDetail }) {
  const { t } = useTranslation();
  const f = useFormat();
  const fin = order.finance!;
  return (
    <Card aria-labelledby="fin-title" className="flex flex-col gap-3">
      <div className="flex flex-wrap items-baseline justify-between gap-2">
        <CardTitle id="fin-title">{t('order.finance.title')}</CardTitle>
        <span className="text-xs text-muted">{t('order.finance.visibility')}</span>
      </div>
      <div className="grid grid-cols-1 gap-3 sm:grid-cols-3">
        <div className="rounded-[10px] border border-border-subtle p-3">
          <div className="text-[13px] text-muted">{t('order.finance.sales')}</div>
          <AmountWithSource money={fin.sales.money} parts={fin.sales.parts} valueClassName="font-display text-[22px] font-semibold" />
          <div className="text-xs text-muted">
            {t(`common:amountSource.${fin.sales.source}`).toLowerCase()} · {fin.sales.parts.map((p) => f.amount(p, 0)).join(' + ')}
          </div>
        </div>
        <div className="rounded-[10px] border border-border-subtle p-3">
          <div className="text-[13px] text-muted">{t('order.finance.costs')}</div>
          <AmountWithSource money={fin.costs.money} parts={fin.costs.parts.map((p) => p.amount)} valueClassName="font-display text-[22px] font-semibold" />
          <div className="text-xs text-muted">
            {fin.costs.parts.map((p) => `${f.amount(p.amount, 0)} ${t(`common:amountSource.${p.source}`).toLowerCase()}`).join(' · ')}
          </div>
        </div>
        <div className="rounded-[10px] border border-border-subtle p-3">
          <div className="flex items-center text-[13px] text-muted">
            {t('order.finance.contribution')}
            <InfoTip label={t('order.finance.whatIsContribution')} definition={t('glossary.contribution')} />
          </div>
          <div className="tabular font-display text-[22px] font-semibold">{f.money(fin.contribution.money)}</div>
          {fin.contribution.includesEstimate && (
            <div className="text-xs text-warn-ink">{t('order.finance.includesEstimate', { amount: f.money(fin.contribution.includesEstimate, 0) })}</div>
          )}
        </div>
      </div>
      <table className="w-full border-collapse text-[13px]">
        <thead>
          <tr className="text-left text-muted">
            <th scope="col" className="py-2 font-medium">
              {t('order.finance.billing')}
            </th>
            <th scope="col" className="font-medium">
              {t('order.finance.date')}
            </th>
            <th scope="col" className="text-right font-medium">
              {t('order.finance.amount')}
            </th>
            <th scope="col" className="text-right font-medium">
              {t('order.finance.open')}
            </th>
          </tr>
        </thead>
        <tbody>
          {fin.billing.map((b) => (
            <tr key={b.number} className="border-t border-border-subtle">
              <td className="py-2">{t(`order.finance.rows.${b.kind}`, { number: b.number })}</td>
              <td>{f.date(b.date)}</td>
              <td className="tabular text-right">{f.amount(b.amount.amount)}</td>
              <td className={cn('tabular text-right', b.open ? 'font-semibold' : 'text-muted')}>{b.open ? f.money(b.open) : t('order.finance.notIncreasingSales')}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </Card>
  );
}

function OrderView({ order }: { order: OrderDetail }) {
  const { t } = useTranslation();
  const me = useMe();
  const f = useFormat();
  const [params, setParams] = useSearchParams();
  const tab = (TABS as readonly string[]).includes(params.get('tab') ?? '') ? (params.get('tab') as Tab) : 'overview';
  const segments = useOrderFlow(order);
  const blocker = order.invoiceBlockers[0];

  return (
    <>
      <title>{`${order.number} · TMS`}</title>
      <PageHeader
        align="start"
        crumbs={[{ label: t('nav.groups.sales') }, { label: t('nav.orders'), to: '/orders' }, { label: order.number }]}
        title={order.number}
        badge={<Badge variant={order.status === 'closed' ? 'neutral' : 'info'}>{t(`order.status.${order.status}`)}</Badge>}
        subtitle={t('order.subtitle', {
          client: order.client.name,
          route: order.route.join(' → '),
          pallets: order.cargo.pallets,
          weight: order.cargo.weightKg ? f.number(order.cargo.weightKg) : '—',
          quote: `${order.quote.number} v${order.quote.version}`,
        })}
        actions={
          <>
            <Button variant="secondary" onClick={() => setParams({ tab: 'documents' })}>
              {t('order.addDocument')}
            </Button>
            <div className="flex flex-col items-end gap-0.5">
              {blocker ? (
                <>
                  <Button aria-disabled="true" aria-describedby="inv-reason">
                    {t('order.issueFinalInvoice')}
                  </Button>
                  <span id="inv-reason" className="text-xs text-warn-ink">
                    {t(`order.blockers.${blocker.code}`, { leg: blocker.leg })}
                  </span>
                </>
              ) : (
                <Button asChild>
                  <Link to={`/finance/invoices/draft/${order.number}`}>{t('order.issueFinalInvoice')}</Link>
                </Button>
              )}
            </div>
          </>
        }
      />
      <FlowBar
        segments={segments}
        renderLink={(seg, children, className) => (
          <Link to={seg.href!} className={className} data-state={seg.state}>
            {children}
          </Link>
        )}
      />

      <Tabs.Root value={tab} onValueChange={(v) => setParams(v === 'overview' ? {} : { tab: v }, { replace: true })} className="flex flex-col gap-[18px]">
        <Tabs.List aria-label={t('order.tabsLabel')} className="flex flex-wrap gap-1 border-b border-border">
          {TABS.map((k) => (
            <Tabs.Trigger
              key={k}
              value={k}
              className="-mb-px border-0 border-b-2 border-transparent bg-transparent px-3.5 py-2.5 font-[inherit] text-muted data-[state=active]:border-primary data-[state=active]:font-semibold data-[state=active]:text-ink"
            >
              {t(`order.tabs.${k}`, { count: k === 'trips' ? order.counts.trips : order.counts.documents })}
            </Tabs.Trigger>
          ))}
          {order.settlementTrip && (
            <Link to={`/finance/settlements/${order.settlementTrip}`} className="px-3.5 py-2.5 text-muted">
              {t('order.tabs.finance')}
            </Link>
          )}
        </Tabs.List>

        <Tabs.Content value="overview" className="outline-none">
          <div className="flex flex-wrap items-start gap-5">
            <div className="flex min-w-0 flex-[2_1_560px] flex-col gap-[18px]">
              <RoutePanel order={order} />
              {order.finance && <FinancePanel order={order} />}
              {order.finance && <RevenuePanel order={order.number} currency={order.flow.billing.total.currency} />}
              <OrderProcessPanel order={order.number} canCancel={order.status === 'active' && !!me.data?.permissions.includes('sales.write')} />
            </div>
            <HistoryPanel events={order.history} />
          </div>
        </Tabs.Content>

        <Tabs.Content value="cargo" className="outline-none">
          <Card>
            <CardTitle className="mb-3">{t('order.tabs.cargo')}</CardTitle>
            <table className="w-full border-collapse text-sm">
              <thead>
                <tr className="text-left text-xs text-muted">
                  <th scope="col" className="py-2 font-medium">{t('order.legsTable.leg')}</th>
                  <th scope="col" className="font-medium">{t('order.legsTable.trip')}</th>
                  <th scope="col" className="font-medium">{t('order.legsTable.carrier')}</th>
                  <th scope="col" className="font-medium">{t('order.legsTable.status')}</th>
                  <th scope="col" className="text-right font-medium">{t('order.legsTable.distance')}</th>
                </tr>
              </thead>
              <tbody>
                {order.legs.map((l) => (
                  <tr key={l.index} className="border-t border-border-subtle">
                    <td className="py-2.5">{l.index}</td>
                    <td>{l.tripNumber}</td>
                    <td>{l.carrier.type === 'own' ? `${l.carrier.vehicle} · ${l.carrier.driver}` : l.carrier.name}</td>
                    <td>{t(`order.legStatus.${l.status}`)}</td>
                    <td className="text-right">
                      {l.id && me.data?.permissions.includes('dispatch.write') ? (
                        <LegDistance order={order.number} legId={l.id} value={l.distanceKm ?? null} leg={l.index} />
                      ) : l.distanceKm != null ? (
                        `${f.number(l.distanceKm)} km`
                      ) : (
                        '—'
                      )}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </Card>
        </Tabs.Content>

        <Tabs.Content value="trips" className="outline-none">
          <Card className="flex flex-col gap-2">
            <CardTitle>{t('order.tabs.trips', { count: order.counts.trips })}</CardTitle>
            <ul className="m-0 flex list-none flex-col gap-2 p-0">
              {order.legs.map((l) => (
                <li key={l.tripNumber} className="flex justify-between rounded-lg border border-border px-3 py-2">
                  <Link to={l.tripNumber === 'T-0412' ? '/finance/settlements/T-0412' : `/dispatch?trip=${l.tripNumber}`} className="font-semibold">
                    {l.tripNumber}
                  </Link>
                  <span className="text-muted">{t(`order.legStatus.${l.status}`)}</span>
                </li>
              ))}
            </ul>
          </Card>
        </Tabs.Content>

        <Tabs.Content value="documents" className="outline-none">
          <DocumentsPanel order={order.number} missing={(order.flowMessages.documents.params.kinds ?? order.flowMessages.documents.params.missing ?? '').split(',').filter(Boolean)} />
        </Tabs.Content>
      </Tabs.Root>
    </>
  );
}

export function OrderPage() {
  const { number = '' } = useParams();
  const query = useOrder(number);
  return <QueryState query={query}>{(o) => <OrderView order={o} />}</QueryState>;
}

function LegDistance({ order, legId, value, leg }: { order: string; legId: string; value: number | null; leg: number }) {
  const { t } = useTranslation();
  const f = useFormat();
  const toast = useToast();
  const update = useUpdateLegDistance(order);
  const [text, setText] = useState(value != null ? String(value) : '');
  const commit = () => {
    const km = text.trim() ? Number(text.replace(',', '.')) : null;
    if (km === value || (km != null && !(km > 0))) return;
    update.mutate({ legId, distanceKm: km }, { onSuccess: () => toast(t('order.distanceSaved', { leg })) });
  };
  return (
    <span className="inline-flex items-center gap-1">
      <Input
        aria-label={t('order.distanceFor', { leg })}
        inputMode="decimal"
        className="h-8 w-24 text-right"
        value={text}
        placeholder={t('draft.unknown')}
        onChange={(e) => setText(e.target.value)}
        onBlur={commit}
        onKeyDown={(e) => e.key === 'Enter' && commit()}
      />
      <span className="text-xs text-muted">km</span>
      {update.isError && <span className="text-xs text-warn-ink">{t('common:states.errorTitle')}</span>}
      <span className="sr-only">{value != null ? f.number(value) : ''}</span>
    </span>
  );
}
