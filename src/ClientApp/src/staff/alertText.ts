import type { Strings } from '../i18n/strings';
import type { ServiceRequestType } from '../lib/types';

export type AlertTone = 'info' | 'warn' | 'success' | 'danger';
export interface AlertInfo { text: string; tone: AlertTone }

/** Events that interrupt staff (sound + alert list). Everything else only refreshes the screens. */
export const ALERT_EVENTS = [
  'orderPlaced', 'orderReady', 'serviceRequested', 'billRequested',
  'cashPaymentRequested', 'cliqAwaitingVerification', 'tablePaid', 'paymentFailed'
] as const;

const num = (value: unknown): number => (typeof value === 'number' && Number.isFinite(value) ? value : 0);

/** Turns a pushed event into a short, translated, actionable sentence. Unknown events give null. */
export function alertFor(
  name: string, payload: Record<string, unknown>, t: Strings, money: (amount: number) => string
): AlertInfo | null {
  const a = t.ops.alerts;
  const table = num(payload.tableNumber);
  switch (name) {
    case 'orderPlaced':
      return { text: a.newOrder(table), tone: 'info' };
    case 'orderReady':
      return { text: a.orderReady(table), tone: 'success' };
    case 'serviceRequested': {
      const type = String(payload.type ?? '') as ServiceRequestType;
      return { text: a.service(table, t.ops.labels.serviceTypes[type] ?? String(payload.type ?? '')), tone: 'warn' };
    }
    case 'billRequested':
      return { text: a.bill(table, money(num(payload.total))), tone: 'info' };
    case 'cashPaymentRequested':
      return { text: a.cash(table, money(num(payload.amount))), tone: 'warn' };
    case 'cliqAwaitingVerification':
      return { text: a.cliq(table, money(num(payload.amount))), tone: 'warn' };
    case 'tablePaid': {
      const method = String(payload.method ?? '');
      return method === 'Visa'
        ? { text: a.paidVisa(table), tone: 'success' }
        : { text: a.paid(table, t.ops.labels.methods[method as keyof typeof t.ops.labels.methods] ?? method), tone: 'success' };
    }
    case 'paymentFailed':
      return { text: a.failed(table), tone: 'danger' };
    default:
      return null;
  }
}
