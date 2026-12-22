import { useCallback, useEffect, useState } from 'react';
import { ApiError, guestApi } from '../../lib/api';
import { connectGuestHub } from '../../lib/realtime';
import { clearSession, loadSession, saveSession } from '../../lib/storage';
import type { SessionView } from '../../lib/types';

export type Phase = 'loading' | 'invalid' | 'occupied' | 'ready' | 'ended' | 'error';

interface BootResult {
  phase: Phase;
  token?: string;
  view?: SessionView;
  errorCode?: string;
}

const codeOf = (e: unknown) => (e instanceof ApiError ? e.code : 'network');

async function boot(tableCode: string): Promise<BootResult> {
  const saved = loadSession(tableCode);
  if (saved) {
    try {
      return { phase: 'ready', token: saved.token, view: await guestApi.session(saved.token) };
    } catch (e) {
      if (!(e instanceof ApiError) || (e.status !== 404 && e.status !== 401)) return { phase: 'error', errorCode: codeOf(e) };
      clearSession(tableCode); // the saved session is over: start a new one below
    }
  }

  try {
    const scan = await guestApi.scan(tableCode);
    saveSession(tableCode, { token: scan.sessionToken, pin: scan.joinPin });
    return { phase: 'ready', token: scan.sessionToken, view: await guestApi.session(scan.sessionToken) };
  } catch (e) {
    if (e instanceof ApiError) {
      if (e.code === 'table_not_available') return { phase: 'occupied' };
      if (e.status === 404) return { phase: 'invalid' };
    }
    return { phase: 'error', errorCode: codeOf(e) };
  }
}

// React StrictMode runs effects twice in development: share one in-flight boot per table so we never scan twice
// (the second scan would be refused as "table in use").
const inflight = new Map<string, Promise<BootResult>>();
function bootOnce(tableCode: string): Promise<BootResult> {
  let promise = inflight.get(tableCode);
  if (!promise) {
    promise = boot(tableCode).finally(() => inflight.delete(tableCode));
    inflight.set(tableCode, promise);
  }
  return promise;
}

export function useGuestSession(tableCode: string) {
  const [phase, setPhase] = useState<Phase>('loading');
  const [token, setToken] = useState<string | null>(null);
  const [view, setView] = useState<SessionView | null>(null);
  const [blockingError, setBlockingError] = useState<string | null>(null);
  const [actionError, setActionError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  const apply = useCallback((result: BootResult) => {
    setBlockingError(result.errorCode ?? null);
    setToken(result.token ?? null);
    setView(result.view ?? null);
    setPhase(result.phase);
  }, []);

  useEffect(() => {
    let cancelled = false;
    setPhase('loading');
    void bootOnce(tableCode).then((result) => {
      if (!cancelled) apply(result);
    });
    return () => {
      cancelled = true;
    };
  }, [tableCode, apply]);

  const markEnded = useCallback(() => {
    clearSession(tableCode);
    setPhase('ended');
  }, [tableCode]);

  const refresh = useCallback(async () => {
    if (!token) return;
    try {
      setView(await guestApi.session(token));
    } catch (e) {
      if (e instanceof ApiError && (e.status === 404 || e.status === 401)) markEnded();
    }
  }, [token, markEnded]);

  // Live updates: the server pushes order/invoice/request changes; we re-read the session (the source of truth).
  useEffect(() => {
    if (!token || phase !== 'ready') return;
    let timer: ReturnType<typeof setTimeout> | undefined;
    const schedule = () => {
      if (timer) clearTimeout(timer);
      timer = setTimeout(() => void refresh(), 150);
    };
    const hub = connectGuestHub(
      token,
      (name) => (name === 'sessionEnded' ? markEnded() : schedule()),
      schedule
    );
    const interval = setInterval(() => void refresh(), 30_000); // safety net if the live channel is blocked
    const onVisible = () => {
      if (document.visibilityState === 'visible') schedule();
    };
    document.addEventListener('visibilitychange', onVisible);
    return () => {
      void hub.stop();
      clearInterval(interval);
      document.removeEventListener('visibilitychange', onVisible);
      if (timer) clearTimeout(timer);
    };
  }, [token, phase, refresh, markEnded]);

  /** Runs one guest action, then re-reads the session. Returns true on success. */
  const run = useCallback(
    async (action: (sessionToken: string) => Promise<unknown>): Promise<boolean> => {
      if (!token) return false;
      setBusy(true);
      setActionError(null);
      try {
        await action(token);
        await refresh();
        return true;
      } catch (e) {
        setActionError(codeOf(e));
        await refresh();
        return false;
      } finally {
        setBusy(false);
      }
    },
    [token, refresh]
  );

  const join = useCallback(
    async (pin: string) => {
      setBusy(true);
      setActionError(null);
      try {
        const { sessionToken } = await guestApi.join(tableCode, pin.trim());
        saveSession(tableCode, { token: sessionToken, pin: pin.trim() });
        const sessionView = await guestApi.session(sessionToken);
        setToken(sessionToken);
        setView(sessionView);
        setPhase('ready');
      } catch (e) {
        setActionError(codeOf(e));
      } finally {
        setBusy(false);
      }
    },
    [tableCode]
  );

  const restart = useCallback(() => {
    clearSession(tableCode);
    setToken(null);
    setView(null);
    setPhase('loading');
    void bootOnce(tableCode).then(apply);
  }, [tableCode, apply]);

  return {
    phase, token, view, blockingError, actionError, busy,
    run, join, restart, refresh,
    dismissError: () => setActionError(null)
  };
}
