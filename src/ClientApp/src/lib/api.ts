import type {
  LoginResponse, MenuItem, PaymentIntent, PaymentMethod, QrTable, ScanResult, ServiceRequestType, SessionView, RedirectResponse
} from './types';

/** An error answered by the API (RFC 7807 problem body with a stable `code`) or status 0 when the network failed. */
export class ApiError extends Error {
  constructor(
    public readonly status: number,
    public readonly code: string,
    message: string,
    public readonly correlationId?: string
  ) {
    super(message);
    this.name = 'ApiError';
  }
}

export interface RequestOptions {
  method?: 'GET' | 'POST' | 'DELETE' | 'PUT' | 'PATCH';
  body?: unknown;
  sessionToken?: string;
  bearer?: string;
  signal?: AbortSignal;
  contentType?: string;
}

export async function request<T>(path: string, options: RequestOptions = {}): Promise<T> {
  const headers: Record<string, string> = { Accept: 'application/json' };
  if (options.sessionToken) headers['X-Session-Token'] = options.sessionToken;
  if (options.bearer) headers.Authorization = `Bearer ${options.bearer}`;

  let body: BodyInit | undefined;
  if (options.body instanceof FormData) {
    body = options.body;
    // Do not set Content-Type: the browser sets it with the multipart boundary.
  } else if (options.body !== undefined) {
    headers['Content-Type'] = options.contentType ?? 'application/json';
    body = JSON.stringify(options.body);
  }

  let response: Response;
  try {
    response = await fetch(path, {
      method: options.method ?? (options.body !== undefined ? 'POST' : 'GET'),
      headers,
      body,
      signal: options.signal
    });
  } catch {
    throw new ApiError(0, 'network', 'Network error');
  }

  if (response.status === 204) return undefined as T;

  const text = await response.text();
  let data: unknown;
  if (text) {
    try {
      data = JSON.parse(text);
    } catch {
      data = undefined;
    }
  }

  if (!response.ok) {
    const problem = (data ?? {}) as { code?: string; title?: string; correlationId?: string };
    throw new ApiError(response.status, problem.code ?? 'error', problem.title ?? response.statusText, problem.correlationId);
  }
  return data as T;
}

export const guestApi = {
  menu: () => request<MenuItem[]>('/api/public/menu'),
  redirect: (code: string) =>
    request<RedirectResponse>(`/api/public/tables/${encodeURIComponent(code)}/redirect`),
  scan: (code: string, pin?: string) =>
    request<ScanResult>(`/api/public/tables/${encodeURIComponent(code)}/scan`, { method: 'POST', body: { pin: pin ?? null } }),
  join: (code: string, pin: string) =>
    request<{ sessionToken: string }>(`/api/public/tables/${encodeURIComponent(code)}/join`, { body: { pin } }),
  session: (token: string) => request<SessionView>('/api/public/session', { sessionToken: token }),
  placeOrder: (token: string, lines: { menuItemId: string; quantity: number; notes?: string }[]) =>
    request<{ orderId: string }>('/api/public/orders', { sessionToken: token, body: { lines } }),
  requestService: (token: string, type: ServiceRequestType, note?: string) =>
    request<{ requestId: string }>('/api/public/service-requests', { sessionToken: token, body: { type, note } }),
  bill: (token: string) => request<unknown>('/api/public/bill', { method: 'POST', sessionToken: token }),
  reopen: (token: string) => request<void>('/api/public/bill/reopen', { method: 'POST', sessionToken: token }),
  chooseMethod: (token: string, method: Exclude<PaymentMethod, 'Visa'>) =>
    request<unknown>('/api/public/payment/method', { sessionToken: token, body: { method } }),
  startVisa: (token: string) =>
    request<PaymentIntent>('/api/public/payment/visa', { method: 'POST', sessionToken: token }),
  /** Development only: plays the card gateway (the endpoint does not exist in production). */
  simulateVisa: (reference: string) => request<unknown>('/api/dev/visa/simulate', { body: { reference } })
};

export const staffApi = {
  login: (username: string, password: string) =>
    request<LoginResponse>('/api/auth/login', { body: { username, password } }),
  qrTables: (bearer: string) => request<QrTable[]>('/api/manager/tables/qr', { bearer })
};
