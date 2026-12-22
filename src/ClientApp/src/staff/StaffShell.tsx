import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { Navigate, NavLink, Outlet, useLocation } from 'react-router-dom';
import { useAuth } from '../auth/AuthProvider';
import { LanguageToggle, useI18n } from '../i18n/I18nProvider';
import { errorText } from '../i18n/strings';
import { ApiError } from '../lib/api';
import { formatMoney } from '../lib/money';
import { opsApi } from '../lib/opsApi';
import type { UserRole } from '../lib/types';
import { playChime, unlockAudio } from './alerts';
import { ALERT_EVENTS, alertFor, type AlertInfo } from './alertText';
import { StaffContext, type StaffContextValue, type Subscriber } from './StaffContext';
import { UNAUTHORIZED_EVENT } from './useResource';
import { useStaffHub } from './useStaffHub';

interface AlertEntry extends AlertInfo { id: number; at: number }
interface Toast { text: string; error: boolean }

const NAV: { to: string; key: 'kitchen' | 'floor' | 'dashboard' | 'menu' | 'tables' | 'users' | 'audit' | 'qr'; roles: UserRole[] }[] = [
  { to: '/kitchen', key: 'kitchen', roles: ['Barista', 'Staff', 'Manager'] },
  { to: '/floor', key: 'floor', roles: ['Staff', 'Manager'] },
  { to: '/manager', key: 'dashboard', roles: ['Manager'] },
  { to: '/manager/menu', key: 'menu', roles: ['Manager'] },
  { to: '/manager/tables', key: 'tables', roles: ['Manager'] },
  { to: '/manager/users', key: 'users', roles: ['Manager'] },
  { to: '/manager/audit', key: 'audit', roles: ['Manager'] },
  { to: '/manager/qr', key: 'qr', roles: ['Manager'] }
];

/** Signed-in area: header, role-based navigation, one live connection, alerts and a place for action feedback. */
export function StaffShell() {
  const { auth } = useAuth();
  const location = useLocation();
  if (!auth) return <Navigate to={`/staff/login?next=${encodeURIComponent(location.pathname)}`} replace />;
  return <ShellInner />;
}

function ShellInner() {
  const { auth, logout } = useAuth();
  const { t, lang } = useI18n();
  const user = auth!.user;
  const token = auth!.token;

  const ops = useMemo(() => opsApi(token), [token]);
  const listeners = useRef(new Set<Subscriber>());
  const [alerts, setAlerts] = useState<AlertEntry[]>([]);
  const [alertsOpen, setAlertsOpen] = useState(false);
  const [toast, setToast] = useState<Toast | null>(null);
  const [soundOn, setSoundOn] = useState(() => {
    try { return window.localStorage.getItem('cafe.sound') !== 'off'; } catch { return true; }
  });
  const soundRef = useRef(soundOn);
  soundRef.current = soundOn;
  const sequence = useRef(0);

  useEffect(() => {
    const unlock = () => unlockAudio();
    window.addEventListener('pointerdown', unlock, { once: true });
    const expired = () => logout();
    window.addEventListener(UNAUTHORIZED_EVENT, expired);
    return () => {
      window.removeEventListener('pointerdown', unlock);
      window.removeEventListener(UNAUTHORIZED_EVENT, expired);
    };
  }, [logout]);

  useEffect(() => {
    if (!toast) return;
    const timer = setTimeout(() => setToast(null), 4000);
    return () => clearTimeout(timer);
  }, [toast]);

  const stringsRef = useRef({ t, lang });
  stringsRef.current = { t, lang };

  const onEvent = useCallback((name: string, payload: Record<string, unknown>) => {
    listeners.current.forEach((listener) => listener(name, payload));
    if (!(ALERT_EVENTS as readonly string[]).includes(name)) return;
    const { t: strings, lang: language } = stringsRef.current;
    const info = alertFor(name, payload, strings, (amount) => formatMoney(amount, 'JOD', language));
    if (!info) return;
    setAlerts((current) => [{ ...info, id: ++sequence.current, at: Date.now() }, ...current].slice(0, 30));
    setToast({ text: info.text, error: info.tone === 'danger' });
    if (soundRef.current) playChime();
  }, []);

  const status = useStaffHub(token, onEvent);

  const subscribe = useCallback((listener: Subscriber) => {
    listeners.current.add(listener);
    return () => { listeners.current.delete(listener); };
  }, []);

  const run = useCallback(async (action: () => Promise<unknown>, successText?: string) => {
    try {
      await action();
      if (successText) setToast({ text: successText, error: false });
      return true;
    } catch (e) {
      if (e instanceof ApiError && e.status === 401) window.dispatchEvent(new Event(UNAUTHORIZED_EVENT));
      setToast({ text: errorText(stringsRef.current.t, e instanceof ApiError ? e.code : 'network'), error: true });
      return false;
    }
  }, []);

  const context = useMemo<StaffContextValue>(() => ({ user, ops, run, subscribe }), [user, ops, run, subscribe]);

  const toggleSound = () => {
    const next = !soundOn;
    setSoundOn(next);
    try { window.localStorage.setItem('cafe.sound', next ? 'on' : 'off'); } catch { /* ignore */ }
    if (next) { unlockAudio(); playChime(); }
  };

  return (
    <StaffContext.Provider value={context}>
      <div className="staff-shell">
        <header className="staff-header no-print">
          <div className="staff-brand">
            <strong>{t.appName}</strong>
            <span className={`dot dot-${status}`} title={t.ops.connection[status]} />
            <span className="muted small">{t.ops.connection[status]}</span>
          </div>
          <nav className="staff-nav" aria-label="Main">
            {NAV.filter((item) => item.roles.includes(user.role)).map((item) => (
              <NavLink key={item.to} to={item.to} end={item.to === '/manager'} className={({ isActive }) => `staff-link ${isActive ? 'is-active' : ''}`}>
                {t.ops.nav[item.key]}
              </NavLink>
            ))}
          </nav>
          <div className="row-gap">
            <button type="button" className="btn btn-ghost btn-small" onClick={() => setAlertsOpen((v) => !v)} aria-expanded={alertsOpen}>
              🔔 {alerts.length > 0 && <span className="badge">{alerts.length}</span>}
            </button>
            <button type="button" className="btn btn-ghost btn-small" onClick={toggleSound} aria-pressed={soundOn}>{soundOn ? '🔊' : '🔇'}</button>
            <LanguageToggle />
            <span className="muted small">{user.name} · {t.ops.labels.roles[user.role]}</span>
            <button type="button" className="btn btn-ghost btn-small" onClick={logout}>{t.staff.signOut}</button>
          </div>
        </header>

        {alertsOpen && (
          <section className="alerts-panel no-print" aria-label={t.ops.alerts.title}>
            <div className="row">
              <strong>{t.ops.alerts.title}</strong>
              <button type="button" className="btn btn-ghost btn-small" onClick={() => setAlerts([])}>{t.ops.alerts.clear}</button>
            </div>
            {alerts.length === 0 ? <p className="muted">{t.ops.alerts.none}</p> : (
              <ul className="plain-list">
                {alerts.map((a) => (
                  <li key={a.id} className={`alert-item tone-${a.tone}`}>
                    <span>{a.text}</span>
                    <span className="muted small">{new Date(a.at).toLocaleTimeString()}</span>
                  </li>
                ))}
              </ul>
            )}
          </section>
        )}

        {toast && <div className={`toast ${toast.error ? 'toast-error' : ''} no-print`} role="status">{toast.text}</div>}

        <main className="page page-wide staff-main">
          <Outlet />
        </main>
      </div>
    </StaffContext.Provider>
  );
}
