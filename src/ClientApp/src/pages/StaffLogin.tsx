import { useState, type FormEvent } from 'react';
import { Navigate, useNavigate, useSearchParams } from 'react-router-dom';
import { useAuth } from '../auth/AuthProvider';
import { LanguageToggle, useI18n } from '../i18n/I18nProvider';
import { errorText } from '../i18n/strings';
import { ApiError } from '../lib/api';
import { safeNext } from '../lib/navigation';

export function StaffLogin() {
  const { t } = useI18n();
  const { auth, login } = useAuth();
  const navigate = useNavigate();
  const [params] = useSearchParams();
  const [username, setUsername] = useState('');
  const [password, setPassword] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const next = safeNext(params.get('next'), '/staff');

  if (auth) return <Navigate to={next} replace />;

  const submit = async (e: FormEvent) => {
    e.preventDefault();
    setBusy(true);
    setError(null);
    try {
      await login(username.trim(), password);
      navigate(next, { replace: true });
    } catch (err) {
      setError(err instanceof ApiError ? err.code : 'network');
    } finally {
      setBusy(false);
    }
  };

  return (
    <main className="page page-centered">
      <div className="topbar topbar-plain"><LanguageToggle /></div>
      <form className="card centered-card stack" onSubmit={(e) => void submit(e)}>
        <h1>{t.staff.loginTitle}</h1>
        <label className="label" htmlFor="username">{t.staff.username}</label>
        <input id="username" className="input" autoComplete="username" value={username} maxLength={50} onChange={(e) => setUsername(e.target.value)} />
        <label className="label" htmlFor="password">{t.staff.password}</label>
        <input id="password" className="input" type="password" autoComplete="current-password" value={password} maxLength={200} onChange={(e) => setPassword(e.target.value)} />
        {error && <p className="notice notice-error" role="alert">{errorText(t, error)}</p>}
        <button type="submit" className="btn btn-primary btn-wide" disabled={busy || !username.trim() || !password}>
          {busy ? t.staff.signingIn : t.staff.signIn}
        </button>
      </form>
    </main>
  );
}