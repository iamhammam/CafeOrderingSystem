import { describe, expect, it } from 'vitest';
import { ar, en } from '../i18n/strings';
import { ALERT_EVENTS, alertFor } from './alertText';

const money = (n: number) => `${n.toFixed(3)} JOD`;

describe('alertFor', () => {
  it('describes each event the staff must react to', () => {
    expect(alertFor('orderPlaced', { tableNumber: 4 }, en, money)).toEqual({ text: 'New order - table 4', tone: 'info' });
    expect(alertFor('orderReady', { tableNumber: 4 }, en, money)?.tone).toBe('success');
    expect(alertFor('serviceRequested', { tableNumber: 2, type: 'Water' }, en, money)?.text).toBe('Table 2: Water');
    expect(alertFor('billRequested', { tableNumber: 3, total: 11.165 }, en, money)?.text).toContain('11.165 JOD');
    expect(alertFor('cashPaymentRequested', { tableNumber: 5, amount: 8 }, en, money)?.text).toBe('Table 5 pays cash - collect 8.000 JOD');
    expect(alertFor('cliqAwaitingVerification', { tableNumber: 6, amount: 3.5 }, en, money)?.text).toContain('verify');
    expect(alertFor('paymentFailed', { tableNumber: 7 }, en, money)?.tone).toBe('danger');
  });

  it('tells the floor when a table paid by Visa and when staff confirmed another method', () => {
    expect(alertFor('tablePaid', { tableNumber: 6, method: 'Visa' }, en, money)?.text).toBe('Table 6 paid via Visa - ready to reset');
    expect(alertFor('tablePaid', { tableNumber: 6, method: 'Cash' }, en, money)?.text).toBe('Table 6 payment confirmed (Cash) - ready to reset');
  });

  it('is translated', () => {
    expect(alertFor('orderPlaced', { tableNumber: 4 }, ar, money)?.text).toBe('طلب جديد - طاولة 4');
    expect(alertFor('tablePaid', { tableNumber: 6, method: 'Visa' }, ar, money)?.text).toContain('Visa');
  });

  it('ignores events that only refresh screens and tolerates odd payloads', () => {
    expect(alertFor('tableStatusChanged', { tableNumber: 1 }, en, money)).toBeNull();
    expect(alertFor('somethingNew', {}, en, money)).toBeNull();
    expect(alertFor('orderPlaced', { tableNumber: 'x' }, en, money)?.text).toBe('New order - table 0');
  });

  it('has a message for every alert event', () => {
    for (const name of ALERT_EVENTS) {
      expect(alertFor(name, { tableNumber: 1, type: 'CallStaff', method: 'Cash', total: 1, amount: 1 }, en, money) === null).toBe(false);
    }
  });
});
