import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { request } from '../http';
import { isRealApi, workToday } from '../mode';
import { fetchOverview } from '../real/adapters';
import * as real from '../real/lists';
import type {
  Assignee,
  BulkOwnerResult,
  ListViewState,
  Me,
  NewViewInput,
  Notifications,
  OrderList,
  OrderListQuery,
  Overview,
  SavedView,
  SavedViews,
  TodayResults,
  TripList,
  TripListQuery,
  ViewScreen,
} from '../types';
import { keys, meQuery } from './office';

export const listKeys = {
  orders: (q: OrderListQuery) => ['order-list', q] as const,
  trips: (q: TripListQuery) => ['trip-list', q] as const,
  today: (d: string) => ['today-results', d] as const,
  notifications: ['notifications'] as const,
  views: (s: ViewScreen) => ['views', s] as const,
  assignees: ['assignees'] as const,
};

export const useOrderList = (q: OrderListQuery) =>
  useQuery({
    queryKey: listKeys.orders(q),
    queryFn: ({ signal }) => (isRealApi ? real.fetchOrderList(q) : request<OrderList>('/api/workspace/orders', { query: q as Record<string, string>, signal })),
    placeholderData: keepPreviousData,
  });

export const useTripList = (q: TripListQuery) =>
  useQuery({
    queryKey: listKeys.trips(q),
    queryFn: ({ signal }) => (isRealApi ? real.fetchTripList(q) : request<TripList>('/api/workspace/trips', { query: q as Record<string, string>, signal })),
    placeholderData: keepPreviousData,
    refetchInterval: 60_000,
    refetchIntervalInBackground: false,
  });

export const useTodayResults = () => {
  const today = workToday();
  return useQuery({
    queryKey: listKeys.today(today),
    queryFn: ({ signal }) => (isRealApi ? real.fetchTodayResults(today) : request<TodayResults>('/api/workspace/today-results', { signal })),
    staleTime: 5 * 60_000,
  });
};

export const useNotifications = () => {
  const qc = useQueryClient();
  return useQuery({
    queryKey: listKeys.notifications,
    queryFn: async ({ signal }): Promise<Notifications> => {
      if (isRealApi) return real.fetchNotifications(() => qc.ensureQueryData({ queryKey: keys.overview, queryFn: fetchOverview }) as Promise<Overview>);
      const r = await request<Omit<Notifications, 'source'>>('/api/me/notifications', { signal });
      return { ...r, source: 'server' };
    },
    refetchInterval: 60_000,
    refetchIntervalInBackground: false,
  });
};

export function useMarkNotificationsRead() {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: async (ids: string[] | 'all') => {
      const cur = qc.getQueryData<Notifications>(listKeys.notifications);
      const all = cur?.items.map((i) => i.id) ?? [];
      if (isRealApi) return real.markNotificationsRead(cur?.source ?? 'server', ids, all);
      if (ids === 'all') await request('/api/me/notifications/read-all', { method: 'POST' });
      else await Promise.all(ids.map((id) => request(`/api/me/notifications/${encodeURIComponent(id)}/read`, { method: 'POST' })));
    },
    onMutate: (ids) => {
      // optimistic: the badge drops at once
      qc.setQueryData<Notifications>(listKeys.notifications, (cur) => {
        if (!cur) return cur;
        const items = cur.items.map((i) => (ids === 'all' || ids.includes(i.id) ? { ...i, read: true } : i));
        return { ...cur, items, unread: items.filter((i) => !i.read).length };
      });
    },
    onSettled: () => qc.invalidateQueries({ queryKey: listKeys.notifications }),
  });
}

export const useSavedViews = (screen: ViewScreen) => {
  const qc = useQueryClient();
  return useQuery({
    queryKey: listKeys.views(screen),
    queryFn: async ({ signal }): Promise<SavedViews> => {
      if (isRealApi) {
        const me = await qc.ensureQueryData(meQuery());
        return real.fetchViews(screen, me.user.id);
      }
      return { items: await request<SavedView[]>('/api/me/views', { query: { screen }, signal }), source: 'server' };
    },
    staleTime: 60_000,
  });
};

export function useSaveView(screen: ViewScreen) {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: async (input: Omit<NewViewInput, 'screen'>) => {
      if (isRealApi) {
        const me = (await qc.ensureQueryData(meQuery())) as Me;
        return real.createView({ ...input, screen }, { id: me.user.id, name: me.user.name });
      }
      return request<SavedView>('/api/me/views', { method: 'POST', body: { ...input, screen } });
    },
    onSuccess: () => qc.invalidateQueries({ queryKey: listKeys.views(screen) }),
  });
}

export function useUpdateView(screen: ViewScreen) {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: ({ id, ...patch }: { id: string; name: string; shared: boolean; state: ListViewState; version?: number }) =>
      isRealApi ? real.updateView(screen, id, patch) : request(`/api/me/views/${encodeURIComponent(id)}`, { method: 'PUT', body: patch }),
    onSuccess: () => qc.invalidateQueries({ queryKey: listKeys.views(screen) }),
  });
}

export function useDeleteView(screen: ViewScreen) {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (id: string) => (isRealApi ? real.deleteView(screen, id) : request(`/api/me/views/${encodeURIComponent(id)}`, { method: 'DELETE' })),
    onSuccess: () => qc.invalidateQueries({ queryKey: listKeys.views(screen) }),
  });
}

export const useAssignees = (enabled = true) =>
  useQuery({
    queryKey: listKeys.assignees,
    queryFn: ({ signal }) => (isRealApi ? real.fetchAssignees() : request<Assignee[]>('/api/users/assignable', { signal })),
    staleTime: 10 * 60_000,
    enabled,
  });

export function useBulkChangeOwner() {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: ({ orderIds, ownerUserId }: { orderIds: string[]; ownerUserId: string }): Promise<BulkOwnerResult> =>
      isRealApi ? real.bulkChangeOwner(orderIds, ownerUserId) : request<BulkOwnerResult>('/api/orders/bulk/owner', { method: 'POST', body: { orderIds, ownerUserId } }),
    onSuccess: () => qc.invalidateQueries({ queryKey: ['order-list'] }),
  });
}
