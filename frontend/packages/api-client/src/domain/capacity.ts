import type { TripStop } from '../types';

export interface SegmentLoad {
  from: string;
  to: string;
  /** "A → B" */
  label: string;
  load: number;
  limit: number;
  over: boolean;
}

/**
 * Pallets on board between consecutive stops. A stop's palletsDelta is +n for loading and −n
 * for unloading. Segment i is between stop i and stop i+1. Shared by the planner UI and the mock server.
 */
export function computeSegmentLoads(stops: Pick<TripStop, 'code' | 'palletsDelta'>[], limit: number): SegmentLoad[] {
  const segments: SegmentLoad[] = [];
  let onBoard = 0;
  for (let i = 0; i < stops.length - 1; i++) {
    onBoard += stops[i]!.palletsDelta;
    const from = stops[i]!.code;
    const to = stops[i + 1]!.code;
    segments.push({ from, to, label: `${from} → ${to}`, load: onBoard, limit, over: onBoard > limit });
  }
  return segments;
}

export function maxLoad(segments: SegmentLoad[]): number {
  return segments.reduce((m, s) => Math.max(m, s.load), 0);
}
