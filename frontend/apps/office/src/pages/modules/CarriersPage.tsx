import {
  useCarrier,
  useCarrierAction,
  useCarrierKpis,
  useCarriers,
  useInviteCarrier,
  useMe,
  useOfferDecision,
  useOfferTrip,
  useRequestCarrierDocuments,
  useUpdateCarrier,
  useTripList,
  workToday,
  type Carrier,
  type CarrierDetail,
  type CarrierDocState,
  type CarrierLane,
  type CarrierStatus,
} from '@tms/api-client';
import { Button, Dialog, Drawer, Field, Input, PageSkeleton, Pill, useToast, type PillTone } from '@tms/ui';
import { useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link, useSearchParams } from 'react-router';
import { Chips, KeyValues, KpiStrip, ModuleHeader, Note, QueryGate, SectionTitle } from '../../components/module/ModuleKit';
import { card, daysUntil, table, td, th, useCodeName, useCountry, useErrorText, useNoteText } from '../../lib/moduleKit';
import { useFormat } from '../../lib/useFormat';

type Filter = 'all' | CarrierStatus;
const statusTone: Record<CarrierStatus, PillTone> = { active: 'success', pending: 'warn', blocked: 'danger' };
const norm = (s: string) => s.toLowerCase().replace(/đ/g, 'dj').normalize('NFD').replace(/[̀-ͯ]/g, '');

/** Document validity relative to today: expired, expiring within 30 days, valid, or not delivered. */
function docState(iso: string | null, today: string): CarrierDocState {
  if (!iso) return 'missing';
  const d = daysUntil(iso, today);
  return d < 0 ? 'expired' : d <= 30 ? 'expiring' : 'valid';
}
const docTone: Record<CarrierDocState, PillTone> = { missing: 'warn', expired: 'danger', expiring: 'warn', valid: 'success' };
const COUNTRIES = ['RS', 'BA', 'ME', 'MK', 'HR', 'SI', 'HU', 'RO', 'BG', 'AT', 'DE', 'IT', 'GR'];

function useLane() {
  const { t } = useTranslation();
  const country = useCountry();
  const f = useFormat();
  return {
    name: (l: CarrierLane) => (l.from === l.to ? t('partners.domestic', { country: country(l.from) }) : `${country(l.from)} → ${country(l.to)}`),
    price: (l: CarrierLane) => (l.priceMin && l.priceMax ? `${f.money(l.priceMin, 0)} – ${f.money(l.priceMax, 0)}` : '—'),
  };
}

export function CarriersPage() {
  const { t } = useTranslation();
  const query = useCarriers();
  const me = useMe();
  const canWrite = !!me.data?.permissions.includes('partners.manage');
  const [params, setParams] = useSearchParams();
  const filter = (params.get('status') as Filter | null) ?? 'all';
  const openId = params.get('carrier');
  const [search, setSearch] = useState('');
  const [inviteOpen, setInviteOpen] = useState(false);
  const set = (k: string, v: string | null) =>
    setParams((p) => {
      const n = new URLSearchParams(p);
      if (v) n.set(k, v);
      else n.delete(k);
      return n;
    });

  return (
    <div className="flex flex-col gap-5">
      <title>{`${t('partners.title')} · TMS`}</title>
      <ModuleHeader
        title={t('partners.title')}
        subtitle={t('partners.subtitle')}
        actions={
          canWrite && (
            <Button size="sm" onClick={() => setInviteOpen(true)}>
              {t('partners.invite')}
            </Button>
          )
        }
      />
      <QueryGate query={query}>
        {(all) => (
          <CarrierList
            all={all}
            filter={filter}
            search={search}
            onSearch={setSearch}
            onFilter={(k) => set('status', k === 'all' ? null : k)}
            openId={openId}
            onOpen={(id) => set('carrier', id)}
            canWrite={canWrite}
          />
        )}
      </QueryGate>
      <InviteDialog open={inviteOpen} onOpenChange={setInviteOpen} onCreated={(id) => set('carrier', id)} />
    </div>
  );
}

function CarrierList({
  all,
  filter,
  search,
  onSearch,
  onFilter,
  openId,
  onOpen,
  canWrite,
}: {
  all: Carrier[];
  filter: Filter;
  search: string;
  onSearch: (s: string) => void;
  onFilter: (f: Filter) => void;
  openId: string | null;
  onOpen: (id: string | null) => void;
  canWrite: boolean;
}) {
  const { t } = useTranslation();
  const country = useCountry();
  const f = useFormat();
  const lane = useLane();
  const kpis = useCarrierKpis();
  const today = workToday();
  const counts = { all: all.length, active: 0, pending: 0, blocked: 0 };
  for (const c of all) counts[c.status]++;
  const q = norm(search.trim());
  const rows = all.filter((c) => (filter === 'all' || c.status === filter) && (!q || norm([c.name, c.city, c.contactName, ...c.lanes.map(lane.name)].join(' ')).includes(q)));
  const rated = all.filter((c) => c.trips90d > 0 && c.onTimePercent !== null && c.status !== 'blocked');
  const tripsRated = rated.reduce((a, c) => a + c.trips90d, 0);
  const avg = tripsRated ? Math.round(rated.reduce((a, c) => a + (c.onTimePercent ?? 0) * c.trips90d, 0) / tripsRated) : null;
  const expiring = kpis.data?.cmrExpiring30d ?? all.filter((c) => c.status !== 'blocked' && c.cmrExpiringSoon).length;
  const onTime = kpis.data ? kpis.data.avgOnTimePercent : avg;
  const open = all.find((c) => c.id === openId) ?? null;

  return (
    <>
      <KpiStrip
        label={t('partners.kpiLabel')}
        items={[
          { label: t('partners.kpi.active'), value: String(kpis.data?.active ?? counts.active), sub: t('partners.kpi.activeSub', { count: all.length }) },
          { label: t('partners.kpi.pending'), value: String(kpis.data?.pending ?? counts.pending), sub: t('partners.kpi.pendingSub') },
          { label: t('partners.kpi.cmrExpiring'), value: String(expiring), sub: t('partners.kpi.cmrExpiringSub'), tone: expiring ? 'warn' : undefined },
          { label: t('partners.kpi.onTime'), value: onTime === null ? '—' : `${onTime} %`, sub: t('partners.kpi.onTimeSub') },
          { label: t('partners.kpi.trips'), value: String(all.reduce((a, c) => a + c.trips90d, 0)), sub: t('partners.kpi.tripsSub') },
        ]}
      />
      <div className="flex flex-wrap items-center gap-3">
        <Chips
          label={t('partners.filterLabel')}
          value={filter}
          onChange={onFilter}
          items={(['all', 'active', 'pending', 'blocked'] as const).map((k) => ({ key: k, label: t(`partners.filters.${k}`), count: counts[k] }))}
        />
        <span className="flex-1" />
        <label htmlFor="carrier-q" className="sr-only">
          {t('partners.searchLabel')}
        </label>
        <Input id="carrier-q" type="search" value={search} onChange={(e) => onSearch(e.target.value)} placeholder={t('partners.searchPlaceholder')} className="w-[min(320px,100%)]" />
      </div>
      <div className={`${card} overflow-x-auto`}>
        <table className={table}>
          <caption className="sr-only">{t('partners.title')}</caption>
          <thead>
            <tr>
              {(['partner', 'country', 'fleet', 'lane', 'onTime', 'trips', 'cmr', 'status'] as const).map((c) => (
                <th key={c} scope="col" className={`${th} ${c === 'onTime' || c === 'trips' ? 'text-right' : ''}`}>
                  {t(`partners.cols.${c}`)}
                </th>
              ))}
            </tr>
          </thead>
          <tbody>
            {rows.map((c) => {
              const cmr = docState(c.cmrInsuranceValidTo, today);
              const onTimeTone = c.onTimePercent === null ? 'text-muted' : c.onTimePercent >= 92 ? 'text-success-ink' : c.onTimePercent >= 85 ? 'text-warn-ink' : 'text-danger-ink';
              return (
                <tr key={c.id} className="hover:bg-surface-sunken" data-testid="carrier-row">
                  <td className={td}>
                    <button type="button" className="border-0 bg-transparent p-0 text-left font-semibold text-link hover:underline" onClick={() => onOpen(c.id)}>
                      {c.name}
                    </button>
                    <div className="text-[12.5px] text-muted">
                      {c.city} · {c.contactName}
                    </div>
                  </td>
                  <td className={td}>{country(c.country)}</td>
                  <td className={td}>{c.fleet}</td>
                  <td className={td}>
                    {c.lanes[0] ? lane.name(c.lanes[0]) : '—'}
                    {c.lanes.length > 1 && <div className="text-[12.5px] text-muted">{t('partners.moreLanes', { count: c.lanes.length - 1 })}</div>}
                  </td>
                  <td className={`${td} tabular text-right font-semibold ${onTimeTone}`}>{c.onTimePercent === null ? '—' : `${c.onTimePercent} %`}</td>
                  <td className={`${td} tabular text-right`}>{c.trips90d}</td>
                  <td className={td}>
                    <span className={cmr === 'expired' ? 'font-semibold text-danger-ink' : cmr === 'expiring' ? 'font-semibold text-warn-ink' : ''}>{c.cmrInsuranceValidTo ? f.date(`${c.cmrInsuranceValidTo}T12:00:00Z`) : '—'}</span>
                    {(cmr === 'expired' || cmr === 'expiring') && <div className="text-[12.5px] text-muted">{t(`partners.doc.${cmr}`)}</div>}
                  </td>
                  <td className={td}>
                    <Pill tone={statusTone[c.status]}>{t(`partners.status.${c.status}`)}</Pill>
                  </td>
                </tr>
              );
            })}
          </tbody>
        </table>
        {rows.length === 0 && (
          <p role="status" className="m-0 px-5 py-8 text-center text-muted">
            {t('partners.empty')}
          </p>
        )}
      </div>
      {openId && <CarrierDrawer id={openId} fallback={open} onClose={() => onOpen(null)} canWrite={canWrite} />}
    </>
  );
}

function CarrierDrawer({ id, fallback, onClose, canWrite }: { id: string; fallback: Carrier | null; onClose: () => void; canWrite: boolean }) {
  const { t } = useTranslation();
  const country = useCountry();
  const f = useFormat();
  const lane = useLane();
  const note = useNoteText();
  const docName = useCodeName('documentTypes');
  const errText = useErrorText();
  const toast = useToast();
  const detail = useCarrier(id);
  const action = useCarrierAction();
  const [dialog, setDialog] = useState<null | 'docs' | 'offer' | 'block' | 'send-to-check' | 'edit'>(null);
  const [declining, setDeclining] = useState<CarrierDetail['offers'][number] | null>(null);
  const decide = useOfferDecision();
  const c: Carrier | CarrierDetail | null = detail.data ?? fallback;
  const d = detail.data;
  const title = c?.name ?? id;
  const approve = () =>
    c &&
    action.mutate(
      { id: c.id, action: 'approve' },
      { onSuccess: () => toast(t('partners.toast.approve', { name: c.name }), 'success'), onError: (e) => toast(errText(e), 'error') },
    );
  const ratingValue = (code: string, v: number) => (code === 'trips90' ? String(v) : `${v} %`);

  return (
    <Drawer
      open
      onOpenChange={(o) => !o && onClose()}
      title={title}
      testId="carrier-drawer"
      header={
        <div className="flex flex-col gap-1">
          <div className="flex flex-wrap items-center gap-2">
            <h2 className="m-0 text-lg font-semibold">{title}</h2>
            {c && <Pill tone={statusTone[c.status]}>{t(`partners.status.${c.status}`)}</Pill>}
          </div>
          {c && <p className="m-0 text-[13px] text-muted">{c.memberSince ? t('partners.drawer.sub', { city: c.city, country: country(c.country), year: c.memberSince }) : `${c.city}, ${country(c.country)}`}</p>}
        </div>
      }
      footer={
        canWrite &&
        c && (
          <div className="flex flex-wrap items-center gap-2">
            {c.status !== 'blocked' ? (
              <Button size="sm" variant="warn" onClick={() => setDialog('block')}>
                {t('partners.actions.block')}
              </Button>
            ) : (
              <Button size="sm" variant="secondary" onClick={() => setDialog('send-to-check')}>
                {t('partners.actions.returnToCheck')}
              </Button>
            )}
            <span className="flex-1" />
            <Button size="sm" variant="secondary" onClick={() => setDialog('edit')} aria-disabled={!d || undefined}>
              {t('partners.actions.edit')}
            </Button>
            <Button size="sm" variant="secondary" onClick={() => setDialog('docs')} aria-disabled={!d || undefined}>
              {t('partners.actions.requestDocs')}
            </Button>
            {c.status === 'pending' && (
              <Button size="sm" onClick={approve} aria-disabled={action.isPending || undefined}>
                {t('partners.actions.approve')}
              </Button>
            )}
            {c.status === 'active' && (
              <Button size="sm" onClick={() => setDialog('offer')}>
                {t('partners.actions.offerTrip')}
              </Button>
            )}
          </div>
        )
      }
    >
      {!c ? (
        <PageSkeleton rows={3} />
      ) : (
        <div className="flex flex-col gap-4">
          {c.note && <Note tone={c.status === 'blocked' ? 'danger' : 'warn'}>{note(c.note)}</Note>}
          <KeyValues
            items={[
              [t('partners.drawer.contact'), c.contactName || '—'],
              [t('partners.drawer.phone'), c.phone ? <a href={`tel:${c.phone.replace(/\s/g, '')}`}>{c.phone}</a> : '—'],
              [t('partners.drawer.email'), c.email ? <a href={`mailto:${c.email}`}>{c.email}</a> : '—'],
              [t('partners.cols.fleet'), c.fleet || '—'],
            ]}
          />
          <SectionTitle>{t('partners.drawer.lanes')}</SectionTitle>
          {c.lanes.length === 0 ? (
            <p className="m-0 text-[13.5px] text-muted">{t('partners.drawer.noLanes')}</p>
          ) : (
            <ul className="m-0 flex list-none flex-col gap-1.5 p-0">
              {c.lanes.map((l) => (
                <li key={`${l.from}-${l.to}`} className="flex flex-wrap items-baseline gap-x-3 rounded-lg bg-surface-2 px-3 py-2 text-[13.5px]">
                  <span className="flex-1 font-medium">{lane.name(l)}</span>
                  <span className="text-muted">{t('partners.tripsCount', { count: l.trips90d })}</span>
                  <span className="tabular">{lane.price(l)}</span>
                </li>
              ))}
            </ul>
          )}
          {!d ? (
            <PageSkeleton rows={2} />
          ) : (
            <>
              <SectionTitle>{t('partners.drawer.rating')}</SectionTitle>
              <KeyValues items={d.rating.map((r) => [t(`partners.rating.${r.code}`, { defaultValue: r.code }), ratingValue(r.code, r.value)])} />
              <SectionTitle>{t('partners.drawer.documents')}</SectionTitle>
              <ul className="m-0 flex list-none flex-col gap-1.5 p-0">
                {d.documents.map((x) => (
                  <li key={x.id} className="flex items-center gap-3 text-[13.5px]">
                    <span className="flex-1">
                      {docName(x.typeCode)}
                      <span className="block text-[12.5px] text-muted">{x.validUntil ? t('partners.validTo', { date: f.date(`${x.validUntil}T12:00:00Z`) }) : t('partners.notDelivered')}</span>
                    </span>
                    <Pill tone={docTone[x.state]}>{t(`partners.docPill.${x.state}`)}</Pill>
                  </li>
                ))}
              </ul>
              {d.offers.length > 0 && (
                <>
                  <SectionTitle>{t('partners.drawer.offers')}</SectionTitle>
                  <ul className="m-0 flex list-none flex-col gap-1 p-0 text-[13.5px]">
                    {d.offers.map((o) => (
                      <li key={o.id} className="flex flex-col gap-1" data-testid="carrier-offer">
                        <span className="flex flex-wrap items-center gap-3">
                          <span className="id-mono flex-1">{o.tripNumber}</span>
                          <span className="tabular">{f.money(o.price, 0)}</span>
                          <Pill tone={o.state === 'accepted' ? 'success' : o.state === 'declined' ? 'muted' : 'progress'}>{t(`partners.offerState.${o.state}`)}</Pill>
                        </span>
                        {o.state === 'declined' && o.declineReason && <span className="text-[12.5px] text-muted">{o.declineReason}</span>}
                        {canWrite && o.state === 'offered' && (
                          <span className="flex justify-end gap-2">
                            <Button size="sm" variant="secondary" onClick={() => setDeclining(o)} aria-label={t('partners.offer.declineFor', { trip: o.tripNumber })}>
                              {t('partners.offer.decline')}
                            </Button>
                            <Button
                              size="sm"
                              variant="soft"
                              aria-label={t('partners.offer.acceptFor', { trip: o.tripNumber })}
                              aria-disabled={decide.isPending || undefined}
                              onClick={() =>
                                decide.mutate(
                                  { carrierId: d.id, offerId: o.id, decision: 'accept' },
                                  { onSuccess: () => toast(t('partners.toast.offerAccepted', { trip: o.tripNumber, name: d.name }), 'success'), onError: (e) => toast(errText(e), 'error') },
                                )
                              }
                            >
                              {t('partners.offer.accept')}
                            </Button>
                          </span>
                        )}
                      </li>
                    ))}
                  </ul>
                </>
              )}
              {d.lastTrips.length > 0 && (
                <>
                  <SectionTitle>{t('partners.drawer.lastTrips')}</SectionTitle>
                  <ul className="m-0 flex list-none flex-col gap-1 p-0 text-[13.5px]">
                    {d.lastTrips.map((x) => (
                      <li key={x.tripId} className="flex items-center gap-3">
                        <Link to={`/trips?trip=${x.number}`} className="id-mono flex-1">
                          {x.number}
                        </Link>
                        <span className="text-muted">{f.date(`${x.completedAt.slice(0, 10)}T12:00:00Z`)}</span>
                        <Pill tone={x.onTime ? 'success' : 'warn'}>{t(x.onTime ? 'partners.onTime' : 'partners.late')}</Pill>
                      </li>
                    ))}
                  </ul>
                </>
              )}
            </>
          )}
        </div>
      )}
      {c && (dialog === 'block' || dialog === 'send-to-check') && <ReasonDialog carrier={c} action={dialog} onClose={() => setDialog(null)} />}
      {d && dialog === 'docs' && <RequestDocsDialog carrier={d} onClose={() => setDialog(null)} />}
      {c && dialog === 'offer' && <OfferTripDialog carrier={c} onClose={() => setDialog(null)} />}
      {d && dialog === 'edit' && <EditCarrierDialog carrier={d} onClose={() => setDialog(null)} />}
      {d && declining && <DeclineOfferDialog carrier={d} offer={declining} onClose={() => setDeclining(null)} />}
    </Drawer>
  );
}

function ReasonDialog({ carrier, action, onClose }: { carrier: Carrier; action: 'block' | 'send-to-check'; onClose: () => void }) {
  const { t } = useTranslation();
  const errText = useErrorText();
  const toast = useToast();
  const run = useCarrierAction();
  const [reason, setReason] = useState('');
  const [err, setErr] = useState<string | undefined>();
  const key = action === 'block' ? 'block' : 'sendToCheck';
  return (
    <Dialog open onOpenChange={(o) => !o && onClose()} title={t(`partners.reasonDialog.${key}Title`, { name: carrier.name })} description={t(`partners.reasonDialog.${key}Hint`)}>
      <form
        noValidate
        className="mt-3 flex flex-col gap-3"
        onSubmit={(e) => {
          e.preventDefault();
          if (!reason.trim()) return setErr(t('partners.reasonDialog.required'));
          run.mutate(
            { id: carrier.id, action, reason: reason.trim() },
            {
              onSuccess: () => {
                toast(t(`partners.toast.${action}`, { name: carrier.name }), 'success');
                onClose();
              },
              onError: (x) => setErr(errText(x)),
            },
          );
        }}
      >
        <Field label={t('partners.reasonDialog.reason')} error={err}>
          {(p) => (
            <textarea
              {...p}
              rows={3}
              value={reason}
              onChange={(e) => {
                setReason(e.target.value);
                setErr(undefined);
              }}
              className="rounded-lg border border-input-border bg-surface px-3 py-2 text-sm text-ink"
            />
          )}
        </Field>
        <div className="flex justify-end gap-2">
          <Button type="button" size="sm" variant="secondary" onClick={onClose}>
            {t('common:cancel')}
          </Button>
          <Button type="submit" size="sm" variant={action === 'block' ? 'warn' : 'primary'} aria-disabled={run.isPending || undefined}>
            {t(action === 'block' ? 'partners.actions.block' : 'partners.actions.returnToCheck')}
          </Button>
        </div>
      </form>
    </Dialog>
  );
}

function RequestDocsDialog({ carrier, onClose }: { carrier: CarrierDetail; onClose: () => void }) {
  const { t } = useTranslation();
  const errText = useErrorText();
  const docName = useCodeName('documentTypes');
  const toast = useToast();
  const req = useRequestCarrierDocuments();
  const [picked, setPicked] = useState<string[]>(() => carrier.documents.filter((x) => x.state !== 'valid').map((x) => x.typeCode));
  const toggle = (k: string) => setPicked((cur) => (cur.includes(k) ? cur.filter((x) => x !== k) : [...cur, k]));
  return (
    <Dialog open onOpenChange={(o) => !o && onClose()} title={t('partners.docsDialog.title')} description={carrier.email ? t('partners.docsDialog.hint', { email: carrier.email }) : undefined}>
      <form
        className="mt-3 flex flex-col gap-3"
        onSubmit={(e) => {
          e.preventDefault();
          if (!picked.length) return;
          req.mutate(
            { id: carrier.id, typeCodes: picked },
            {
              onSuccess: () => {
                toast(t('partners.toast.docsRequested', { email: carrier.email }), 'success');
                onClose();
              },
              onError: (err) => toast(errText(err), 'error'),
            },
          );
        }}
      >
        <fieldset className="m-0 flex flex-col gap-2 border-0 p-0">
          <legend className="mb-1 text-[13px] font-medium">{t('partners.docsDialog.which')}</legend>
          {carrier.documents.map((x) => (
            <label key={x.typeCode} className="flex items-center gap-2 text-[13.5px]">
              <input type="checkbox" checked={picked.includes(x.typeCode)} onChange={() => toggle(x.typeCode)} />
              {docName(x.typeCode)}
            </label>
          ))}
        </fieldset>
        {!picked.length && <p className="m-0 text-[13px] text-warn-ink">{t('partners.docsDialog.none')}</p>}
        <div className="flex justify-end gap-2">
          <Button type="button" size="sm" variant="secondary" onClick={onClose}>
            {t('common:cancel')}
          </Button>
          <Button type="submit" size="sm" aria-disabled={!picked.length || req.isPending || undefined}>
            {t('partners.docsDialog.send')}
          </Button>
        </div>
      </form>
    </Dialog>
  );
}

/** The carrier said no (by phone or e-mail); the reason is optional and kept on the offer. */
function DeclineOfferDialog({ carrier, offer, onClose }: { carrier: CarrierDetail; offer: CarrierDetail['offers'][number]; onClose: () => void }) {
  const { t } = useTranslation();
  const errText = useErrorText();
  const toast = useToast();
  const decide = useOfferDecision();
  const [reason, setReason] = useState('');
  const [err, setErr] = useState<string | undefined>();
  return (
    <Dialog open onOpenChange={(o) => !o && onClose()} title={t('partners.offer.declineTitle', { trip: offer.tripNumber })} description={t('partners.offer.declineHint', { name: carrier.name })}>
      <form
        noValidate
        className="mt-3 flex flex-col gap-3"
        onSubmit={(e) => {
          e.preventDefault();
          decide.mutate(
            { carrierId: carrier.id, offerId: offer.id, decision: 'decline', reason: reason.trim() },
            {
              onSuccess: () => {
                toast(t('partners.toast.offerDeclined', { trip: offer.tripNumber }), 'success');
                onClose();
              },
              onError: (x) => setErr(errText(x)),
            },
          );
        }}
      >
        <Field label={t('partners.offer.reason')} hint={t('codeLists.form.optional')} error={err}>
          {(p) => <Input {...p} value={reason} onChange={(e) => (setReason(e.target.value), setErr(undefined))} />}
        </Field>
        <div className="flex justify-end gap-2">
          <Button type="button" size="sm" variant="secondary" onClick={onClose}>
            {t('common:cancel')}
          </Button>
          <Button type="submit" size="sm" aria-disabled={decide.isPending || undefined}>
            {t('partners.offer.decline')}
          </Button>
        </div>
      </form>
    </Dialog>
  );
}

/** Contact, fleet and the two document dates the office keeps for a carrier (PUT /api/partners/{id}). */
function EditCarrierDialog({ carrier, onClose }: { carrier: CarrierDetail; onClose: () => void }) {
  const { t } = useTranslation();
  const errText = useErrorText();
  const toast = useToast();
  const save = useUpdateCarrier();
  const [v, setV] = useState({
    contactName: carrier.contactName,
    phone: carrier.phone,
    email: carrier.email,
    fleet: carrier.fleet,
    cmrValidTo: carrier.cmrInsuranceValidTo ?? '',
    cmrNote: carrier.cmrNote ?? '',
    licenceValidTo: carrier.licenseValidTo ?? '',
  });
  const [errs, setErrs] = useState<{ email?: string; cmrValidTo?: string; form?: string }>({});
  const set = (k: keyof typeof v) => (e: React.ChangeEvent<HTMLInputElement>) => {
    setV((x) => ({ ...x, [k]: e.target.value }));
    setErrs({});
  };
  const opt = (x: string) => x.trim() || null;
  return (
    <Dialog open onOpenChange={(o) => !o && onClose()} title={t('partners.editDialog.title', { name: carrier.name })}>
      <form
        noValidate
        className="mt-3 flex flex-col gap-3"
        onSubmit={(e) => {
          e.preventDefault();
          const next = {
            email: v.email.trim() && !/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(v.email.trim()) ? t('partners.inviteDialog.emailInvalid') : undefined,
            cmrValidTo: v.cmrNote.trim() && !v.cmrValidTo ? t('partners.editDialog.cmrDateRequired') : undefined,
          };
          if (next.email || next.cmrValidTo) return setErrs(next);
          save.mutate(
            {
              id: carrier.id,
              input: {
                contactName: opt(v.contactName),
                phone: opt(v.phone),
                email: opt(v.email),
                fleetDescription: opt(v.fleet),
                cmrPolicy: v.cmrValidTo ? { validUntil: v.cmrValidTo, note: opt(v.cmrNote) } : null,
                licenceValidUntil: v.licenceValidTo || null,
                version: carrier.version ?? 0,
              },
            },
            {
              onSuccess: () => {
                toast(t('partners.toast.saved', { name: carrier.name }), 'success');
                onClose();
              },
              onError: (x) => setErrs({ form: errText(x) }),
            },
          );
        }}
      >
        <Field label={t('partners.drawer.contact')}>{(p) => <Input {...p} value={v.contactName} onChange={set('contactName')} autoComplete="off" />}</Field>
        <div className="grid gap-3 sm:grid-cols-2">
          <Field label={t('partners.drawer.phone')}>{(p) => <Input {...p} type="tel" value={v.phone} onChange={set('phone')} />}</Field>
          <Field label={t('partners.drawer.email')} error={errs.email}>
            {(p) => <Input {...p} type="email" value={v.email} onChange={set('email')} />}
          </Field>
        </div>
        <Field label={t('partners.cols.fleet')}>{(p) => <Input {...p} value={v.fleet} onChange={set('fleet')} />}</Field>
        <div className="grid gap-3 sm:grid-cols-2">
          <Field label={t('partners.editDialog.cmrValidTo')} error={errs.cmrValidTo}>
            {(p) => <Input {...p} type="date" value={v.cmrValidTo} onChange={set('cmrValidTo')} />}
          </Field>
          <Field label={t('partners.editDialog.licenceValidTo')}>{(p) => <Input {...p} type="date" value={v.licenceValidTo} onChange={set('licenceValidTo')} />}</Field>
        </div>
        <Field label={t('partners.editDialog.cmrNote')} hint={t('codeLists.form.optional')}>
          {(p) => <Input {...p} value={v.cmrNote} onChange={set('cmrNote')} />}
        </Field>
        {errs.form && (
          <p role="alert" className="m-0 text-[13px] text-danger-ink">
            {errs.form}
          </p>
        )}
        <div className="flex justify-end gap-2">
          <Button type="button" size="sm" variant="secondary" onClick={onClose}>
            {t('common:cancel')}
          </Button>
          <Button type="submit" size="sm" aria-disabled={save.isPending || undefined}>
            {t('partners.editDialog.save')}
          </Button>
        </div>
      </form>
    </Dialog>
  );
}

function OfferTripDialog({ carrier, onClose }: { carrier: Carrier; onClose: () => void }) {
  const { t } = useTranslation();
  const errText = useErrorText();
  const toast = useToast();
  const offer = useOfferTrip();
  const trips = useTripList({});
  const candidates = useMemo(() => (trips.data?.items ?? []).filter((x) => x.carrierType === 'subcontracted' && !x.subcontractor && x.executionState !== 'completed'), [trips.data]);
  const [tripId, setTripId] = useState('');
  const [price, setPrice] = useState('');
  const [errs, setErrs] = useState<{ trip?: string; price?: string; form?: string }>({});
  return (
    <Dialog open onOpenChange={(o) => !o && onClose()} title={t('partners.offerDialog.title', { name: carrier.name })} description={t('partners.offerDialog.hint')}>
      <form
        noValidate
        className="mt-3 flex flex-col gap-3"
        onSubmit={(e) => {
          e.preventDefault();
          const amount = Number(price.replace(',', '.'));
          const next = { trip: tripId ? undefined : t('partners.offerDialog.required'), price: amount > 0 ? undefined : t('partners.offerDialog.priceRequired') };
          if (next.trip || next.price) return setErrs(next);
          offer.mutate(
            { id: carrier.id, tripId, price: { amount: amount.toFixed(2), currency: 'EUR' } },
            {
              onSuccess: () => {
                toast(t('partners.toast.offered', { name: carrier.name, trip: candidates.find((x) => x.id === tripId)?.number ?? '' }), 'success');
                onClose();
              },
              onError: (x) => setErrs({ form: errText(x) }),
            },
          );
        }}
      >
        <Field label={t('partners.offerDialog.trip')} error={errs.trip}>
          {(p) => (
            <select
              {...p}
              value={tripId}
              onChange={(e) => {
                setTripId(e.target.value);
                setErrs((x) => ({ ...x, trip: undefined, form: undefined }));
              }}
              className="h-9 rounded-lg border border-input-border bg-surface px-3 text-sm text-ink"
            >
              <option value="">{t('partners.offerDialog.choose')}</option>
              {candidates.map((x) => (
                <option key={x.id} value={x.id}>
                  {x.number} · {x.route}
                </option>
              ))}
            </select>
          )}
        </Field>
        {trips.isSuccess && candidates.length === 0 && <p className="m-0 text-[13px] text-muted">{t('partners.offerDialog.noTrips')}</p>}
        <Field label={t('partners.offerDialog.price')} error={errs.price}>
          {(p) => (
            <Input
              {...p}
              inputMode="decimal"
              value={price}
              onChange={(e) => {
                setPrice(e.target.value);
                setErrs((x) => ({ ...x, price: undefined, form: undefined }));
              }}
            />
          )}
        </Field>
        {errs.form && (
          <p role="alert" className="m-0 text-[13px] text-warn-ink">
            {errs.form}
          </p>
        )}
        <div className="flex justify-end gap-2">
          <Button type="button" size="sm" variant="secondary" onClick={onClose}>
            {t('common:cancel')}
          </Button>
          <Button type="submit" size="sm" aria-disabled={offer.isPending || undefined}>
            {t('partners.offerDialog.send')}
          </Button>
        </div>
      </form>
    </Dialog>
  );
}

function InviteDialog({ open, onOpenChange, onCreated }: { open: boolean; onOpenChange: (o: boolean) => void; onCreated: (id: string) => void }) {
  const { t } = useTranslation();
  const errText = useErrorText();
  const country = useCountry();
  const toast = useToast();
  const invite = useInviteCarrier();
  const empty = { name: '', country: 'RS', city: '', email: '' };
  const [form, setForm] = useState(empty);
  const [errs, setErrs] = useState<{ name?: string; email?: string; form?: string }>({});
  const close = () => {
    onOpenChange(false);
    setForm(empty);
    setErrs({});
  };
  const set = (k: keyof typeof form) => (e: React.ChangeEvent<HTMLInputElement | HTMLSelectElement>) => {
    setForm((x) => ({ ...x, [k]: e.target.value }));
    setErrs((x) => ({ ...x, [k]: undefined, form: undefined }));
  };
  return (
    <Dialog open={open} onOpenChange={(o) => (o ? onOpenChange(true) : close())} title={t('partners.inviteDialog.title')} description={t('partners.inviteDialog.hint')}>
      <form
        className="mt-3 flex flex-col gap-3"
        noValidate
        onSubmit={(e) => {
          e.preventDefault();
          const next = { name: form.name.trim() ? undefined : t('partners.inviteDialog.nameRequired'), email: /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(form.email.trim()) ? undefined : t('partners.inviteDialog.emailInvalid') };
          if (next.name || next.email) return setErrs(next);
          invite.mutate(
            { name: form.name.trim(), country: form.country, city: form.city.trim() || undefined, email: form.email.trim() },
            {
              onSuccess: (c) => {
                toast(t('partners.inviteDialog.sent', { email: form.email.trim() }), 'success');
                close();
                onCreated(c.id);
              },
              onError: (x) => setErrs({ form: errText(x) }),
            },
          );
        }}
      >
        <Field label={t('partners.inviteDialog.name')} error={errs.name}>
          {(p) => <Input {...p} value={form.name} onChange={set('name')} autoComplete="organization" />}
        </Field>
        <div className="grid grid-cols-2 gap-3">
          <Field label={t('partners.inviteDialog.country')}>
            {(p) => (
              <select {...p} value={form.country} onChange={set('country')} className="h-9 rounded-lg border border-input-border bg-surface px-3 text-sm text-ink">
                {COUNTRIES.map((c) => (
                  <option key={c} value={c}>
                    {country(c)}
                  </option>
                ))}
              </select>
            )}
          </Field>
          <Field label={t('partners.inviteDialog.city')} hint={t('codeLists.form.optional')}>
            {(p) => <Input {...p} value={form.city} onChange={set('city')} />}
          </Field>
        </div>
        <Field label={t('partners.inviteDialog.email')} error={errs.email}>
          {(p) => <Input {...p} type="email" autoComplete="email" value={form.email} onChange={set('email')} />}
        </Field>
        {errs.form && (
          <p role="alert" className="m-0 text-[13px] text-warn-ink">
            {errs.form}
          </p>
        )}
        <div className="flex justify-end gap-2">
          <Button type="button" size="sm" variant="secondary" onClick={close}>
            {t('common:cancel')}
          </Button>
          <Button type="submit" size="sm" aria-disabled={invite.isPending || undefined}>
            {t('partners.inviteDialog.send')}
          </Button>
        </div>
      </form>
    </Dialog>
  );
}
