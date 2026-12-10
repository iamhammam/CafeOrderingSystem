import { Link } from 'react-router-dom';
import { LanguageToggle, useI18n } from '../i18n/I18nProvider';

export function Home() {
  const { t } = useI18n();
  return (
    <main className="page page-centered">
      <div className="topbar topbar-plain"><LanguageToggle /></div>
      <div className="card centered-card">
        <h1>{t.home.title}</h1>
        <p>{t.home.body}</p>
        <Link className="btn btn-ghost" to="/staff/login">{t.home.staffLogin}</Link>
      </div>
    </main>
  );
}
