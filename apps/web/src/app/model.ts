import { unzipSync } from 'fflate';

export const locales = ['en', 'es', 'fr', 'ht', 'pt-BR', 'zh-CN', 'ar'] as const;
export type Locale = typeof locales[number];
export const localeNames = ['English', 'Español', 'Français', 'Kreyòl ayisyen', 'Português (Brasil)', '简体中文', 'العربية'];
export const channels = ['ebay', 'meta', 'googleAds', 'mercadoAds', 'huaweiPetalAds'] as const;
export const channelNames = ['eBay', 'Meta', 'Google Ads', 'Mercado Ads', 'Huawei Petal Ads'];
export const assumptions = ['merchandiseMinor', 'itemCostMinor', 'marketplaceFeesMinor', 'fulfillmentMinor', 'providerFeesMinor'] as const;
export const saleAmounts = [...assumptions, 'shippingRevenueMinor', 'adSpendMinor'] as const;
export const recoveryAmounts = ['merchandiseMinor', 'shippingRevenueMinor', 'itemCostRecoveredMinor',
  'marketplaceFeesRecoveredMinor', 'fulfillmentRecoveredMinor', 'adSpendRecoveredMinor', 'providerFeesRecoveredMinor'] as const;
export type Assumption = typeof assumptions[number];
export type SaleAmount = typeof saleAmounts[number];
export type RecoveryAmount = typeof recoveryAmounts[number];

export interface Product {
  id: string; name: string; kind: string; sourceInstance: string | null; sku: string | null; downloadUrl: string | null;
  costMinor: number | null; currency: string | null; askingMinor: number | null;
  copy: { locale: Locale; title: string; description: string }[];
  media: { blobHash: string; position: number }[];
}
export interface Creative { locale: Locale; headline: string; body: string; cta: string; }
export interface Draft {
  schemaVersion: 1; productId: string; uiLocale: Locale; objective: string; audience: string;
  geography: string; channel: typeof channels[number]; startUtc: string; endUtc: string; currency: string;
  budgetMinor: number; bidCapMinor: number; agreementId: string | null; mediaHashes: string[];
  assumptions: Record<Assumption, number | null>; creatives: Creative[];
}
export interface CampaignRef { id: string; productId: string; version: number; approved: boolean; }
export interface Review {
  version: number; digest: string; breakEvenMerchandiseMinor: number | null;
  estimate: Settlement | null;
  commercialAgreement: { version: string; currency: string; commissionBps: number } | null;
  creatives: (Creative & { direction: 'rtl' | 'ltr' })[];
}
export interface Allocation { IdeaMinor: number; ProductLaborMinor: number; MarketingLaborMinor: number; SaleAttributionMinor: number; }
export interface Settlement {
  netProfitMinor: number; commissionMinor: number; deductionHeadroomMinor: number; overDeductionCap: boolean;
}
export interface LedgerEvent {
  id: number; kind: 'sale' | 'refund' | 'cancel'; netDeltaMinor: number | null;
  commissionDeltaMinor: number | null; stateJson: string; recordedUtc: string;
}
export interface SaleRef {
  saleId: string; productId: string; marketSource: string | null; externalReference: string | null;
  transactionDate: string; currency: string; merchandiseMinor: number;
}
export interface Performance { impressions: number | null; spendMinor: number | null; }
export interface Recommendation { code: string; policyVersion: string; provenance: string; }
export interface CatalogChoice { id: string; name: string; selected: boolean; }

export function minor(value: string | number | null, optional = false): number | null {
  if ((value === '' || value === null) && optional) return null;
  if (value === '' || value === null || (typeof value === 'string' && !/^\d+$/.test(value)))
    throw new RangeError();
  const parsed = Number(value);
  if (!Number.isSafeInteger(parsed) || parsed < 0) throw new RangeError();
  return parsed;
}

export async function readCatalogChoices(file: File): Promise<CatalogChoice[]> {
  if (file.size > 64 * 1024 * 1024) throw new RangeError();
  let raw: string;
  if (file.name.toLowerCase().endsWith('.zip')) {
    let found = false;
    const contents = unzipSync(new Uint8Array(await file.arrayBuffer()), { filter: entry => {
      if (entry.name !== 'catalog.v1.json') return false;
      if (found || entry.originalSize > 16 * 1024 * 1024) throw new RangeError();
      found = true;
      return true;
    }});
    if (!contents['catalog.v1.json']) throw new SyntaxError();
    raw = new TextDecoder('utf-8', { fatal: true }).decode(contents['catalog.v1.json']);
  } else {
    if (file.size > 16 * 1024 * 1024) throw new RangeError();
    raw = await file.text();
  }
  const items: unknown = JSON.parse(raw).items;
  if (!Array.isArray(items) || items.length > 10_000 || !items.every(item =>
    item && typeof item.name === 'string' && typeof item.id === 'string' && /^[0-9a-f-]{36}$/i.test(item.id)))
    throw new SyntaxError();
  return items.map(item => ({ id: item.id, name: item.name, selected: false }));
}

export function tracking(id: string, version: number): string { return `manual:${id}:${version}`; }

export function saleState(entry: LedgerEvent | undefined): {
  currency: string; cancelled: boolean; net: number | null; commission: number | null; allocation: Allocation | null;
} | null {
  if (!entry) return null;
  const state = JSON.parse(entry.stateJson);
  return { currency: state.Sale.Currency, cancelled: state.Cancelled,
    net: state.Settlement?.NetProfitMinor ?? null, commission: state.Settlement?.CommissionMinor ?? null,
    allocation: state.Settlement?.Allocation ?? null };
}
