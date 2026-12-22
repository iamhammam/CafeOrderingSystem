import { useState } from 'react';
import { useI18n } from '../../i18n/I18nProvider';
import { errorText } from '../../i18n/strings';
import { useStaff } from '../StaffContext';
import { useResource } from '../useResource';

function prettyDetails(details: string | null): string {
  if (!details) return '';
  try {
    return JSON.stringify(JSON.parse(details), null, 1).replace(/[{}"]/g, '').trim();
  } catch {
    return details;
  }
}

/** Who did what and when: resets, cancellations, payment confirmations, price/menu/role/assignment changes. */
export function AuditPage() {
  const { t } = useI18n();
  const { ops } = useStaff();
  const [draft, setDraft] = useState({ from: '', to: '', actorId: '', action: '', entityType: '' });
  const [applied, setApplied] = useState(draft);
  const [page, setPage] = useState(1);
  const [open, setOpen] = useState<string | null>(null);
  const users = useResource(() => ops.users(), [ops]);
  const actions = useResource(() => ops.auditActions(), [ops]);
  const result = useResource(() => ops.audit({ ...applied, page, pageSize: 25 }), [ops, applied, page]);

  const data = result.data;
  const pages = data ? Math.max(1, Math.ceil(data.total / data.pageSize)) : 1;
  const set = (key: keyof typeof draft, value: string) => setDraft((d) => ({ ...d, [key]: value }));
  const entityTypes = ['Table', 'Order', 'OrderItem', 'Invoice', 'MenuItem', 'User'];

  return (
    <section>
      <h1>{t.ops.audit.title}</h1>
      <form className="card filters" onSubmit={(e) => { e.preventDefault(); setPage(1); setApplied(draft); }}>
        <label>{t.ops.common.from}<input className="input" type="date" value={draft.from} onChange={(e) => set('from', e.target.value)} /></label>
        <label>{t.ops.common.to}<input className="input" type="date" value={draft.to} onChange={(e) => set('to', e.target.value)} /></label>
        <label>{t.ops.audit.actorFilter}
          <select className="input" value={draft.actorId} onChange={(e) => set('actorId', e.target.value)}>
            <option value="">{t.ops.common.all}</option>
            {(users.data ?? []).map((u) => <option key={u.id} value={u.id}>{u.name}</option>)}
          </select>
        </label>
        <label>{t.ops.audit.actionFilter}
          <select className="input" value={draft.action} onChange={(e) => set('action', e.target.value)}>
            <option value="">{t.ops.common.all}</option>
            {(actions.data ?? []).map((a) => <option key={a} value={a}>{a}</option>)}
          </select>
        </label>
        <label>{t.ops.audit.entityFilter}
          <select className="input" value={draft.entityType} onChange={(e) => set('entityType', e.target.value)}>
            <option value="">{t.ops.common.all}</option>
            {entityTypes.map((e) => <option key={e} value={e}>{e}</option>)}
          </select>
        </label>
        <button type="submit" className="btn btn-primary btn-small">{t.ops.common.apply}</button>
      </form>

      {result.error && <p className="notice notice-error">{errorText(t, result.error)}</p>}
      {data && <p className="muted small">{t.ops.audit.total(data.total)}</p>}

      <div className="card table-scroll">
        <table className="data-table">
          <thead><tr><th>{t.ops.audit.time}</th><th>{t.ops.audit.actor}</th><th>{t.ops.audit.action}</th><th>{t.ops.audit.target}</th><th>{t.ops.audit.details}</th></tr></thead>
          <tbody>
            {(data?.items ?? []).map((row) => (
              <tr key={row.id}>
                <td>{new Date(row.createdAt).toLocaleString()}</td>
                <td>{row.actorName ?? (row.actorType === 'Gateway' ? t.ops.audit.gateway : t.ops.audit.system)}</td>
                <td><code>{row.action}</code></td>
                <td>{row.entityType}</td>
                <td>
                  {row.details ? (
                    <>
                      <button type="button" className="btn btn-ghost btn-small" onClick={() => setOpen(open === row.id ? null : row.id)}>{t.ops.audit.showDetails}</button>
                      {open === row.id && <pre className="details">{prettyDetails(row.details)}</pre>}
                    </>
                  ) : '–'}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
        {data && data.items.length === 0 && <p className="muted">{t.ops.common.empty}</p>}
      </div>

      <div className="row-gap pager">
        <button type="button" className="btn btn-secondary btn-small" disabled={page <= 1} onClick={() => setPage((p) => p - 1)}>{t.ops.common.previous}</button>
        <span className="muted small">{t.ops.common.page(page, pages)}</span>
        <button type="button" className="btn btn-secondary btn-small" disabled={page >= pages} onClick={() => setPage((p) => p + 1)}>{t.ops.common.next}</button>
      </div>
    </section>
  );
}
