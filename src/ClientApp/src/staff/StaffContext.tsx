import { createContext, useContext } from 'react';
import type { AuthState } from '../auth/AuthProvider';
import type { OpsApi } from '../lib/opsApi';

export type Subscriber = (name: string, payload: Record<string, unknown>) => void;

export interface StaffContextValue {
  user: AuthState['user'];
  ops: OpsApi;
  /** Runs an action, shows the translated error (or a success note) and returns true when it worked. */
  run: (action: () => Promise<unknown>, successText?: string) => Promise<boolean>;
  /** Registers a listener for pushed events; returns the unsubscribe function. */
  subscribe: (listener: Subscriber) => () => void;
}

export const StaffContext = createContext<StaffContextValue | null>(null);

export function useStaff(): StaffContextValue {
  const value = useContext(StaffContext);
  if (!value) throw new Error('useStaff must be used inside the staff shell');
  return value;
}
