import { errorProps, useOrderDocumentStatus, useOrderDocuments, useReviewDocument, type OrderDocument } from '@tms/api-client';
import { Button, Card, CardTitle, cn, ErrorState, Input, Skeleton, useToast } from '@tms/ui';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useFormat } from '../lib/useFormat';

const statusTone: Record<OrderDocument['status'], string> = {
  submitted: 'border-warn-border bg-warn-soft',
  accepted: 'border-border',
  rejected: 'border-warn-border',
};
const statusSymbol: Record<OrderDocument['status'], string> = { submitted: '●', accepted: '✓', rejected: '!' };

function DocumentRow({ doc, order }: { doc: OrderDocument; order: string }) {
  const { t } = useTranslation();
  const f = useFormat();
  const toast = useToast();
  const review = useReviewDocument(order);
  const [rejecting, setRejecting] = useState(false);
  const [reason, setReason] = useState('');
  const kind = t(`enum.docKind.${doc.kind}`);
  return (
    <li className={cn('flex flex-col gap-2 rounded-lg border px-3 py-2', statusTone[doc.status])} data-testid={`document-${doc.kind}`}>
      <div className="flex flex-wrap items-center justify-between gap-2">
        <div className="min-w-0">
          <a href={doc.contentUrl} target="_blank" rel="noreferrer" className="font-semibold">
            {kind}
          </a>
          <div className="text-xs text-muted">
            {t('order.documents.meta', { trip: doc.tripNumber ?? '—', by: doc.uploadedBy, at: f.dateTime(doc.uploadedAt) })}
          </div>
          {doc.rejectionReason && <div className="text-xs text-warn-ink">{t('order.documents.rejectedBecause', { reason: doc.rejectionReason })}</div>}
        </div>
        <span className={doc.status === 'accepted' ? 'text-primary-ink' : 'text-warn-ink'}>
          <span aria-hidden="true">{statusSymbol[doc.status]} </span>
          {t(`order.documents.status.${doc.status}`)}
        </span>
      </div>
      {doc.status === 'submitted' && (
        <div className="flex flex-wrap items-center gap-2">
          <Button
            size="md"
            aria-disabled={review.isPending}
            onClick={() => review.mutate({ id: doc.id, version: doc.version, accept: true }, { onSuccess: () => toast(t('order.documents.acceptedToast', { kind })) })}
          >
            {t('order.documents.accept', { kind })}
          </Button>
          {rejecting ? (
            <form
              className="flex flex-wrap items-center gap-2"
              onSubmit={(e) => {
                e.preventDefault();
                if (!reason.trim()) return;
                review.mutate({ id: doc.id, version: doc.version, accept: false, reason: reason.trim() }, { onSuccess: () => toast(t('order.documents.rejectedToast', { kind }), 'info') });
              }}
            >
              <Input aria-label={t('order.documents.reason')} placeholder={t('order.documents.reason')} value={reason} onChange={(e) => setReason(e.target.value)} className="w-64" autoFocus />
              <Button type="submit" variant="warn" size="md" aria-disabled={!reason.trim() || review.isPending}>
                {t('order.documents.reject', { kind })}
              </Button>
            </form>
          ) : (
            <Button variant="warn" size="md" onClick={() => setRejecting(true)}>
              {t('order.documents.reject', { kind })}
            </Button>
          )}
        </div>
      )}
      {review.isError && <ErrorState {...errorProps(review.error)} />}
    </li>
  );
}

/** Order documents with review (accept / reject with reason). Missing kinds come from the flow bar. */
export function DocumentsPanel({ order, missing }: { order: string; missing: string[] }) {
  const { t } = useTranslation();
  const docs = useOrderDocuments(order);
  const legs = useOrderDocumentStatus(order);
  return (
    <Card className="flex flex-col gap-3">
      <CardTitle>{t('order.documents.title')}</CardTitle>
      {legs.data && legs.data.length > 0 && (
        <table className="w-full border-collapse text-[13px]" data-testid="leg-documents">
          <caption className="mb-1 text-left text-xs text-muted">{t('order.documents.perLeg')}</caption>
          <thead>
            <tr className="text-left text-xs text-muted">
              <th scope="col" className="py-1.5 font-medium">{t('order.legsTable.leg')}</th>
              {(['cmr', 'pod'] as const).map((k) => (
                <th key={k} scope="col" className="font-medium">
                  {t(`enum.docKind.${k}`)}
                </th>
              ))}
            </tr>
          </thead>
          <tbody>
            {legs.data.map((l) => (
              <tr key={l.legId} className="border-t border-border-subtle">
                <th scope="row" className="py-1.5 text-left font-medium">
                  {t('order.documents.legLabel', { n: l.seq, lot: l.lotCode })}
                  {!l.delivered && <span className="ml-1 text-xs font-normal text-muted">· {t('order.documents.notDelivered')}</span>}
                </th>
                {(['cmr', 'pod'] as const).map((k) => {
                  const st = l.accepted.includes(k) ? 'accepted' : l.pending.includes(k) ? 'submitted' : l.rejected.includes(k) ? 'rejected' : 'missing';
                  return (
                    <td key={k} className={st === 'accepted' ? 'text-primary-ink' : st === 'missing' && !l.delivered ? 'text-muted' : 'text-warn-ink'}>
                      <span aria-hidden="true">{st === 'accepted' ? '✓ ' : st === 'submitted' ? '● ' : st === 'missing' && !l.delivered ? '○ ' : '! '}</span>
                      {t(`order.documents.cell.${st}`)}
                    </td>
                  );
                })}
              </tr>
            ))}
          </tbody>
        </table>
      )}
      {docs.isPending ? (
        <Skeleton className="h-16" />
      ) : docs.isError ? (
        <ErrorState {...errorProps(docs.error)} onRetry={() => void docs.refetch()} />
      ) : (
        <ul className="m-0 flex list-none flex-col gap-2 p-0">
          {docs.data.map((d) => (
            <DocumentRow key={d.id} doc={d} order={order} />
          ))}
          {missing
            .filter((k) => !docs.data.some((d) => d.kind === k && d.status !== 'rejected'))
            .map((k) => (
              <li key={k} className="flex justify-between rounded-lg border border-warn-border bg-warn-soft px-3 py-2">
                <span className="font-semibold">{t(`enum.docKind.${k}`)}</span>
                <span className="text-warn-ink">! {t('order.documents.missing')}</span>
              </li>
            ))}
          {docs.data.length === 0 && missing.length === 0 && <li className="text-[13px] text-muted">{t('order.documents.none')}</li>}
        </ul>
      )}
      <p className="m-0 text-xs text-muted">{t('order.documents.driverHint')}</p>
    </Card>
  );
}
