import { describe, expect, it } from 'vitest';
import type { CartLine } from './cart';
import { clearSession, loadCart, loadSession, saveCart, saveSession, type StorageLike } from './storage';

function fakeStorage(): StorageLike & { data: Map<string, string> } {
  const data = new Map<string, string>();
  return {
    data,
    getItem: (k) => data.get(k) ?? null,
    setItem: (k, v) => void data.set(k, v),
    removeItem: (k) => void data.delete(k)
  };
}

const TOKEN = 'abcdefghijklmnopqrstuvwxyz0123456789ABCDEFG';

describe('session storage', () => {
  it('round-trips a session per table', () => {
    const s = fakeStorage();
    saveSession('table1', { token: TOKEN, pin: '123456' }, s);
    saveSession('table2', { token: 'other-token-value', pin: '654321' }, s);
    expect(loadSession('table1', s)).toEqual({ token: TOKEN, pin: '123456' });
    expect(loadSession('table2', s)?.pin).toBe('654321');
    expect(loadSession('table3', s)).toBeNull();
  });

  it('clears a session', () => {
    const s = fakeStorage();
    saveSession('t', { token: TOKEN, pin: '1' }, s);
    clearSession('t', s);
    expect(loadSession('t', s)).toBeNull();
  });

  it('ignores corrupted or incomplete values', () => {
    const s = fakeStorage();
    s.setItem('cafe.session.t', 'not json');
    expect(loadSession('t', s)).toBeNull();
    s.setItem('cafe.session.t', JSON.stringify({ token: '', pin: '1' }));
    expect(loadSession('t', s)).toBeNull();
    s.setItem('cafe.session.t', JSON.stringify({ token: 5, pin: '1' }));
    expect(loadSession('t', s)).toBeNull();
  });

  it('works without any storage (private mode)', () => {
    expect(loadSession('t', null)).toBeNull();
    saveSession('t', { token: TOKEN, pin: '1' }, null);
    clearSession('t', null);
    expect(loadCart(TOKEN, null)).toEqual([]);
  });
});

describe('cart storage', () => {
  const line: CartLine = { menuItemId: 'a', name: 'Latte', unitPrice: 2.75, quantity: 2, notes: '' };

  it('round-trips and removes an empty cart', () => {
    const s = fakeStorage();
    saveCart(TOKEN, [line], s);
    expect(loadCart(TOKEN, s)).toEqual([line]);
    saveCart(TOKEN, [], s);
    expect(s.data.size).toBe(0);
  });

  it('never puts the full session token into a storage key', () => {
    const s = fakeStorage();
    saveCart(TOKEN, [line], s);
    for (const key of s.data.keys()) expect(key).not.toContain(TOKEN);
  });
});
