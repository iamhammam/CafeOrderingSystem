import { useCallback, useEffect, useState } from 'react';
import { useNavigate, useSearchParams } from 'react-router-dom';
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

async function bootFromQr(tableCode: string, navigate: ReturnType<typeof useNavigate>): Promise<BootResult> {
  const saved = loadSession(tableCode);
  if (saved) {
    try {
      return { phase: 'ready', token: saved.token, view: await guestApi.session(saved.token) };
    } catch (e) {
      if (!(e instanceof ApiError) || (e.status !== 404 && e.status !== 401)) return { phase: 'error', errorCode: codeOf(e) };
      clearSession(tableCode); // the saved session is over: start a new one below
    }
  }

  // Call the redirect endpoint which handles the static QR flow:
  // - Available table: creates new session, returns sessionToken + redirect URL to /s/{token}
  // - Occupied table: returns 409 with joinPin (for companion to join)
  // - Other states: returns 410 (session ended, can't reuse QR)
  try {
    const redirect = await guestApi.redirect(tableCode);
    // If we get a session token, navigate to the session URL
    if (redirect.sessionToken) {
      saveSession(tableCode, { token: redirect.sessionToken, pin: redirect.joinPin });
      navigate(`/s/${redirect.sessionToken}`, { replace: true });
      return { phase: 'ready', token: redirect.sessionToken, view: await guestApi.session(redirect.sessionToken) };
    }
    // Occupied - need PIN to join
    return { phase: 'occupied' };
  } catch (e) {
    if (e instanceof ApiError) {
      if (e.status === 409) return { phase: 'occupied' }; // Occupied, needs PIN
      if (e.status === 410) return { phase: 'ended' }; // Session ended, QR expired
      if (e.status === 404) return { phase: 'invalid' };
    }
    return { phase: 'error', errorCode: codeOf(e) };
  }
}

async function bootFromSessionUrl(sessionToken: string): Promise<BootResult> {
  try {
    const view = await guestApi.session(sessionToken);
    return { phase: 'ready', token: sessionToken, view };
  } catch (e) {
    if (e instanceof ApiError) {
      if (e.status === 404 || e.status === 401) return { phase: 'ended' }; // Session ended/expired
      if (e.status === 409) return { phase: 'occupied' };
    }
    return { phase: 'error', errorCode: codeOf(e) };
  }
}

// React StrictMode runs effects twice in development: share one in-flight boot per table so we never scan twice
// (the second scan would be refused as "table in use").
const inflight = new Map<string, Promise<BootResult>>();
function bootOnce(tableCode: string, navigate: ReturnType<typeof useNavigate>): Promise<BootResult> {
  const key = `qr:${tableCode}`;
  let promise = inflight.get(key);
  if (!promise) {
    promise = bootFromQr(tableCode, navigate).finally(() => inflight.delete(key));
    inflight.set(key, promise);
  }
  return promise;
}

const inflightSession = new Map<string, Promise<BootResult>>();
function bootOnceSession(sessionToken: string): Promise<BootResult> {
  const key = `session:${sessionToken}`;
  let promise = inflightSession.get(key);
  if (!promise) {
    promise = bootFromSessionUrl(sessionToken).finally(() => inflightSession.delete(key));
    inflightSession.set(key, promise);
  }
  return promise;
}

export function useGuestSession(tableCode: string, sessionToken: string) {
  const navigate = useNavigate();
  const [searchParams] = useSearchParams();
  const urlPin = searchParams.get('pin') ?? undefined;

  const isSessionUrl = !!sessionToken;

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

    if (isSessionUrl) {
      void bootOnceSession(sessionToken).then((result) => {
        if (!cancelled) apply(result);
      });
    } else {
      void bootOnce(tableCode, navigate).then((result) => {
        if (!cancelled) apply(result);
      });
    }

    return () => {
      cancelled = true;
    };
  }, [tableCode, sessionToken, isSessionUrl, navigate, apply]);

  const markEnded = useCallback(() => {
    if (tableCode) clearSession(tableCode);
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
        // Navigate to the session URL after joining
        navigate(`/s/${sessionToken}`, { replace: true });
      } catch (e) {
        setActionError(codeOf(e));
      } finally {
        setBusy(false);
      }
    },
    [tableCode, navigate]
  );

  const restart = useCallback(() => {
    if (tableCode) clearSession(tableCode);
    setToken(null);
    setView(null);
    setPhase('loading');
    if (tableCode) {
      void bootOnce(tableCode, navigate).then(apply);
    } else {
      // If no tableCode (on session URL), we can't restart - redirect to home or show ended state
      setPhase('ended');
    }
  }, [tableCode, navigate, apply]);

  return {
    phase, token, view, blockingError, actionError, busy,
    run, join, restart, refresh,
    dismissError: () => setActionError(null)
  };
}
