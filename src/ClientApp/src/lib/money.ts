export type Lang = 'en' | 'ar';

const ARABIC_CURRENCY: Record<string, string> = { JOD: 'د.أ' };

/** JOD has 3 decimals (fils). The server computes every amount; this only formats it. */
export function formatMoney(amount: number, currency: string, lang: Lang): string {
  const rounded = Math.round(amount * 1000) / 1000;
  const text = rounded.toFixed(3);
  return lang === 'ar' ? `${text} ${ARABIC_CURRENCY[currency] ?? currency}` : `${text} ${currency}`;
}
