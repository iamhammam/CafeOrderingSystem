import { describe, expect, it } from 'vitest';
import { ar, en, errorText } from './strings';

function shape(value: unknown): unknown {
  if (typeof value === 'function') return 'fn';
  if (value && typeof value === 'object') {
    return Object.fromEntries(Object.entries(value as Record<string, unknown>).map(([k, v]) => [k, shape(v)]).sort());
  }
  return typeof value;
}

function leaves(value: unknown, path = ''): [string, unknown][] {
  if (value && typeof value === 'object') {
    return Object.entries(value as Record<string, unknown>).flatMap(([k, v]) => leaves(v, path ? `${path}.${k}` : k));
  }
  return [[path, value]];
}

describe('translations', () => {
  it('Arabic and English have exactly the same keys and kinds of values', () => {
    expect(shape(ar)).toEqual(shape(en));
  });

  it('has no empty text', () => {
    for (const [path, value] of [...leaves(en), ...leaves(ar)]) {
      if (typeof value === 'string') expect(value.trim().length > 0).toBe(true);
      else expect(typeof value === 'function').toBe(true);
      expect(path.length > 0).toBe(true);
    }
  });

  it('formats parameterised texts in both languages', () => {
    for (const s of [en, ar]) {
      expect(s.table(7)).toContain('7');
      expect(s.menu.minutes(5)).toContain('5');
      expect(s.menu.viewOrder(3)).toContain('3');
      expect(s.orders.orderNumber(2)).toContain('2');
      expect(s.bill.failedReason('Card declined')).toContain('Card declined');
    }
  });

  it('covers every order status and quick service type', () => {
    for (const s of [en, ar]) {
      for (const status of ['Pending', 'Preparing', 'Ready', 'Served', 'Cancelled'] as const) {
        expect(s.orders.status[status].length > 0).toBe(true);
      }
      for (const type of ['CallStaff', 'Water', 'Napkins'] as const) {
        expect(s.service.types[type].length > 0).toBe(true);
      }
    }
  });

  it('explains every error code the guest can meet', () => {
    const codes = [
      'table_not_available', 'no_billable_orders', 'session_not_active', 'session_not_in_billing', 'menu_item_unavailable',
      'validation_failed', 'duplicate_service_request', 'payment_in_progress', 'payment_not_changeable', 'forbidden',
      'not_found', 'rate_limited', 'invalid_credentials', 'account_locked', 'unauthorized', 'network'
    ];
    for (const code of codes) {
      expect(errorText(en, code)).not.toBe(en.errors.unknown);
      expect(errorText(ar, code)).not.toBe(ar.errors.unknown);
    }
  });

  it('falls back safely for unknown or missing codes', () => {
    expect(errorText(en, 'something_new')).toBe(en.errors.unknown);
    expect(errorText(en, null)).toBe(en.errors.unknown);
    expect(errorText(ar, undefined)).toBe(ar.errors.unknown);
  });
});
