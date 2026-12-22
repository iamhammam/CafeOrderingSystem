import { useState } from 'react';
import { useI18n } from '../../i18n/I18nProvider';
import { errorText } from '../../i18n/strings';
import type { UserRole } from '../../lib/types';
import { useStaff } from '../StaffContext';
import { useResource } from '../useResource';

const ROLES: UserRole[] = ['Barista', 'Staff', 'Manager'];

function PasswordReset({ onSubmit }: { onSubmit: (password: string) => Promise<boolean> }) {
  const { t } = useI18n();
  const [open, setOpen] = useState(false);
  const [password, setPassword] = useState('');
  if (!open) return <button type="button" className="btn btn-ghost btn-small" onClick={() => setOpen(true)}>{t.ops.users.resetPassword}</button>;
  return (
    <form className="row-gap" onSubmit={async (e) => {
      e.preventDefault();
      if (await onSubmit(password)) { setOpen(false); setPassword(''); }
    }}>
      <input className="input" type="password" autoComplete="new-password" placeholder={t.ops.users.newPassword} value={password} onChange={(e) => setPassword(e.target.value)} />
      <button type="submit" className="btn btn-primary btn-small" disabled={password.length < 10}>{t.ops.common.save}</button>
      <button type="button" className="btn btn-ghost btn-small" onClick={() => setOpen(false)}>{t.ops.common.cancel}</button>
    </form>
  );
}

export function UsersAdminPage() {
  const { t } = useI18n();
  const { ops, user: me, run } = useStaff();
  const users = useResource(() => ops.users(), [ops]);
  const [form, setForm] = useState({ name: '', role: 'Staff' as UserRole, username: '', password: '' });
  const formValid = form.name.trim() !== '' && /^[a-zA-Z0-9._-]{3,50}$/.test(form.username.trim()) && form.password.length >= 10;

  const create = async () => {
    const ok = await run(() => ops.createUser({ name: form.name.trim(), role: form.role, username: form.username.trim(), password: form.password }), t.ops.common.done);
    if (ok) {
      setForm({ name: '', role: form.role, username: '', password: '' });
      await users.reload();
    }
  };

  return (
    <section>
      <h1>{t.ops.users.title}</h1>
      {users.error && <p className="notice notice-error">{errorText(t, users.error)}</p>}

      <form className="card filters" onSubmit={(e) => { e.preventDefault(); void create(); }}>
        <strong>{t.ops.users.newUser}</strong>
        <label>{t.ops.common.name}<input className="input" value={form.name} maxLength={100} onChange={(e) => setForm({ ...form, name: e.target.value })} /></label>
        <label>{t.ops.users.role}
          <select className="input" value={form.role} onChange={(e) => setForm({ ...form, role: e.target.value as UserRole })}>
            {ROLES.map((r) => <option key={r} value={r}>{t.ops.labels.roles[r]}</option>)}
          </select>
        </label>
        <label>{t.ops.users.username}<input className="input" autoComplete="off" value={form.username} maxLength={50} onChange={(e) => setForm({ ...form, username: e.target.value })} /></label>
        <label>{t.ops.users.password}<input className="input" type="password" autoComplete="new-password" value={form.password} onChange={(e) => setForm({ ...form, password: e.target.value })} /></label>
        <button type="submit" className="btn btn-primary btn-small" disabled={!formValid}>{t.ops.common.add}</button>
      </form>

      <div className="card table-scroll">
        <table className="data-table">
          <thead><tr><th>{t.ops.common.name}</th><th>{t.ops.users.username}</th><th>{t.ops.users.role}</th><th>{t.ops.users.active}</th><th /></tr></thead>
          <tbody>
            {(users.data ?? []).map((u) => {
              const self = u.id === me.id;
              return (
                <tr key={u.id} className={u.isActive ? '' : 'is-cancelled'}>
                  <td>{u.name} {self && <span className="muted small">{t.ops.users.you}</span>}</td>
                  <td><code>{u.username ?? '–'}</code></td>
                  <td>
                    <select className="input" value={u.role} disabled={self} onChange={async (e) => {
                      if (await run(() => ops.setRole(u.id, e.target.value as UserRole), t.ops.common.done)) await users.reload();
                    }}>
                      {ROLES.map((r) => <option key={r} value={r}>{t.ops.labels.roles[r]}</option>)}
                    </select>
                  </td>
                  <td>
                    <input type="checkbox" checked={u.isActive} disabled={self} aria-label={t.ops.users.active} onChange={async (e) => {
                      if (await run(() => ops.setActive(u.id, e.target.checked), t.ops.common.done)) await users.reload();
                    }} />
                  </td>
                  <td>{u.username && <PasswordReset onSubmit={(password) => run(() => ops.resetPassword(u.id, password), t.ops.common.done)} />}</td>
                </tr>
              );
            })}
          </tbody>
        </table>
      </div>
    </section>
  );
}
