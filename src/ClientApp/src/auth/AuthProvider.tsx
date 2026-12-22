import { createContext, useCallback, useContext, useMemo, useState, type ReactNode } from 'react';
import { staffApi } from '../lib/api';
import type { LoginResponse } from '../lib/types';

const KEY = 'cafe.auth';

export interface AuthState {
  token: string;
  expiresAt: string;
  user: LoginResponse['user'];
}

/** The JWT lives in sessionStorage: it is forgotten when the tab closes and is never sent anywhere except our own API. */
function load(): AuthState | null {
  try {
    const raw = window.sessionStorage.getItem(KEY);
    if (!raw) return null;
    const data = JSON.parse(raw) as AuthState;
    if (typeof data.token === 'string' && data.user && Date.parse(data.expiresAt) > Date.now()) return data;
  } catch {
    // corrupted: ignore
  }
  return null;
}

interface AuthContext {
  auth: AuthState | null;
  login: (username: string, password: string) => Promise<LoginResponse['user']>;
  logout: () => void;
}

const Context = createContext<AuthContext | null>(null);

export function AuthProvider({ children }: { children: ReactNode }) {
  const [auth, setAuth] = useState<AuthState | null>(load);

  const login = useCallback(async (username: string, password: string) => {
    const response = await staffApi.login(username, password);
    const next: AuthState = { token: response.token, expiresAt: response.expiresAt, user: response.user };
    try {
      window.sessionStorage.setItem(KEY, JSON.stringify(next));
    } catch {
      // ignore: the session still works until reload
    }
    setAuth(next);
    return response.user;
  }, []);

  const logout = useCallback(() => {
    try {
      window.sessionStorage.removeItem(KEY);
    } catch {
      // ignore
    }
    setAuth(null);
  }, []);

  const value = useMemo(() => ({ auth, login, logout }), [auth, login, logout]);
  return <Context.Provider value={value}>{children}</Context.Provider>;
}

export function useAuth(): AuthContext {
  const value = useContext(Context);
  if (!value) throw new Error('useAuth must be used inside <AuthProvider>');
  return value;
}
