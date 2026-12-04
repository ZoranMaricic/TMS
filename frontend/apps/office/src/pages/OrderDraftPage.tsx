import { zodResolver } from '@hookform/resolvers/zod';
import { errorProps,
  isApiError,
  newIdempotencyKey,
  request,
  useHandOverOrder,
  useOrderDraft,
  useClients,
  useCreateBlankOrder,
  useSaveOrderDraft,
  type OrderDraft,
  type OrderDraftInput,
} from '@tms/api-client';
import { Badge, Button, Card, CardTitle, ConflictBanner, ErrorState, Field, Input, PageSkeleton, useNow, useToast } from '@tms/ui';
import { useQueryClient } from '@tanstack/react-query';
import { useEffect, useId, useMemo, useRef, useState } from 'react';
import { useFieldArray, useForm, useWatch, type Control } from 'react-hook-form';
import { useTranslation } from 'react-i18next';
import { useNavigate, useParams } from 'react-router';
import { z } from 'zod';
import { PageHeader } from '../components/PageHeader';
import { isoToLocalInput, localInputToIso, parseLocaleNumber } from '../lib/forms';
import { QueryState } from '../components/QueryState';
import { useFormat } from '../lib/useFormat';

const formSchema = z.object({
  clientId: z.string(),
  currency: z.string(),
  lines: z.array(z.object({ description: z.string(), amount: z.string() })),
  clientReference: z.string(),
  team: z.string(),
  description: z.string(),
  pallets: z.string(),
  weightKg: z.string(),
  ldm: z.string(),
  loadingPlace: z.string(),
  loadingFrom: z.string(),
  loadingTo: z.string(),
  unloadingPlace: z.string(),
  unloadingFrom: z.string(),
  unloadingTo: z.string(),
});
type FormValues = z.infer<typeof formSchema>;

const selectClass = 'box-border h-10 w-full rounded-lg border border-input bg-surface px-2.5 font-[inherit] text-sm text-ink';

/** What the server checks on "hand over to operations". Empty means unknown (not zero) and blocks handover. */
const handoverSchema = formSchema.superRefine((v, ctx) => {
  const req = (key: Exclude<keyof FormValues, 'lines'>, code: string) => {
    if (!v[key].trim()) ctx.addIssue({ code: 'custom', path: [key], message: code });
  };
  if (!v.clientId) ctx.addIssue({ code: 'custom', path: ['clientId'], message: 'clientRequired' });
  req('team', 'teamRequired');
  req('pallets', 'palletsRequired');
  req('weightKg', 'weightRequired');
  req('loadingPlace', 'placeRequired');
  req('unloadingPlace', 'placeRequired');
  if (!v.loadingFrom || !v.loadingTo) ctx.addIssue({ code: 'custom', path: ['loadingFrom'], message: 'loadingWindowRequired' });
  if (!v.unloadingFrom || !v.unloadingTo) ctx.addIssue({ code: 'custom', path: ['unloadingFrom'], message: 'unloadingWindowRequired' });
  if (v.unloadingFrom && v.unloadingTo && v.unloadingFrom >= v.unloadingTo)
    ctx.addIssue({ code: 'custom', path: ['unloadingFrom'], message: 'windowOrder' });
});

function toForm(d: OrderDraft, f: ReturnType<typeof useFormat>): FormValues {
  const s = d.shipments[0];
  return {
    clientId: d.client?.id ?? '',
    currency: d.currency,
    lines: d.salesLocked ? [] : d.salesLines.length ? d.salesLines.map((l) => ({ description: l.description ?? '', amount: f.amount(l.amount.amount) })) : [{ description: '', amount: '' }],
    clientReference: d.clientReference,
    team: d.team,
    description: s?.description ?? '',
    pallets: s?.pallets != null ? String(s.pallets) : '',
    weightKg: s?.weightKg ? f.number(s.weightKg) : '',
    ldm: s?.ldm ?? '',
    loadingPlace: d.loading.place,
    loadingFrom: isoToLocalInput(d.loading.window?.from),
    loadingTo: isoToLocalInput(d.loading.window?.to),
    unloadingPlace: d.unloading.place,
    unloadingFrom: isoToLocalInput(d.unloading.window?.from),
    unloadingTo: isoToLocalInput(d.unloading.window?.to),
  };
}

function toInput(v: FormValues, version: number, locale: 'sr-Latn' | 'en', salesLocked: boolean): OrderDraftInput {
  const win = (a: string, b: string) => {
    const from = localInputToIso(a);
    const to = localInputToIso(b);
    return from && to ? { from, to } : null;
  };
  return {
    version,
    clientId: v.clientId || null,
    currency: v.currency,
    salesLines: salesLocked
      ? undefined
      : v.lines.filter((l) => l.description.trim() && parseLocaleNumber(l.amount, locale)).map((l) => ({ description: l.description.trim(), amount: parseLocaleNumber(l.amount, locale)! })),
    clientReference: v.clientReference,
    team: v.team,
    shipments: [
      {
        description: v.description,
        pallets: v.pallets ? Number(v.pallets) : null,
        weightKg: parseLocaleNumber(v.weightKg, locale),
        ldm: parseLocaleNumber(v.ldm, locale),
      },
    ],
    loading: { place: v.loadingPlace, window: win(v.loadingFrom, v.loadingTo) },
    unloading: { place: v.unloadingPlace, window: win(v.unloadingFrom, v.unloadingTo) },
  };
}

function useReadiness(control: Control<FormValues>, salesLocked: boolean, locale: 'sr-Latn' | 'en') {
  const values = useWatch({ control }) as FormValues;
  return useMemo(() => {
    const r = handoverSchema.safeParse(values);
    const issues = r.success ? [] : r.error.issues;
    const has = (...keys: (keyof FormValues)[]) => issues.some((i) => keys.includes(i.path[0] as keyof FormValues));
    const items = [
      { key: 'client', ok: !has('clientId') && (salesLocked || values.lines.some((l) => l.description.trim() && Number(parseLocaleNumber(l.amount, locale)) > 0)) },
      { key: 'cargo', ok: !has('pallets', 'weightKg') },
      { key: 'places', ok: !has('loadingPlace', 'unloadingPlace') },
      { key: 'team', ok: !has('team') },
      { key: has('loadingFrom') ? 'loadingWindow' : 'unloadingWindow', ok: !has('loadingFrom', 'unloadingFrom') },
    ];
    const errors = Object.fromEntries(issues.map((i) => [i.path[0], i.message])) as Partial<Record<keyof FormValues, string>>;
    return { items, ready: issues.length === 0, done: items.filter((i) => i.ok).length, errors, values };
  }, [values, salesLocked, locale]);
}

function DraftForm({ draft }: { draft: OrderDraft }) {
  const { t } = useTranslation();
  const f = useFormat();
  const toast = useToast();
  const navigate = useNavigate();
  const qc = useQueryClient();
  const now = useNow(1000);
  const save = useSaveOrderDraft(draft.number);
  const handover = useHandOverOrder(draft.number);
  const [version, setVersion] = useState(draft.version);
  const [conflict, setConflict] = useState<{ requestId: string | null; changedBy?: string } | null>(null);
  const [compare, setCompare] = useState<OrderDraft | null>(null);
  const handoverKey = useRef<string | null>(null);

  const form = useForm<FormValues>({ resolver: zodResolver(formSchema), defaultValues: toForm(draft, f) });
  const { register, handleSubmit, control, formState } = form;
  const lines = useFieldArray({ control, name: 'lines' });
  const currency = useWatch({ control, name: 'currency' });
  const clients = useClients('');
  const readiness = useReadiness(control, draft.salesLocked, f.locale);
  const err = (k: keyof FormValues) => (readiness.errors[k] ? t(`draft.errors.${readiness.errors[k]}`) : undefined);

  const doSave = (values: FormValues, then?: (d: OrderDraft) => void) => {
    setConflict(null);
    save.mutate(toInput(values, version, f.locale, draft.salesLocked), {
      onSuccess: (d) => {
        setVersion(d.version);
        form.reset(values);
        if (then) then(d);
        else toast(t('draft.saved'));
      },
      onError: (e) => {
        if (isApiError(e) && e.isConflict) setConflict({ requestId: e.requestId, changedBy: e.problem.changedBy as string | undefined });
      },
    });
  };

  const loadAndCompare = async () => {
    const fresh = await request<OrderDraft>(`/api/orders/${draft.number}/draft`);
    qc.setQueryData(['order-draft', draft.number], fresh);
    setCompare(fresh);
  };

  const keepMineOnNew = () => {
    if (!compare) return;
    setVersion(compare.version);
    setCompare(null);
    setConflict(null);
    toast(t('draft.rebased', { version: compare.version }), 'info');
  };

  const onHandover = () => {
    if (!readiness.ready) return;
    handoverKey.current ??= newIdempotencyKey();
    doSave(readiness.values, (d) =>
      handover.mutate(
        { version: d.version, idempotencyKey: handoverKey.current! },
        {
          onSuccess: () => {
            toast(t('draft.handedOver', { number: draft.number }));
            navigate(`/orders/${draft.number}`);
          },
        },
      ),
    );
  };

  useEffect(() => {
    const onBeforeUnload = (e: BeforeUnloadEvent) => {
      if (formState.isDirty) e.preventDefault();
    };
    window.addEventListener('beforeunload', onBeforeUnload);
    return () => window.removeEventListener('beforeunload', onBeforeUnload);
  }, [formState.isDirty]);

  const showValue = (key: keyof FormValues, v: string) => {
    if (!v) return '—';
    const iso = /(From|To)$/.test(key) ? localInputToIso(v) : null;
    return iso ? f.dateTime(iso) : v;
  };
  const savedAt = save.data?.savedAt ?? draft.savedAt;
  const missing = readiness.items.find((i) => !i.ok);
  const freshDiff = compare ? diffDraft(toForm(compare, f), readiness.values) : [];

  return (
    <form onSubmit={handleSubmit((v) => doSave(v))} noValidate className="contents">
      <title>{`${t('draft.title', { number: draft.number })} · TMS`}</title>
      <PageHeader
        crumbs={[
          { label: t('nav.orders'), to: '/orders' },
          { label: `${draft.quote.number} v${draft.quote.version}`, to: '/sales/inquiries/U-0093' },
          { label: t('draft.crumb') },
        ]}
        title={t('draft.title', { number: draft.number })}
        badge={<Badge>{t('common:draft.badge')}</Badge>}
        subtitle={
          <>
            {t('draft.fromQuote', { quote: `${draft.quote.number} v${draft.quote.version}` })} ·{' '}
            {formState.isDirty ? t('draft.unsaved') : t('draft.savedAgo', { relative: f.relative(new Date(savedAt).getTime(), now) })}
          </>
        }
        actions={
          <>
            <Button type="submit" variant="secondary" size="xl" aria-disabled={save.isPending}>
              {save.isPending && !handover.isPending ? t('draft.saving') : t('draft.saveDraft')}
            </Button>
            <div className="flex flex-col items-end gap-0.5">
              <Button
                size="xl"
                onClick={onHandover}
                aria-disabled={!readiness.ready || handover.isPending}
                aria-describedby={!readiness.ready ? 'handover-hint' : undefined}
              >
                {handover.isPending ? t('draft.handingOver') : t('draft.handover')}
              </Button>
              {missing && (
                <span id="handover-hint" className="text-xs text-warn-ink">
                  {t(`draft.firstAdd.${missing.key}`)}
                </span>
              )}
            </div>
          </>
        }
      />

      {conflict && (
        <ConflictBanner
          title={t('draft.conflictTitle', { name: conflict.changedBy ?? '—' })}
          requestId={conflict.requestId}
          onReload={() => void loadAndCompare()}
        />
      )}
      {compare && (
        <section aria-labelledby="compare-title" className="rounded-xl border border-warn-border bg-surface px-5 py-4">
          <h2 id="compare-title" className="m-0 mb-2 text-base font-semibold">
            {t('draft.compareTitle', { version: compare.version })}
          </h2>
          {freshDiff.length === 0 ? (
            <p className="m-0 text-[13px] text-muted">{t('draft.noDiff')}</p>
          ) : (
            <table className="w-full border-collapse text-[13px]">
              <thead>
                <tr className="text-left text-xs text-muted">
                  <th scope="col" className="py-1.5 font-medium">
                    {t('draft.compareField')}
                  </th>
                  <th scope="col" className="font-medium">
                    {t('draft.compareTheirs')}
                  </th>
                  <th scope="col" className="font-medium">
                    {t('draft.compareMine')}
                  </th>
                </tr>
              </thead>
              <tbody>
                {freshDiff.map((d) => (
                  <tr key={d.key} className="border-t border-border-subtle">
                    <td className="py-1.5">{t(`draft.fields.${d.key}`)}</td>
                    <td>{showValue(d.key, d.theirs)}</td>
                    <td className="font-semibold">{showValue(d.key, d.mine)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
          <div className="mt-3 flex flex-wrap gap-2">
            <Button size="md" onClick={keepMineOnNew}>
              {t('draft.keepMine')}
            </Button>
            <Button
              size="md"
              variant="secondary"
              onClick={() => {
                form.reset(toForm(compare, f));
                setVersion(compare.version);
                setCompare(null);
                setConflict(null);
              }}
            >
              {t('draft.takeTheirs')}
            </Button>
          </div>
        </section>
      )}
      {(save.isError && !conflict) || handover.isError ? (
        <ErrorState
          title={handover.isError ? t('draft.handoverFailed') : undefined}
          {...errorProps(handover.error ?? save.error)}
        />
      ) : null}

      <div className="flex flex-wrap items-start gap-5">
        <div className="flex min-w-0 flex-[2_1_560px] flex-col gap-4">
          <Card className="flex flex-col gap-3">
            <CardTitle>{t('draft.commercial')}</CardTitle>
            <div className="grid grid-cols-1 gap-3 md:grid-cols-4">
              {draft.salesLocked && draft.client ? (
                <Field label={t('draft.fields.client')} className="md:col-span-2">
                  {(p) => <Input {...p} readOnly value={draft.client!.name} />}
                </Field>
              ) : (
                <Field label={t('draft.fields.client')} error={err('clientId')} className="md:col-span-2">
                  {(p) => (
                    <select {...p} {...register('clientId')} className={selectClass}>
                      <option value="">{t('draft.chooseClient')}</option>
                      {(clients.data ?? []).map((c) => (
                        <option key={c.id} value={c.id} disabled={c.blocked}>
                          {c.name}
                          {c.city ? ` · ${c.city}` : ''}
                          {c.blocked ? ` (${t('draft.clientBlocked')})` : ''}
                        </option>
                      ))}
                    </select>
                  )}
                </Field>
              )}
              <Field label={t('draft.fields.clientReference')}>{(p) => <Input {...p} {...register('clientReference')} />}</Field>
              <Field label={t('draft.fields.team')} error={err('team')}>
                {(p) => <Input {...p} {...register('team')} />}
              </Field>
            </div>
            {draft.salesLocked ? (
              <div className="text-[13px] text-muted">
                {t('draft.salesLines')}:{' '}
                {draft.salesLines.map((l, i) => (
                  <span key={i}>
                    {i > 0 && ' + '}
                    {l.description ?? t(`linesShort.${l.kind}`)} {f.amount(l.amount.amount)}
                  </span>
                ))}{' '}
                = <strong className="text-ink">{f.money(draft.salesTotal)}</strong> · {t('draft.lockedFromQuote')}
              </div>
            ) : (
              <fieldset className="m-0 flex flex-col gap-2 border-0 p-0">
                <legend className="mb-1.5 p-0 text-[13px] font-medium">{t('draft.salesLines')}</legend>
                {lines.fields.map((field, i) => (
                  <div key={field.id} className="grid grid-cols-[minmax(0,1fr)_140px_auto] items-end gap-2">
                    <Field label={t('draft.lineDescription', { n: i + 1 })}>{(p) => <Input {...p} {...register(`lines.${i}.description`)} />}</Field>
                    <Field label={`${t('draft.lineAmount')} (${currency})`}>{(p) => <Input {...p} inputMode="decimal" {...register(`lines.${i}.amount`)} />}</Field>
                    <Button variant="secondary" size="lg" aria-label={t('draft.removeLine', { n: i + 1 })} onClick={() => lines.remove(i)} aria-disabled={lines.fields.length === 1}>
                      ✕
                    </Button>
                  </div>
                ))}
                <div className="flex flex-wrap items-end gap-3">
                  <Button variant="soft" size="md" onClick={() => lines.append({ description: '', amount: '' })}>
                    {t('draft.addLine')}
                  </Button>
                  <Field label={t('draft.fields.currency')} className="w-28">
                    {(p) => (
                      <select {...p} {...register('currency')} className={selectClass}>
                        {['EUR', 'RSD', 'USD'].map((c) => (
                          <option key={c}>{c}</option>
                        ))}
                      </select>
                    )}
                  </Field>
                </div>
              </fieldset>
            )}
          </Card>

          <Card className="flex flex-col gap-3">
            <div className="flex items-center justify-between">
              <CardTitle>{t('draft.shipment', { n: 1 })}</CardTitle>
              <Button variant="soft" size="md" aria-disabled="true" aria-describedby="add-shipment-hint">
                {t('draft.addShipment')}
              </Button>
            </div>
            <span id="add-shipment-hint" className="sr-only">
              {t('draft.addShipmentHint')}
            </span>
            <div className="grid grid-cols-2 gap-3 md:grid-cols-[2fr_repeat(3,minmax(0,1fr))]">
              <Field label={t('draft.fields.description')} className="col-span-2 md:col-span-1">
                {(p) => <Input {...p} {...register('description')} />}
              </Field>
              <Field label={t('draft.fields.pallets')} error={err('pallets')}>
                {(p) => <Input {...p} inputMode="numeric" {...register('pallets')} />}
              </Field>
              <Field label={t('draft.fields.weightKg')} error={err('weightKg')}>
                {(p) => <Input {...p} inputMode="decimal" {...register('weightKg')} />}
              </Field>
              <Field label={t('draft.fields.ldm')}>{(p) => <Input {...p} inputMode="decimal" placeholder={t('draft.unknown')} {...register('ldm')} />}</Field>
            </div>
            <p className="m-0 text-xs text-muted">{t('draft.emptyMeansUnknown')}</p>
          </Card>

          <Card className="flex flex-col gap-3">
            <CardTitle>{t('draft.endStops')}</CardTitle>
            <div className="grid grid-cols-1 gap-3 md:grid-cols-2">
              <Field label={t('draft.fields.loadingPlace')} error={err('loadingPlace')}>
                {(p) => <Input {...p} {...register('loadingPlace')} />}
              </Field>
              <WindowField label={t('draft.fields.loadingWindow')} error={err('loadingFrom')} fromProps={register('loadingFrom')} toProps={register('loadingTo')} />
              <Field label={t('draft.fields.unloadingPlace')} error={err('unloadingPlace')}>
                {(p) => <Input {...p} {...register('unloadingPlace')} />}
              </Field>
              <WindowField label={t('draft.fields.unloadingWindow')} error={err('unloadingFrom')} fromProps={register('unloadingFrom')} toProps={register('unloadingTo')} />
            </div>
            <p className="m-0 text-xs text-muted">{t('draft.transshipmentNote')}</p>
          </Card>
        </div>

        <aside aria-labelledby="ready-title" className="flex min-w-0 flex-[1_1_280px] flex-col gap-2.5 rounded-xl border border-border bg-surface px-[18px] py-4">
          <h2 id="ready-title" className="m-0 text-base font-semibold">
            {t('draft.readyTitle')}
          </h2>
          <div
            role="progressbar"
            aria-valuemin={0}
            aria-valuemax={readiness.items.length}
            aria-valuenow={readiness.done}
            aria-label={t('draft.readyProgress', { done: readiness.done, total: readiness.items.length })}
            className="h-1.5 rounded-[3px] bg-border-subtle"
          >
            <div className="h-1.5 rounded-[3px] bg-primary transition-[width]" style={{ width: `${(readiness.done / readiness.items.length) * 100}%` }} />
          </div>
          <span className="text-[13px] text-muted">{t('draft.readyProgress', { done: readiness.done, total: readiness.items.length })}</span>
          <ul className="m-0 flex list-none flex-col gap-2 p-0 text-sm" data-testid="readiness">
            {readiness.items.map((i) => (
              <li key={i.key} className={i.ok ? '' : 'font-semibold text-warn-ink'}>
                <span aria-hidden="true">{i.ok ? '✓ ' : '! '}</span>
                <span className="sr-only">{i.ok ? t('draft.itemOk') : t('draft.itemMissing')}: </span>
                {t(`draft.ready.${i.key}`, {
                  pallets: readiness.values.pallets || '—',
                  weight: readiness.values.weightKg || '—',
                })}
              </li>
            ))}
          </ul>
          <p className="m-0 text-xs text-muted">{t('draft.readyNote')}</p>
        </aside>
      </div>
    </form>
  );
}

function WindowField({
  label,
  error,
  fromProps,
  toProps,
}: {
  label: string;
  error?: string;
  fromProps: ReturnType<ReturnType<typeof useForm<FormValues>>['register']>;
  toProps: ReturnType<ReturnType<typeof useForm<FormValues>>['register']>;
}) {
  const { t } = useTranslation();
  const id = useId();
  return (
    <fieldset className={`m-0 flex min-w-0 flex-col gap-1.5 border-0 p-0 text-[13px] font-medium ${error ? 'text-warn-ink' : ''}`}>
      <legend className="mb-1.5 p-0">{label}</legend>
      <div className="grid grid-cols-2 gap-2">
        <label className="flex flex-col gap-1 text-xs font-normal text-muted">
          {t('draft.from')}
          <Input type="datetime-local" aria-invalid={error ? true : undefined} aria-describedby={error ? `${id}-err` : undefined} {...fromProps} />
        </label>
        <label className="flex flex-col gap-1 text-xs font-normal text-muted">
          {t('draft.to')}
          <Input type="datetime-local" aria-invalid={error ? true : undefined} aria-describedby={error ? `${id}-err` : undefined} {...toProps} />
        </label>
      </div>
      {error && (
        <span id={`${id}-err`} className="font-medium">
          {error}
        </span>
      )}
    </fieldset>
  );
}

function diffDraft(theirs: FormValues, mine: FormValues) {
  const text = (v: FormValues[keyof FormValues]) => (Array.isArray(v) ? v.map((l) => `${l.description} ${l.amount}`.trim()).filter(Boolean).join('; ') : v);
  return (Object.keys(mine) as (keyof FormValues)[])
    .filter((k) => text(theirs[k]) !== text(mine[k]))
    .map((k) => ({ key: k, theirs: text(theirs[k]), mine: text(mine[k]) }));
}

export function OrderDraftPage() {
  const { number = '' } = useParams();
  const query = useOrderDraft(number);
  return <QueryState query={query}>{(d) => <DraftForm key={d.number} draft={d} />}</QueryState>;
}

/** "N" shortcut target: asks the server for a new draft number, then opens the draft. */
export function NewOrderStart() {
  const navigate = useNavigate();
  const key = useRef(newIdempotencyKey());
  const create = useCreateBlankOrder();
  const started = useRef(false);
  useEffect(() => {
    if (started.current) return;
    started.current = true;
    create.mutate(key.current, { onSuccess: ({ number }) => navigate(`/sales/orders/${number}/draft`, { replace: true }) });
  }, [create, navigate]);
  if (create.isError) return <ErrorState {...errorProps(create.error)} onRetry={() => create.mutate(key.current)} />;
  return <PageSkeleton />;
}
