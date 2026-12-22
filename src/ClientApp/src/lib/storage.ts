import { parseCart, type CartLine } from './cart';

export interface StorageLike {
  getItem(key: string): string | null;
  setItem(key: string, value: string): void;
  removeItem(key: string): void;
}

export interface SavedSession {
  token: string;
  pin: string;
}

const sessionKey = (tableCode: string) => `cafe.session.${tableCode}`;
const cartKey = (token: string) => `cafe.cart.${token.slice(0, 16)}`;

function defaultStorage(): StorageLike | null {
  try {
    return typeof window !== 'undefined' ? window.localStorage : null;
  } catch {
    return null; // storage blocked (private mode): the app still works, it just forgets on reload
  }
}

/** The guest's session token is kept per table so a page reload (or a locked phone) does not lose the table. */
export function loadSession(tableCode: string, storage: StorageLike | null = defaultStorage()): SavedSession | null {
  if (!storage) return null;
  try {
    const data = JSON.parse(storage.getItem(sessionKey(tableCode)) ?? 'null') as Partial<SavedSession> | null;
    if (data && typeof data.token === 'string' && data.token.length > 0 && typeof data.pin === 'string') {
      return { token: data.token, pin: data.pin };
    }
  } catch {
    // corrupted value: ignore
  }
  return null;
}

export function saveSession(tableCode: string, session: SavedSession, storage: StorageLike | null = defaultStorage()): void {
  try {
    storage?.setItem(sessionKey(tableCode), JSON.stringify(session));
  } catch {
    // quota/blocked: ignore
  }
}

export function clearSession(tableCode: string, storage: StorageLike | null = defaultStorage()): void {
  try {
    storage?.removeItem(sessionKey(tableCode));
  } catch {
    // ignore
  }
}

export function loadCart(token: string, storage: StorageLike | null = defaultStorage()): CartLine[] {
  try {
    return parseCart(storage?.getItem(cartKey(token)) ?? null);
  } catch {
    return [];
  }
}

export function saveCart(token: string, lines: CartLine[], storage: StorageLike | null = defaultStorage()): void {
  try {
    if (lines.length === 0) storage?.removeItem(cartKey(token));
    else storage?.setItem(cartKey(token), JSON.stringify(lines));
  } catch {
    // ignore
  }
}
