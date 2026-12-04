import { isApiError, useDriverStop, useUploadDocument, type DocumentType } from '@tms/api-client';
import { Button, cn, ErrorState, formatAmount, Textarea, useOnlineStatus } from '@tms/ui';
import { useEffect, useId, useMemo, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link, useParams, useSearchParams } from 'react-router';
import { QueryState } from '../components/QueryState';
import { BottomBar, ScreenHeader } from '../components/ScreenHeader';
import { useFormat } from '../lib/useFormat';
import { useIdempotencyKey } from '../lib/useIdempotencyKey';

const TYPES: DocumentType[] = ['CMR', 'POD', 'receipt', 'damage'];

type Phase = 'idle' | 'sending' | 'received' | 'failed';

function DocumentForm({ stopId, tripId }: { stopId: string; tripId: string }) {
  const { t } = useTranslation();
  const f = useFormat();
  const online = useOnlineStatus();
  const [params] = useSearchParams();
  const initial = TYPES.includes(params.get('type') as DocumentType) ? (params.get('type') as DocumentType) : 'POD';
  const [type, setType] = useState<DocumentType>(initial);
  const [note, setNote] = useState('');
  const [file, setFile] = useState<File | null>(null);
  const [phase, setPhase] = useState<Phase>('idle');
  const inputRef = useRef<HTMLInputElement>(null);
  const upload = useUploadDocument(stopId);
  const key = useIdempotencyKey();
  const hintId = useId();

  const preview = useMemo(() => (file ? URL.createObjectURL(file) : null), [file]);
  useEffect(
    () => () => {
      if (preview) URL.revokeObjectURL(preview);
    },
    [preview],
  );

  const pick = (fl: FileList | null) => {
    const next = fl?.[0];
    if (!next) return;
    setFile(next);
    // a new photo is a new action → new key
    key.reset();
    setPhase('idle');
  };

  const send = () => {
    if (!file || !online || phase === 'sending') return;
    setPhase('sending');
    upload.mutate(
      { file, fileName: file.name || 'document.jpg', type, note, idempotencyKey: key.get() },
      {
        onSuccess: () => {
          key.reset();
          setPhase('received');
        },
        onError: () => setPhase('failed'),
      },
    );
  };

  const typeLabel = t(`docTypes.${type}`);
  const blockedReason = !online ? t('offline.actionsDisabled') : !file ? t('doc.photoFirst') : null;

  if (phase === 'received')
    return (
      <>
        <main id="main" className="flex flex-1 flex-col items-center justify-center gap-3 px-4 py-10 text-center">
          <span aria-hidden="true" className="flex h-16 w-16 items-center justify-center rounded-full bg-primary-soft text-3xl text-primary-ink">
            ✓
          </span>
          <h2 role="status" className="m-0 font-display text-2xl font-semibold">
            {t('doc.received', { type: typeLabel })}
          </h2>
          <p className="m-0 max-w-xs text-[13px] text-muted">{t('doc.receivedBody')}</p>
        </main>
        <BottomBar>
          <Button asChild size="action">
            <Link to={`/stops/${stopId}`}>{t('doc.backToStop')}</Link>
          </Button>
          <Button asChild variant="secondary" size="touch">
            <Link to={`/trips/${tripId}`}>{t('stop.backToTrip')}</Link>
          </Button>
        </BottomBar>
      </>
    );

  return (
    <>
      <main id="main" className="flex flex-1 flex-col gap-3 px-4 py-3.5">
        <input
          ref={inputRef}
          type="file"
          accept="image/*"
          capture="environment"
          className="sr-only"
          tabIndex={-1}
          aria-hidden="true"
          data-testid="camera-input"
          onChange={(e) => pick(e.target.files)}
        />
        {preview ? (
          <div className="relative flex h-[250px] items-end justify-between overflow-hidden rounded-[14px] border border-border-strong bg-surface-2 p-2.5">
            <img src={preview} alt={t('doc.previewAlt', { type: typeLabel })} className="absolute inset-0 h-full w-full object-contain" />
            <span className="relative rounded-md bg-[rgba(20,23,28,.8)] px-2 py-1 text-xs text-white">
              {t('doc.photoMeta', { size: formatAmount(Math.max(0.1, file!.size / 1024 / 1024), f.locale, 1) })}
            </span>
            <Button variant="secondary" size="lg" className="relative" onClick={() => inputRef.current?.click()}>
              {t('doc.retake')}
            </Button>
          </div>
        ) : (
          <button
            type="button"
            onClick={() => inputRef.current?.click()}
            className="flex h-[250px] flex-col items-center justify-center gap-2 rounded-[14px] border-2 border-dashed border-primary-border bg-surface font-[inherit] text-link"
          >
            <span aria-hidden="true" className="text-4xl">
              📷
            </span>
            <span className="text-lg font-bold">{t('doc.takePhoto')}</span>
            <span className="text-[13px] text-muted">{t('doc.takePhotoHint')}</span>
          </button>
        )}
        <fieldset className="m-0 flex flex-col gap-2 border-0 p-0">
          <legend className="mb-2 text-[13px] font-semibold">{t('doc.type')}</legend>
          <div className="grid grid-cols-4 gap-1.5">
            {TYPES.map((tp) => (
              <button
                key={tp}
                type="button"
                aria-pressed={tp === type}
                onClick={() => {
                  setType(tp);
                  key.reset();
                }}
                className={cn(
                  'h-12 rounded-[10px] font-[inherit] text-[13px]',
                  tp === type ? 'border-2 border-primary bg-primary-soft font-bold text-primary-ink' : 'border border-border bg-surface text-ink',
                )}
              >
                {t(`docTypes.${tp}`)}
              </button>
            ))}
          </div>
        </fieldset>
        <label className="flex flex-col gap-1.5 text-[13px] font-medium">
          {t('doc.note')}
          <Textarea rows={2} value={note} onChange={(e) => setNote(e.target.value)} className="resize-none rounded-[10px] p-2.5 text-[15px]" placeholder={t('doc.notePlaceholder')} />
        </label>
        <div className="flex flex-col gap-1.5 rounded-xl border border-border bg-surface px-3.5 py-3 text-[13px]">
          <span className="font-semibold">{t('doc.afterTitle')}</span>
          <span className="text-muted">
            {t('doc.afterBefore')} <strong className="text-primary-ink">{t('doc.afterReceived')}</strong> {t('doc.afterAfter')}
          </span>
        </div>
        {upload.isError && !(isApiError(upload.error) && upload.error.isNetwork) && <ErrorState requestId={isApiError(upload.error) ? upload.error.requestId : null} />}
      </main>
      <BottomBar>
        {phase === 'failed' && isApiError(upload.error) && upload.error.isNetwork && (
          <p role="alert" className="m-0 text-center text-[13px] font-semibold text-warn-ink">
            {t('send.notSentInline')}
          </p>
        )}
        <Button
          size="action"
          onClick={send}
          aria-disabled={!!blockedReason || phase === 'sending'}
          aria-describedby={hintId}
          data-testid="send-document"
          data-idempotency-key={key.peek() ?? undefined}
        >
          {phase === 'sending' ? t('send.sending') : phase === 'failed' ? t('send.retry') : t('doc.send', { type: typeLabel })}
        </Button>
        <span id={hintId} className="text-center text-xs text-muted" aria-live="polite">
          {blockedReason ?? (phase === 'sending' ? t('doc.sendingHint') : t('doc.sendHint'))}
        </span>
      </BottomBar>
    </>
  );
}

export function DocumentPage() {
  const { t } = useTranslation();
  const { id = '' } = useParams();
  const query = useDriverStop(id);
  const s = query.data;
  return (
    <>
      <title>{`${t('doc.title')} · TMS`}</title>
      <ScreenHeader
        back={`/stops/${id}`}
        backLabel={t('doc.backToStop')}
        title={t('doc.title')}
        subtitle={s ? `${s.tripNumber} · ${s.place}, ${t(`kind.${s.kind}`).toLowerCase()}` : undefined}
        right={<span className="w-11" />}
      />
      <QueryState query={query}>{(stop) => <DocumentForm stopId={stop.id} tripId={stop.tripId} />}</QueryState>
    </>
  );
}
