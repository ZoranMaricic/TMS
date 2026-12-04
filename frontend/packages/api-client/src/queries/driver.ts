import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { request } from '../http';
import { isRealApi } from '../mode';
import * as real from '../real/adapters';
import type { DocumentType, DocumentUploadResult, DriverMe, DriverStop, DriverTrip, DriverTrips, StopEventType } from '../types';

export const driverKeys = {
  me: ['driver', 'me'] as const,
  trips: ['driver', 'trips'] as const,
  trip: (id: string) => ['driver', 'trip', id] as const,
  stop: (id: string) => ['driver', 'stop', id] as const,
};

const enc = encodeURIComponent;

export const useDriverMe = () =>
  useQuery({ queryKey: driverKeys.me, queryFn: ({ signal }) => (isRealApi ? real.fetchDriverMe() : request<DriverMe>('/api/driver/me', { signal })), staleTime: 10 * 60_000 });

export const useDriverTrips = () =>
  useQuery({ queryKey: driverKeys.trips, queryFn: ({ signal }) => (isRealApi ? real.fetchDriverTrips() : request<DriverTrips>('/api/driver/trips', { signal })), refetchInterval: 60_000 });

export const useDriverTrip = (id: string) =>
  useQuery({ queryKey: driverKeys.trip(id), queryFn: ({ signal }) => (isRealApi ? real.fetchDriverTrip(id) : request<DriverTrip>(`/api/driver/trips/${enc(id)}`, { signal })) });

export const useDriverStop = (id: string) =>
  useQuery({ queryKey: driverKeys.stop(id), queryFn: ({ signal }) => (isRealApi ? real.fetchDriverStop(id) : request<DriverStop>(`/api/driver/stops/${enc(id)}`, { signal })) });

/** Mutations take an explicit idempotencyKey: the caller keeps it until the server confirms, and retries reuse it. */
export function useAcknowledgeTrip(id: string) {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (v: { version: number; idempotencyKey: string }) =>
      isRealApi ? real.acknowledgeTrip(id, v.version, v.idempotencyKey) : request<DriverTrip>(`/api/driver/trips/${enc(id)}/acknowledge`, { method: 'POST', body: { version: v.version }, idempotencyKey: v.idempotencyKey }),
    retry: false,
    onSuccess: (trip) => {
      qc.setQueryData(driverKeys.trip(id), trip);
      void qc.invalidateQueries({ queryKey: driverKeys.trips });
    },
  });
}

export function useReportStopEvent(stopId: string) {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (v: { type: StopEventType; occurredAt: string; idempotencyKey: string }) =>
      isRealApi ? real.reportStopEvent(stopId, v.type, v.occurredAt, v.idempotencyKey) : request<DriverStop>(`/api/driver/stops/${enc(stopId)}/events`, {
        method: 'POST',
        body: { type: v.type, occurredAt: v.occurredAt },
        idempotencyKey: v.idempotencyKey,
      }),
    retry: false,
    onSuccess: (stop) => {
      qc.setQueryData(driverKeys.stop(stopId), stop);
      void qc.invalidateQueries({ queryKey: ['driver', 'trip'] });
      void qc.invalidateQueries({ queryKey: driverKeys.trips });
    },
  });
}

export function useUploadDocument(stopId: string) {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (v: { file: Blob; fileName: string; type: DocumentType; note: string; idempotencyKey: string }) => {
      if (isRealApi) return real.uploadDocument(stopId, v);
      const fd = new FormData();
      fd.set('stopId', stopId);
      fd.set('type', v.type);
      fd.set('note', v.note);
      fd.set('file', v.file, v.fileName);
      return request<DocumentUploadResult>('/api/driver/documents', { method: 'POST', body: fd, idempotencyKey: v.idempotencyKey });
    },
    retry: false,
    onSuccess: () => void qc.invalidateQueries({ queryKey: driverKeys.stop(stopId) }),
  });
}
