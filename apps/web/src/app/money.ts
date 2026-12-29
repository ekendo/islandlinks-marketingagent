import { sellReadyCurrencies } from './currency-scales.ts';

export const numberLocale = (locale: string) => locale === 'ar' ? 'ar-u-nu-arab' : locale;

function formatter(locale: string, currency: string) {
  if (!/^[A-Z]{3}$/.test(currency)) throw new RangeError('Invalid currency code');
  const precision = sellReadyCurrencies.get(currency);
  return new Intl.NumberFormat(numberLocale(locale), { style: 'currency', currency,
    minimumFractionDigits: precision, maximumFractionDigits: precision });
}

export function moneyInput(value: number | null, locale: string, currency: string): string {
  if (value === null) return '';
  const digits = formatter(locale, currency).resolvedOptions().maximumFractionDigits!;
  const magnitude = BigInt(Math.abs(value));
  const scale = 10n ** BigInt(digits);
  const decimal = new Intl.NumberFormat(numberLocale(locale)).formatToParts(1.1).find(p => p.type === 'decimal')!.value;
  const fraction = (magnitude % scale).toString().padStart(digits, '0');
  return `${value < 0 ? '-' : ''}${magnitude / scale}${digits ? decimal + fraction : ''}`;
}

export function parseMoney(value: string, locale: string, currency: string): number {
  const digits = formatter(locale, currency).resolvedOptions().maximumFractionDigits!;
  const plain = new Intl.NumberFormat(numberLocale(locale), { useGrouping: false });
  const decimal = plain.formatToParts(1.1).find(p => p.type === 'decimal')!.value;
  const aliases = new Map(Array.from({length: 10}, (_, digit) => [plain.format(digit), String(digit)]));
  const normalized = [...value.trim()].map(char => aliases.get(char) ?? char).join('');
  const [whole, fraction = '', ...extra] = normalized.split(decimal);
  if (extra.length || !/^\d+$/.test(whole) || !/^\d*$/.test(fraction) ||
      fraction.length > digits || (digits === 0 && normalized.includes(decimal)) || whole.length > 16)
    throw new RangeError('Invalid major-unit amount');
  const minor = BigInt(whole + fraction.padEnd(digits, '0'));
  if (minor > BigInt(Number.MAX_SAFE_INTEGER)) throw new RangeError('Amount exceeds the safe range');
  return Number(minor);
}

export function displayMoney(value: number, locale: string, currency: string): string {
  const format = formatter(locale, currency);
  const digits = format.resolvedOptions().maximumFractionDigits!;
  const scale = 10n ** BigInt(digits);
  const magnitude = BigInt(Math.abs(value));
  const whole = magnitude / scale;
  const localized = new Intl.NumberFormat(numberLocale(locale), {useGrouping: false, minimumIntegerDigits: digits || 1});
  const parts = format.formatToParts(value < 0 ? (whole === 0n ? -0 : -whole) : whole);
  return parts.map(p => p.type === 'fraction' ? localized.format(magnitude % scale) : p.value).join('') + ' ' + currency;
}
