import { describe, expect, it } from 'vitest';
import type { DriverTripDetailDto, MeResponse, OrderFlowDto } from '../generated/model';
import { toMe, toOrderSummary, toStop, toTrip } from './adapters';

const trip: DriverTripDetailDto = {
  tripId: 't-1',
  number: 'T-0410',
  planDate: '2026-12-01',
  vehicleLabel: 'BG-123-AA',
  trailerLabel: null,
  stage: 'acknowledged',
  planVersion: 4,
  acknowledgedVersion: 3,
  planChanged: true,
  changeReason: 'carrier replaced',
  stops: [
    {
      stopId: 's-1', seq: 1, kind: 'loading', location: { name: null, address: '[adresa]', city: 'Beograd', country: 'RS', timeZone: 'Europe/Belgrade' },
      windowFrom: '2026-12-01T05:00:00Z', windowTo: '2026-12-01T07:00:00Z', plannedArrival: null, contactName: null, contactPhone: null, instructions: null,
      goods: [{ orderNumber: 'N-2026-0184', lotCode: 'L-1', pallets: 12, massKg: 7200, action: 'load', handOverToTrip: null }],
      arrivedAt: '2026-12-01T05:10:00Z', workDoneAt: '2026-12-01T06:00:00Z', departedAt: '2026-12-01T06:10:00Z', nextEvent: null, isCurrent: false,
    },
    {
      stopId: 's-2', seq: 2, kind: 'unloading', location: { name: 'Skladište', address: null, city: 'Niš', country: 'RS', timeZone: 'Europe/Belgrade' },
      windowFrom: '2026-12-01T13:00:00Z', windowTo: '2026-12-01T15:00:00Z', plannedArrival: null, contactName: '[ime]', contactPhone: '+381', instructions: 'Rampa 4',
      goods: [{ orderNumber: 'N-2026-0184', lotCode: 'L-1', pallets: 12, massKg: null, action: 'unload', handOverToTrip: null }],
      arrivedAt: null, workDoneAt: null, departedAt: null, nextEvent: 'arrived', isCurrent: true,
    },
  ],
};

describe('real API adapters', () => {
  it('maps the driver trip detail to the timeline view model', () => {
    const t = toTrip(trip);
    expect(t).toMatchObject({ id: 't-1', number: 'T-0410', vehicle: 'BG-123-AA', currentVersion: 4, acknowledgedVersion: 3, stopIndex: 2, stopCount: 2 });
    expect(t.planChange).toEqual({ version: 4, reason: 'carrierReplaced', note: 'carrier replaced' });
    expect(t.stops.map((s) => [s.place, s.kind, s.status])).toEqual([
      ['Beograd', 'loading', 'done'],
      ['Niš', 'unloading', 'current'],
    ]);
  });

  it('maps a stop: next event, unknown weight stays unknown, workDone → unloadingCompleted', () => {
    const s = toStop(trip, trip.stops[1]!);
    expect(s.nextEvent).toBe('arrived');
    expect(s.cargo).toEqual({ pallets: 12, weightKg: null, orderNumber: 'N-2026-0184', handoverTrip: null });
    expect(s.address).toBe('Niš, Skladište');
    const done = toStop(trip, { ...trip.stops[1]!, arrivedAt: '2026-12-01T13:05:00Z', nextEvent: 'workDone' });
    expect(done.nextEvent).toBe('unloadingCompleted');
    expect(done.events.map((e) => e.type)).toEqual(['arrived']);
  });

  it('maps me and order flow', () => {
    const me: MeResponse = {
      id: 'u', email: 'ana@x', displayName: 'Ana Marković', roles: [{ code: 'dispatcher', name: 'Dispatcher' }],
      permissions: ['office', 'dispatch.write', 'finance.read'], team: 'Dispečing Beograd', tenant: { key: 'demo', name: 'Primer firma d.o.o.' }, driverId: null,
    };
    expect(toMe(me, 'localhost')).toMatchObject({ user: { name: 'Ana Marković', role: 'dispatcher' }, permissions: ['sales.read', 'dispatch.read', 'dispatch.write', 'finance.read'] });
    const flow: OrderFlowDto = {
      orderId: 'o', number: 'N-2026-0184', route: 'Beograd → Plovdiv', clientName: '[Klijent]', summary: { code: 'execution_in_transit', params: { leg: '2', legs: '2' } }, closed: false, planVersion: 4,
      plan: { state: 'done', message: { code: 'plan_confirmed', params: { version: '4' } } }, execution: { state: 'inProgress', message: { code: 'execution_in_transit', params: { leg: '2', legs: '2' } } }, documents: { state: 'problem', message: { code: 'documents_missing', params: { accepted: '1', required: '2', kinds: 'pod' } } }, billing: { state: 'notStarted', message: { code: 'billing_not_invoiced', params: { received: '0.00', total: '1240.00', currency: 'EUR' } } },
    };
    expect(toOrderSummary(flow)).toMatchObject({ route: ['Beograd', 'Plovdiv'], flow: { plan: 'done', execution: 'progress', documents: 'problem' }, summary: { code: 'execution_in_transit', params: { leg: '2', legs: '2' } }, messages: { documents: { code: 'documents_missing' } } });
  });
});
