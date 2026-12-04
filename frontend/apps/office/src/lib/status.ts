import type { Msg, OrderListItem, OrderToCashState, TargetType, TripListItem, Urgency } from '@tms/api-client';
import type { PillTone } from '@tms/ui';

export function targetHref(type: TargetType, number: string): string {
  switch (type) {
    case 'trip':
      return `/trips?trip=${encodeURIComponent(number)}`;
    case 'order':
      return `/orders/${encodeURIComponent(number)}`;
    case 'invoice':
      return `/finance/invoices/${encodeURIComponent(number)}`;
    case 'document':
      return '/dispatch';
    default:
      return '/fleet';
  }
}

export const orderHref = (o: Pick<OrderListItem, 'number' | 'status'>) => (o.status === 'draft' ? `/sales/orders/${o.number}/draft` : `/orders/${o.number}`);

export const orderTone: Record<OrderListItem['status'], PillTone> = { draft: 'neutral', active: 'progress', completed: 'success', cancelled: 'muted' };

/** Trip status shown in lists: execution first, then plan state. */
export function tripStatus(t: Pick<TripListItem, 'planState' | 'executionState'>): { key: string; tone: PillTone } {
  if (t.executionState === 'completed') return { key: 'completed', tone: 'success' };
  if (t.executionState === 'inProgress') return { key: 'inProgress', tone: 'progress' };
  if (t.planState === 'conflict') return { key: 'conflict', tone: 'danger' };
  if (t.planState === 'confirmed') return { key: 'planned', tone: 'neutral' };
  return { key: t.planState, tone: 'muted' };
}

export const urgencyText: Record<Urgency, string> = { urgent: 'text-danger-ink', today: 'text-warn-ink', watch: 'text-muted' };
export const urgencyTone: Record<Urgency, PillTone> = { urgent: 'danger', today: 'warn', watch: 'muted' };

/** Order-to-cash phase as 4 steps (plan · execution · documents · billing); returns completed steps. */
export const PHASES = ['plan', 'execution', 'documents', 'billing'] as const;
export function phaseSteps(s: OrderToCashState | null): number {
  switch (s) {
    case 'planned':
      return 1;
    case 'delivered':
      return 2;
    case 'documented':
    case 'invoiced':
      return 3;
    case 'paid':
      return 4;
    default:
      return 0;
  }
}
/** Name of the current phase (the next one to finish), or 'done'. */
export function currentPhase(s: OrderToCashState | null): (typeof PHASES)[number] | 'done' | 'cancelled' {
  if (s === 'cancelled' || s === 'cancellationFailed') return 'cancelled';
  const n = phaseSteps(s);
  return n >= 4 ? 'done' : PHASES[n]!;
}

/**
 * Picks the display variant of a backend message whose optional params change the sentence
 * (MESSAGE-CODES.md §10–11): driving without a known next city, the next stop's time source,
 * a document submitted without an order.
 */
export function displayMsg(m: Msg): Msg {
  const p = m.params;
  switch (m.code) {
    case 'trip_now_driving':
      return p.to ? m : { code: 'trip_now_driving_from', params: p };
    case 'trip_next_stop': {
      const at = p.eta || p.plannedArrival || p.windowFrom || '';
      return { code: p.eta ? 'trip_next_stop_eta' : at ? 'trip_next_stop' : 'trip_next_stop_untimed', params: { ...p, at } };
    }
    case 'notify_document_submitted':
      return p.order ? m : { code: 'notify_document_submitted_noorder', params: p };
    default:
      return m;
  }
}
