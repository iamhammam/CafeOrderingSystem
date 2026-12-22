import { useState } from 'react';
import { Link } from 'react-router-dom';
import { useI18n } from '../../i18n/I18nProvider';
import { errorText } from '../../i18n/strings';
import { useStaff } from '../StaffContext';
import { useResource } from '../useResource';

export function TablesAdminPage() {
  const { t } = useI18n();
  const { ops, run } = useStaff();
  const tables = useResource(() => ops.adminTables(), [ops]);
  const users = useResource(() => ops.users(), [ops]);

  const assignable = (users.data ?? []).filter((u) => u.isActive && u.role !== 'Barista');
  const [zone, setZone] = useState('');
  const [number, setNumber] = useState('');

  const numberValid = (n: string) => n === '' || (/^\d+$/.test(n) && Number(n) >= 1 && Number(n) <= 9999);

  const create = async () => {
    const ok = await run(() => ops.createTable(zone.trim(), number ? Number(number) : undefined), t.ops.common.done);
    if (ok) {
      setNumber('');
      await tables.reload();
    }
  };

  const disableTable = async (id: string) => {
    if (await run(() => ops.disableTable(id), t.ops.common.done)) await tables.reload();
  };

  const enableTable = async (id: string) => {
    if (await run(() => ops.enableTable(id), t.ops.common.done)) await tables.reload();
  };

  const deleteTable = async (id: string, tableNumber: number) => {
    if (!window.confirm(t.ops.tables.confirmDelete(tableNumber))) return;
    const ok = await run(() => ops.deleteTable(id), t.ops.tables.deleted);
    if (ok) await tables.reload();
  };

  const forceStopTable = async (id: string, tableNumber: number) => {
    if (!window.confirm(t.ops.tables.confirmForceStop(tableNumber))) return;
    const ok = await run(() => ops.forceStopTable(id), t.ops.common.done);
    if (ok) await tables.reload();
  };

  return (
    <section>
      <div className="row">
        <h1>{t.ops.tables.title}</h1>
        <Link className="btn btn-secondary btn-small" to="/manager/qr">{t.ops.tables.qr}</Link>
      </div>
      {tables.error && <p className="notice notice-error">{errorText(t, tables.error)}</p>}

      <form className="card filters" onSubmit={(e) => { e.preventDefault(); void create(); }}>
        <strong>{t.ops.tables.newTable}</strong>
        <label>{t.ops.tables.zone}<input className="input" value={zone} maxLength={50} onChange={(e) => setZone(e.target.value)} /></label>
        <label>{t.ops.tables.number}<input className="input" inputMode="numeric" value={number} onChange={(e) => setNumber(e.target.value)} /></label>
        <button type="submit" className="btn btn-primary btn-small" disabled={!zone.trim() || !numberValid(number)}>{t.ops.common.add}</button>
      </form>

      <div className="card table-scroll">
        <table className="data-table">
          <thead><tr><th>#</th><th>{t.ops.tables.zone}</th><th>{t.ops.floor.status}</th><th>{t.ops.tables.assigned}</th><th>{t.ops.tables.actions}</th></tr></thead>
          <tbody>
            {(tables.data ?? []).map((table) => (
              <tr key={table.id}>
                <td><strong>{table.tableNumber}</strong></td>
                <td>{table.zone}</td>
                <td className={table.isDisabled ? 'disabled' : ''}>
                  {table.isDisabled ? t.ops.tables.disabled : t.ops.labels.tableStatus[table.status]}
                </td>
                <td>
                  <select
                    className="input"
                    value={table.assignedStaffId ?? ''}
                    onChange={async (e) => {
                      const staffId = e.target.value || null;
                      if (await run(() => ops.assignStaff(table.id, staffId), t.ops.common.done)) await tables.reload();
                    }}
                  >
                    <option value="">{t.ops.tables.none}</option>
                    {assignable.map((u) => <option key={u.id} value={u.id}>{u.name}</option>)}
                  </select>
                </td>
                <td className="actions">
                  {table.isDisabled ? (
                    <button className="btn btn-primary btn-small" onClick={() => void enableTable(table.id)}>{t.ops.tables.enable}</button>
                  ) : (
                    <>
                      <button className="btn btn-warning btn-small" onClick={() => void disableTable(table.id)}>{t.ops.tables.disable}</button>
                      {table.status !== 'Available' && (
                        <button className="btn btn-danger btn-small" onClick={() => void forceStopTable(table.id, table.tableNumber)} title={t.ops.tables.forceStop}>
                          {t.ops.tables.forceStop}
                        </button>
                      )}
                      <button className="btn btn-danger btn-small" onClick={() => void deleteTable(table.id, table.tableNumber)}>{t.ops.tables.delete}</button>
                    </>
                  )}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </section>
  );
}
