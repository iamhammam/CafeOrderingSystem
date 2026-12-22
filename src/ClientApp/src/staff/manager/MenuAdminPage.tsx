import { useMemo, useState } from 'react';
import { useI18n } from '../../i18n/I18nProvider';
import { errorText } from '../../i18n/strings';
import { formatMoney } from '../../lib/money';
import type { MenuItem } from '../../lib/types';
import { useStaff } from '../StaffContext';
import { useResource } from '../useResource';

function PriceEditor({ item, onSave }: { item: MenuItem; onSave: (price: number) => Promise<boolean> }) {
  const { t, lang } = useI18n();
  const priceVal = typeof item.price === 'number' ? item.price : 0;
  const [value, setValue] = useState(priceVal.toFixed(3));
  const [saving, setSaving] = useState(false);
  const parsed = Number(value);
  const valid = Number.isFinite(parsed) && parsed > 0 && parsed <= 1000 && /^\d+(\.\d{1,3})?$/.test(value);
  const changed = valid && Math.round(parsed * 1000) !== Math.round(priceVal * 1000);
  return (
    <span className="row-gap">
      <input className="input input-price" inputMode="decimal" value={value} onChange={(e) => setValue(e.target.value)} aria-label={formatMoney(priceVal, 'JOD', lang)} />
      <button type="button" className="btn btn-secondary btn-small" disabled={!changed || saving} onClick={async () => {
        setSaving(true);
        try {
          await onSave(parsed);
        } finally {
          setSaving(false);
        }
      }}>{t.ops.common.save}</button>
    </span>
  );
}

function NameEditor({ item, onSave }: { item: MenuItem; onSave: (name: string) => Promise<boolean> }) {
  const { t } = useI18n();
  const [value, setValue] = useState(item.name ?? '');
  const [saving, setSaving] = useState(false);
  const changed = value.trim() !== '' && value !== (item.name ?? '');
  return (
    <span className="row-gap">
      <input className="input" value={value} maxLength={100} onChange={(e) => setValue(e.target.value)} aria-label={t.ops.menu.name} />
      <button type="button" className="btn btn-secondary btn-small" disabled={!changed || saving} onClick={async () => {
        setSaving(true);
        try {
          await onSave(value.trim());
        } finally {
          setSaving(false);
        }
      }}>{t.ops.common.save}</button>
    </span>
  );
}

function DiscountEditor({ item, onSave }: { item: MenuItem; onSave: (discountPercent: number) => Promise<boolean> }) {
  const { t } = useI18n();
  const currentDiscount = typeof item.discountPercent === 'number' ? item.discountPercent : 0;
  const [value, setValue] = useState(currentDiscount.toString());
  const [saving, setSaving] = useState(false);
  const parsed = Number(value);
  const valid = Number.isFinite(parsed) && parsed >= 0 && parsed <= 100 && /^\d+(\.\d{1,2})?$/.test(value);
  const changed = valid && parsed !== currentDiscount;
  return (
    <span className="row-gap">
      <input className="input" inputMode="decimal" value={value} onChange={(e) => setValue(e.target.value)} aria-label={`${currentDiscount} %`} />
      <button type="button" className="btn btn-secondary btn-small" disabled={!changed || saving} onClick={async () => {
        setSaving(true);
        try {
          await onSave(parsed);
        } finally {
          setSaving(false);
        }
      }}>{t.ops.common.apply}</button>
    </span>
  );
}

function PhotoUploader({ item, onUpload }: { item: MenuItem; onUpload: (file: File) => Promise<void> }) {
  const { t } = useI18n();
  const [file, setFile] = useState<File | null>(null);
  const [uploading, setUploading] = useState(false);
  return (
    <span className="row-gap" style={{ alignItems: 'center' }}>
      {item.imageUrl ? (
        <img src={item.imageUrl} alt={item.name} className="menu-item-thumb" />
      ) : (
        <span className="muted small">{t.ops.menu.photo}</span>
      )}
      <label className="btn btn-secondary btn-small" style={{ display: 'flex', alignItems: 'center', gap: '0.5rem', cursor: 'pointer' }}>
        {t.ops.menu.uploadPhoto}
        <input type="file" accept="image/*" className="sr-only" onChange={(e) => {
          const f = e.target.files?.[0] ?? null;
          setFile(f);
        }} />
      </label>
      {file && (
        <button type="button" className="btn btn-primary btn-small" disabled={uploading} onClick={async () => {
          if (!file) return;
          setUploading(true);
          try {
            await onUpload(file);
            setFile(null);
          } finally {
            setUploading(false);
          }
        }}>{t.ops.common.save}</button>
      )}
    </span>
  );
}

export function MenuAdminPage() {
  const { t } = useI18n();
  const { ops, run } = useStaff();
  const menu = useResource(() => ops.menu(), [ops]);
  const [form, setForm] = useState({ name: '', category: '', price: '', prep: '3' });

  const groups = useMemo(() => {
    const map = new Map<string, MenuItem[]>();
    for (const item of menu.data ?? []) map.set(item.category, [...(map.get(item.category) ?? []), item]);
    return [...map.entries()];
  }, [menu.data]);

  const formPrice = Number(form.price);
  const formValid = form.name.trim() !== '' && form.category.trim() !== '' && /^\d+(\.\d{1,3})?$/.test(form.price) && formPrice > 0
    && Number.isInteger(Number(form.prep)) && Number(form.prep) >= 0;

  const create = async () => {
    const ok = await run(() => ops.createMenuItem({ name: form.name.trim(), category: form.category.trim(), price: formPrice, prepTimeMinutes: Number(form.prep) }), t.ops.menu.saved);
    if (ok) {
      setForm({ name: '', category: form.category, price: '', prep: form.prep });
      await menu.reload();
    }
  };

  return (
    <section>
      <h1>{t.ops.menu.title}</h1>
      {menu.error && <p className="notice notice-error">{errorText(t, menu.error)}</p>}

      <form className="card filters" onSubmit={(e) => { e.preventDefault(); void create(); }}>
        <strong>{t.ops.menu.newItem}</strong>
        <label>{t.ops.common.name}<input className="input" value={form.name} maxLength={100} onChange={(e) => setForm({ ...form, name: e.target.value })} /></label>
        <label>{t.ops.menu.category}<input className="input" value={form.category} maxLength={50} list="categories" onChange={(e) => setForm({ ...form, category: e.target.value })} /></label>
        <datalist id="categories">{groups.map(([category]) => <option key={category} value={category} />)}</datalist>
        <label>{t.ops.menu.price}<input className="input" inputMode="decimal" value={form.price} onChange={(e) => setForm({ ...form, price: e.target.value })} /></label>
        <label>{t.ops.menu.prep}<input className="input" inputMode="numeric" value={form.prep} onChange={(e) => setForm({ ...form, prep: e.target.value })} /></label>
        <button type="submit" className="btn btn-primary btn-small" disabled={!formValid}>{t.ops.common.add}</button>
      </form>

      {groups.map(([category, items]) => (
        <section key={category} className="card">
          <h2>{category}</h2>
          <ul className="plain-list admin-list">
            {items.map((item) => (
              <li key={item.id}>
                <div className="admin-item-row">
                  <span className={item.isAvailable ? '' : 'is-cancelled'}>{item.name}</span>
                  <span className="row-gap admin-actions">
                    <NameEditor item={item} onSave={async (name) => {
                      const ok = await run(() => ops.changeName(item.id, name), t.ops.menu.saved);
                      if (ok) await menu.reload();
                      return ok;
                    }} />
                    <PriceEditor key={`${item.id}-${item.price}`} item={item} onSave={async (price) => {
                      const ok = await run(() => ops.setPrice(item.id, price), t.ops.menu.saved);
                      if (ok) await menu.reload();
                      return ok;
                    }} />
                    <DiscountEditor item={item} onSave={async (discountPercent) => {
                      const ok = await run(() => ops.setDiscount(item.id, discountPercent), t.ops.menu.discountApplied);
                      if (ok) await menu.reload();
                      return ok;
                    }} />
                    <PhotoUploader item={item} onUpload={async (file) => {
                      await run(() => ops.uploadPhoto(item.id, file), t.ops.menu.saved);
                      await menu.reload();
                    }} />
                    <button
                      type="button"
                      className={`btn btn-small ${item.isAvailable ? 'btn-secondary' : 'btn-done'}`}
                      onClick={async () => { if (await run(() => ops.setAvailability(item.id, !item.isAvailable))) await menu.reload(); }}
                    >
                      {item.isAvailable ? t.ops.kitchen.available : t.ops.kitchen.soldOut}
                    </button>
                  </span>
                </div>
              </li>
            ))}
          </ul>
        </section>
      ))}
    </section>
  );
}
