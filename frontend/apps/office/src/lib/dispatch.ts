import type { Trip } from '@tms/api-client';

/** Suggested order that unloads the problem lot before loading the rest. */
export function reorderForLot(trip: Trip, lotId: string): string[] {
  const own = trip.stops.filter((s) => s.lotId === lotId);
  const rest = trip.stops.filter((s) => s.lotId !== lotId);
  return [...own, ...rest].map((s) => s.id);
}
