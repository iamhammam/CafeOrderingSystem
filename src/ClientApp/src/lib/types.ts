// Mirrors the API contract (docs/api.md). Enums are serialised as strings.
export type OrderStatus = 'Pending' | 'Preparing' | 'Ready' | 'Served' | 'Cancelled';
export type PaymentMethod = 'Cash' | 'Visa' | 'CliQ';
export type PaymentStatus = 'Unpaid' | 'PendingVerification' | 'Paid' | 'Failed';
export type SessionStatus = 'Active' | 'PaymentRequested' | 'Paid' | 'Expired';
export type ServiceRequestType = 'CallStaff' | 'Water' | 'Napkins' | 'Other';
export type ServiceRequestStatus = 'Pending' | 'Acknowledged' | 'Resolved' | 'Cancelled';
export type UserRole = 'Manager' | 'Staff' | 'Barista';

export interface MenuItem {
  id: string;
  name: string;
  category: string;
  price: number;
  isAvailable: boolean;
  prepTimeMinutes: number;
  imageUrl?: string | null;
  discountPercent?: number;
}

export interface OrderItem {
  id: string;
  name: string;
  quantity: number;
  unitPrice: number;
  notes: string | null;
  isCancelled: boolean;
}

export interface Order {
  id: string;
  status: OrderStatus;
  createdAt: string;
  items: OrderItem[];
}

export interface ServiceRequest {
  id: string;
  type: ServiceRequestType;
  status: ServiceRequestStatus;
  note: string | null;
  createdAt: string;
}

export interface Invoice {
  id: string;
  subTotal: number;
  serviceFee: number;
  tax: number;
  total: number;
  currency: string;
  method: PaymentMethod | null;
  status: PaymentStatus;
  failureReason: string | null;
}

export interface CliQInfo {
  alias: string;
  iban: string;
  accountName: string;
  amount: number;
  currency: string;
  reference: string;
}

export interface SessionView {
  tableNumber: number;
  zone: string;
  status: SessionStatus;
  joinPin: string;
  orders: Order[];
  serviceRequests: ServiceRequest[];
  invoice: Invoice | null;
  cliQ: CliQInfo | null;
}

export interface ScanResult {
  sessionToken: string;
  tableNumber: number;
  joinPin: string;
}

export interface PaymentIntent {
  reference: string;
  checkoutUrl: string;
}

export interface LoginResponse {
  token: string;
  expiresAt: string;
  user: { id: string; name: string; role: UserRole };
}

export interface QrTable {
  id: string;
  tableNumber: number;
  zone: string;
  tableCode: string;
  qrUrl: string;
}

export interface RedirectResponse {
  sessionToken: string;
  redirectUrl: string;
  tableNumber: number;
  joinPin: string;
}
