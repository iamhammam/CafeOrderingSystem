import { describe, expect, it } from 'vitest';
import { cartCount, cartReducer, cartTotal, MAX_LINES, MAX_NOTE_LENGTH, MAX_QUANTITY, parseCart, toOrderRequest, type CartLine } from './cart';

const latte = { id: 'a', name: 'Latte', price: 2.75 };
const cake = { id: 'b', name: 'Cake', price: 3.25 };

describe('cartReducer', () => {
  it('adds a line and increments when the same item is added again', () => {
    let cart = cartReducer([], { type: 'add', item: latte });
    expect(cart).toHaveLength(1);
    expect(cart[0].quantity).toBe(1);
    cart = cartReducer(cart, { type: 'add', item: latte });
    expect(cart).toHaveLength(1);
    expect(cart[0].quantity).toBe(2);
  });

  it('caps the quantity per line', () => {
    let cart = cartReducer([], { type: 'add', item: latte });
    for (let i = 0; i < 50; i++) cart = cartReducer(cart, { type: 'increment', id: 'a' });
    expect(cart[0].quantity).toBe(MAX_QUANTITY);
  });

  it('removes a line when the quantity reaches zero', () => {
    let cart = cartReducer([], { type: 'add', item: latte });
    cart = cartReducer(cart, { type: 'decrement', id: 'a' });
    expect(cart).toHaveLength(0);
  });

  it('limits and truncates notes', () => {
    let cart = cartReducer([], { type: 'add', item: latte });
    cart = cartReducer(cart, { type: 'setNotes', id: 'a', notes: 'x'.repeat(500) });
    expect(cart[0].notes).toHaveLength(MAX_NOTE_LENGTH);
  });

  it('limits the number of lines', () => {
    let cart: CartLine[] = [];
    for (let i = 0; i < 40; i++) cart = cartReducer(cart, { type: 'add', item: { id: `i${i}`, name: `Item ${i}`, price: 1 } });
    expect(cart).toHaveLength(MAX_LINES);
  });

  it('removes and clears', () => {
    let cart = cartReducer(cartReducer([], { type: 'add', item: latte }), { type: 'add', item: cake });
    cart = cartReducer(cart, { type: 'remove', id: 'a' });
    expect(cart.map((l) => l.menuItemId)).toEqual(['b']);
    expect(cartReducer(cart, { type: 'clear' })).toEqual([]);
  });

  it('does not mutate the previous state', () => {
    const before = cartReducer([], { type: 'add', item: latte });
    const snapshot = JSON.stringify(before);
    cartReducer(before, { type: 'increment', id: 'a' });
    expect(JSON.stringify(before)).toBe(snapshot);
  });
});

describe('totals', () => {
  it('sums in whole fils so floating point noise never shows', () => {
    let cart = cartReducer([], { type: 'add', item: latte });
    cart = cartReducer(cart, { type: 'increment', id: 'a' });
    cart = cartReducer(cart, { type: 'add', item: cake });
    expect(cartTotal(cart)).toBe(8.75);
    expect(cartCount(cart)).toBe(3);

    let tenth: CartLine[] = cartReducer([], { type: 'add', item: { id: 'x', name: 'x', price: 0.1 } });
    tenth = cartReducer(cartReducer(tenth, { type: 'increment', id: 'x' }), { type: 'increment', id: 'x' });
    expect(cartTotal(tenth)).toBe(0.3);
  });
});

describe('toOrderRequest', () => {
  it('sends only item ids, quantities and trimmed notes (never prices)', () => {
    let cart = cartReducer([], { type: 'add', item: latte });
    cart = cartReducer(cart, { type: 'setNotes', id: 'a', notes: '  oat milk  ' });
    cart = cartReducer(cart, { type: 'add', item: cake });
    const request = toOrderRequest(cart);
    expect(request).toEqual([
      { menuItemId: 'a', quantity: 1, notes: 'oat milk' },
      { menuItemId: 'b', quantity: 1 }
    ]);
    expect(JSON.stringify(request)).not.toContain('price');
  });
});

describe('parseCart', () => {
  it('returns an empty cart for missing or corrupted data', () => {
    expect(parseCart(null)).toEqual([]);
    expect(parseCart('not json')).toEqual([]);
    expect(parseCart('{"a":1}')).toEqual([]);
  });

  it('keeps valid lines and drops invalid ones', () => {
    const raw = JSON.stringify([
      { menuItemId: 'a', name: 'Latte', unitPrice: 2.75, quantity: 2, notes: 'hot' },
      { menuItemId: 'b', name: 'Cake', unitPrice: 3.25, quantity: 0 },
      { menuItemId: 'c', name: 'Tea', unitPrice: 1, quantity: 21 },
      { menuItemId: 'd', name: 'Juice', unitPrice: 1, quantity: 1.5 },
      { menuItemId: 'e', unitPrice: 1, quantity: 1 },
      { menuItemId: 'f', name: 'Water', unitPrice: 'free', quantity: 1 },
      null,
      'text'
    ]);
    const cart = parseCart(raw);
    expect(cart).toHaveLength(1);
    expect(cart[0].menuItemId).toBe('a');
    expect(cart[0].notes).toBe('hot');
  });

  it('truncates stored notes', () => {
    const raw = JSON.stringify([{ menuItemId: 'a', name: 'L', unitPrice: 1, quantity: 1, notes: 'x'.repeat(999) }]);
    expect(parseCart(raw)[0].notes).toHaveLength(MAX_NOTE_LENGTH);
  });
});
