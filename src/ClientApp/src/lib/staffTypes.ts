import type {
  Invoice, MenuItem, Order, OrderStatus, PaymentMethod, PaymentStatus, ServiceRequest, ServiceRequestStatus,
  ServiceRequestType, SessionStatus, UserRole
} from './types';

export type TableStatus = 'Available' | 'Occupied' | 'Billing' | 'Closed';

export interface KitchenItem { name: string; quantity: number; notes: string | null }
export interface KitchenOrder {
  id: string;
  status: OrderStatus;
  createdAt: string;
  tableNumber: number;
  zone: string;
  assignedStaffId: string | null;
  items: KitchenItem[];
}

export interface TableBoardRow {
  id: string;
  tableNumber: number;
  zone: string;
  status: TableStatus;
  assignedStaffId: string | null;
  invoiceTotal: number | null;
  currency: string | null;
  paymentMethod: PaymentMethod | null;
  paymentStatus: PaymentStatus | null;
  openServiceRequests: number;
  readyOrders: number;
}

export interface ServiceRequestRow {
  id: string;
  type: ServiceRequestType;
  status: ServiceRequestStatus;
  note: string | null;
  createdAt: string;
  tableNumber: number;
  zone: string;
  assignedStaffId: string | null;
}

export interface TableDetail {
  id: string;
  tableNumber: number;
  zone: string;
  status: TableStatus;
  assignedStaffId: string | null;
  sessionStatus: SessionStatus | null;
  joinPin: string | null;
  orders: Order[];
  serviceRequests: ServiceRequest[];
  invoice: Invoice | null;
}

export interface AdminTable {
  id: string;
  tableNumber: number;
  zone: string;
  status: TableStatus;
  assignedStaffId: string | null;
  assignedStaffName: string | null;
  tableCode: string;
  isDisabled: boolean;
}

export interface AdminUser { id: string; name: string; role: UserRole; isActive: boolean; username: string | null }

export interface AuditItem {
  id: string;
  createdAt: string;
  actorType: 'User' | 'Customer' | 'System' | 'Gateway';
  actorId: string | null;
  actorName: string | null;
  action: string;
  entityType: string;
  entityId: string | null;
  details: string | null;
}
export interface AuditPage { total: number; page: number; pageSize: number; items: AuditItem[] }

export interface MethodRevenue { method: PaymentMethod; total: number; count: number }
export interface StatusTotal { status: PaymentStatus; total: number; count: number }
export interface DailyRevenue { date: string; total: number; count: number }
export interface TopItem { name: string; quantity: number; revenue: number }
export interface StaffPerformance {
  userId: string;
  name: string;
  role: UserRole;
  ordersPrepared: number;
  averagePrepSeconds: number | null;
  ordersServed: number;
  averageServiceDelaySeconds: number | null;
  delayedServices: number;
  paymentsConfirmed: number;
  amountConfirmed: number;
  tablesAssigned: number;
  tablesHandled: number[];
}
export interface AnalyticsReport {
  revenue: { total: number; paidCount: number; averageTicket: number; byMethod: MethodRevenue[]; byStatus: StatusTotal[] };
  daily: DailyRevenue[];
  topItems: TopItem[];
  timing: {
    averagePrepSeconds: number | null;
    averageServiceDelaySeconds: number | null;
    averageTotalSeconds: number | null;
    preparedCount: number;
    servedCount: number;
    delayedCount: number;
  };
  orders: { pending: number; preparing: number; ready: number; served: number; cancelled: number };
  staff: StaffPerformance[];
}
export interface AnalyticsResponse {
  from: string;
  to: string;
  timeZone: string;
  serviceDelayThresholdMinutes: number;
  report: AnalyticsReport;
}

export interface AnalyticsFilters {
  from: string;
  to: string;
  staffId: string;
  method: '' | PaymentMethod;
  paymentStatus: '' | PaymentStatus;
  orderStatus: '' | OrderStatus;
}

import type { QrTable } from './types';
export type { MenuItem, QrTable };
