import { describe, expect, it } from 'vitest';
import { computeSegmentLoads } from './capacity';

describe('computeSegmentLoads', () => {
  const stops = [
    { code: 'A', palletsDelta: 8 },
    { code: 'B', palletsDelta: 6 },
    { code: 'C', palletsDelta: -6 },
    { code: 'D', palletsDelta: -8 },
  ];

  it('accumulates pallets per segment and flags overload (design T-0415: 14 / 13 on B → C)', () => {
    const segs = computeSegmentLoads(stops, 13);
    expect(segs.map((s) => [s.label, s.load, s.over])).toEqual([
      ['A → B', 8, false],
      ['B → C', 14, true],
      ['C → D', 8, false],
    ]);
  });

  it('returns no segments for a trip with fewer than two stops', () => {
    expect(computeSegmentLoads([{ code: 'A', palletsDelta: 4 }], 13)).toEqual([]);
  });

  it('treats the limit as inclusive', () => {
    expect(computeSegmentLoads(stops, 14).some((s) => s.over)).toBe(false);
  });
});
