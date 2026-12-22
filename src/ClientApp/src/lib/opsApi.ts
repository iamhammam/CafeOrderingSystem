import { request } from './api';
import { buildQuery } from './query';
import type { MenuItem, PaymentMethod, UserRole } from './types';
import type {
  AdminTable, AdminUser, AnalyticsFilters, AnalyticsResponse, AuditPage, KitchenOrder, QrTable, ServiceRequestRow,
  TableBoardRow, TableDetail
} from './staffTypes';

/** Typed access to the staff / manager endpoints (docs/api.md). Every call carries the staff JWT. */
export function opsApi(bearer: string) {
  const get = <T>(path: string) => request<T>(path, { bearer });
  const post = <T = void>(path: string, body: unknown = {}) => request<T>(path, { method: 'POST', body, bearer });
  const del = (path: string) => request<void>(path, { method: 'DELETE', bearer });

  return {
    // kitchen
    kitchenOrders: () => get<KitchenOrder[]>('/api/kitchen/orders'),
    startOrder: (id: string) => post(`/api/kitchen/orders/${id}/start`),
    readyOrder: (id: string) => post(`/api/kitchen/orders/${id}/ready`),
    kitchenMenu: () => get<MenuItem[]>('/api/kitchen/menu'),
    setAvailabilityFromKitchen: (id: string, isAvailable: boolean) => post(`/api/kitchen/menu/${id}/availability`, { isAvailable }),

    // floor / cashier
    floorTables: () => get<TableBoardRow[]>('/api/floor/tables'),
    tableDetail: (id: string) => get<TableDetail>(`/api/floor/tables/${id}`),
    floorRequests: () => get<ServiceRequestRow[]>('/api/floor/service-requests'),
    serveOrder: (id: string) => post(`/api/floor/orders/${id}/serve`),
    cancelOrder: (id: string, reason: string) => post(`/api/floor/orders/${id}/cancel`, { reason }),
    cancelItem: (orderId: string, itemId: string, reason: string) => post(`/api/floor/orders/${orderId}/items/${itemId}/cancel`, { reason }),
    acknowledgeRequest: (id: string) => post(`/api/floor/service-requests/${id}/acknowledge`),
    resolveRequest: (id: string) => post(`/api/floor/service-requests/${id}/resolve`),
    confirmCash: (tableId: string) => post(`/api/floor/tables/${tableId}/confirm-cash`),
    confirmCliq: (tableId: string, reference: string) => post(`/api/floor/tables/${tableId}/confirm-cliq`, { reference }),
    rejectCliq: (tableId: string, reason: string) => post(`/api/floor/tables/${tableId}/reject-cliq`, { reason }),
    cancelVisaAttempt: (tableId: string) => post(`/api/floor/tables/${tableId}/cancel-visa-attempt`),
    completeReset: (tableId: string) => post(`/api/floor/tables/${tableId}/complete-reset`),
    abandon: (tableId: string) => post(`/api/floor/tables/${tableId}/abandon`),

    // manager
    qrTables: () => get<QrTable[]>('/api/manager/tables/qr'),
    analytics: (f: AnalyticsFilters) =>
      get<AnalyticsResponse>(`/api/manager/analytics${buildQuery({
        from: f.from, to: f.to, staffId: f.staffId, method: f.method, paymentStatus: f.paymentStatus, orderStatus: f.orderStatus
      })}`),
    audit: (q: { from?: string; to?: string; actorId?: string; action?: string; entityType?: string; page?: number; pageSize?: number }) =>
      get<AuditPage>(`/api/manager/audit${buildQuery(q)}`),
    auditActions: () => get<string[]>('/api/manager/audit/actions'),
    menu: () => get<MenuItem[]>('/api/manager/menu'),
    createMenuItem: (item: { name: string; category: string; price: number; prepTimeMinutes: number }) =>
      post<{ id: string }>('/api/manager/menu', item),
    setPrice: (id: string, price: number) => post(`/api/manager/menu/${id}/price`, { price }),
    changeName: (id: string, name: string) => post(`/api/manager/menu/${id}/name`, { name }),
    setDiscount: (id: string, discountPercent: number) => post(`/api/manager/menu/${id}/discount`, { discountPercent }),
    uploadPhoto: (id: string, file: File) => {
      const form = new FormData();
      form.append('photo', file);
      return request<{ itemId: string; imageUrl: string } | { ItemId: string; ImageUrl: string }>(`/api/manager/menu/${id}/photo`, { method: 'POST', body: form, bearer });
    },
    setAvailability: (id: string, isAvailable: boolean) => post(`/api/manager/menu/${id}/availability`, { isAvailable }),
    adminTables: () => get<AdminTable[]>('/api/manager/tables'),
    createTable: (zone: string, number?: number) => post('/api/manager/tables', number ? { zone, number } : { zone }),
    assignStaff: (tableId: string, staffId: string | null) => post(`/api/manager/tables/${tableId}/assign-staff`, { staffId }),
    disableTable: (tableId: string) => post(`/api/manager/tables/${tableId}/disable`),
    enableTable: (tableId: string) => post(`/api/manager/tables/${tableId}/enable`),
    deleteTable: (tableId: string) => del(`/api/manager/tables/${tableId}`),
    forceStopTable: (tableId: string) => post(`/api/manager/tables/${tableId}/force-stop`),
    users: () => get<AdminUser[]>('/api/manager/users'),
    createUser: (u: { name: string; role: UserRole; username: string; password: string }) => post('/api/manager/users', u),
    setRole: (id: string, role: UserRole) => post(`/api/manager/users/${id}/role`, { role }),
    setActive: (id: string, isActive: boolean) => post(`/api/manager/users/${id}/active`, { isActive }),
    resetPassword: (id: string, password: string) => post(`/api/manager/users/${id}/password`, { password })
  };
}

export type OpsApi = ReturnType<typeof opsApi>;
export type { PaymentMethod };
