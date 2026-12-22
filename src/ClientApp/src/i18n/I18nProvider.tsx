import { createContext, useCallback, useContext, useEffect, useMemo, useState, type ReactNode } from 'react';
import type { Lang } from '../lib/money';
import { ar, en, type Strings } from './strings';

const KEY = 'cafe.lang';

function initialLang(): Lang {
  try {
    const saved = window.localStorage.getItem(KEY);
    if (saved === 'ar' || saved === 'en') return saved;
  } catch {
    // storage blocked: fall through
  }
  return navigator.language?.toLowerCase().startsWith('ar') ? 'ar' : 'en';
}

interface I18n {
  lang: Lang;
  t: Strings;
  toggle: () => void;
}

const Context = createContext<I18n | null>(null);

export function I18nProvider({ children }: { children: ReactNode }) {
  const [lang, setLang] = useState<Lang>(initialLang);

  useEffect(() => {
    document.documentElement.lang = lang;
    document.documentElement.dir = lang === 'ar' ? 'rtl' : 'ltr';
    try {
      window.localStorage.setItem(KEY, lang);
    } catch {
      // ignore
    }
  }, [lang]);

  const toggle = useCallback(() => setLang((l) => (l === 'ar' ? 'en' : 'ar')), []);
  const value = useMemo<I18n>(() => ({ lang, t: lang === 'ar' ? ar : en, toggle }), [lang, toggle]);
  return <Context.Provider value={value}>{children}</Context.Provider>;
}

export function useI18n(): I18n {
  const value = useContext(Context);
  if (!value) throw new Error('useI18n must be used inside <I18nProvider>');
  return value;
}

export function LanguageToggle() {
  const { t, toggle } = useI18n();
  return (
    <button type="button" className="btn btn-ghost btn-small" onClick={toggle}>
      {t.switchLanguage}
    </button>
  );
}
