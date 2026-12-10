export const MAX_QUANTITY = 20;
export const MAX_LINES = 30;
export const MAX_NOTE_LENGTH = 200;

export interface CartLine {
  menuItemId: string;
  name: string;
  /** Display estimate only: the café's server prices the order. */
  unitPrice: number;
  quantity: number;
  notes: string;
}

export type CartAction =
  | { type: 'add'; item: { id: string; name: string; price: number } }
  | { type: 'increment'; id: string }
  | { type: 'decrement'; id: string }
  | { type: 'setNotes'; id: string; notes: string }
  | { type: 'remove'; id: string }
  | { type: 'clear' };

export function cartReducer(state: CartLine[], action: CartAction): CartLine[] {
  switch (action.type) {
    case 'add': {
      const existing = state.find((l) => l.menuItemId === action.item.id);
      if (existing) return cartReducer(state, { type: 'increment', id: action.item.id });
      if (state.length >= MAX_LINES) return state;
      return [...state, { menuItemId: action.item.id, name: action.item.name, unitPrice: action.item.price, quantity: 1, notes: '' }];
    }
    case 'increment':
      return state.map((l) => (l.menuItemId === action.id ? { ...l, quantity: Math.min(MAX_QUANTITY, l.quantity + 1) } : l));
    case 'decrement':
      return state
        .map((l) => (l.menuItemId === action.id ? { ...l, quantity: l.quantity - 1 } : l))
        .filter((l) => l.quantity > 0);
    case 'setNotes':
      return state.map((l) => (l.menuItemId === action.id ? { ...l, notes: action.notes.slice(0, MAX_NOTE_LENGTH) } : l));
    case 'remove':
      return state.filter((l) => l.menuItemId !== action.id);
    case 'clear':
      return [];
  }
}

export function cartCount(lines: CartLine[]): number {
  return lines.reduce((sum, l) => sum + l.quantity, 0);
}

export function cartTotal(lines: CartLine[]): number {
  const fils = lines.reduce((sum, l) => sum + Math.round(l.unitPrice * 1000) * l.quantity, 0);
  return fils / 1000;
}

/** The only things the server accepts from the client: item ids, quantities and notes. */
export function toOrderRequest(lines: CartLine[]): { menuItemId: string; quantity: number; notes?: string }[] {
  return lines.map((l) => {
    const notes = l.notes.trim();
    return notes ? { menuItemId: l.menuItemId, quantity: l.quantity, notes } : { menuItemId: l.menuItemId, quantity: l.quantity };
  });
}

/** Restores a persisted cart defensively (the storage content is untrusted). */
export function parseCart(raw: string | null): CartLine[] {
  if (!raw) return [];
  try {
    const data: unknown = JSON.parse(raw);
    if (!Array.isArray(data)) return [];
    const lines: CartLine[] = [];
    for (const item of data) {
      if (
        item && typeof item === 'object' &&
        typeof item.menuItemId === 'string' && typeof item.name === 'string' &&
        typeof item.unitPrice === 'number' && Number.isFinite(item.unitPrice) &&
        Number.isInteger(item.quantity) && item.quantity >= 1 && item.quantity <= MAX_QUANTITY
      ) {
        lines.push({
          menuItemId: item.menuItemId,
          name: item.name,
          unitPrice: item.unitPrice,
          quantity: item.quantity,
          notes: typeof item.notes === 'string' ? item.notes.slice(0, MAX_NOTE_LENGTH) : ''
        });
      }
    }
    return lines.slice(0, MAX_LINES);
  } catch {
    return [];
  }
}
