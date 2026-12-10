import { useI18n } from '../../i18n/I18nProvider';
import type { ServiceRequest, ServiceRequestType } from '../../lib/types';

type QuickType = Exclude<ServiceRequestType, 'Other'>;
const TYPES: QuickType[] = ['CallStaff', 'Water', 'Napkins'];

interface Props {
  requests: ServiceRequest[];
  busy: boolean;
  onRequest: (type: QuickType) => void;
}

/** Digital pager: one tap tells the table's waiter what the guest needs, without placing an order. */
export function ServiceBar({ requests, busy, onRequest }: Props) {
  const { t } = useI18n();
  const open = (type: QuickType) =>
    requests.find((r) => r.type === type && (r.status === 'Pending' || r.status === 'Acknowledged'));

  return (
    <section className="service-bar" aria-label={t.service.title}>
      <span className="service-title">{t.service.title}</span>
      <div className="service-buttons">
        {TYPES.map((type) => {
          const current = open(type);
          return (
            <button
              key={type}
              type="button"
              className={`btn btn-small ${current ? 'btn-done' : 'btn-secondary'}`}
              disabled={busy || current !== undefined}
              onClick={() => onRequest(type)}
            >
              {current ? (current.status === 'Acknowledged' ? t.service.onTheWay : t.service.requested) : t.service.types[type]}
            </button>
          );
        })}
      </div>
    </section>
  );
}
