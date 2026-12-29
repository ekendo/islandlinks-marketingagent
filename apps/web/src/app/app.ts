import { sellReadyCurrencies } from './currency-scales';
import { displayMoney, moneyInput, numberLocale, parseMoney } from './money';
import { ChangeDetectorRef, Component, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ButtonModule } from 'primeng/button';
import { ApiError, request } from './api';
import { translate, type TextKey } from './i18n';
import {
  assumptions, channelNames, channels, localeNames, locales, minor, readCatalogChoices,
  recoveryAmounts, saleAmounts, saleState, tracking, type CampaignRef, type CatalogChoice,
  type Draft, type LedgerEvent, type Locale, type Performance, type Product, type Recommendation,
  type Review, type SaleAmount, type RecoveryAmount, type SaleRef
} from './model';

const productDraft = () => ({name: '', sku: '', downloadUrl: '', currency: 'USD',
  costInput: '', askingInput: '', digitalFormat: 'software'});

const tabs = ['catalog', 'campaigns', 'ledger', 'settings'] as const;
type Tab = typeof tabs[number];

@Component({
  selector: 'ma-app',
  imports: [FormsModule, ButtonModule],
  templateUrl: './app.html'
})
export class App {
  private readonly cd = inject(ChangeDetectorRef);
  readonly tabs = tabs;
  readonly locales = locales;
  readonly localeNames = localeNames;
  readonly channels = channels;
  readonly channelNames = channelNames;
  readonly assumptions = assumptions;
  readonly saleAmounts = saleAmounts;
  readonly recoveryAmounts = recoveryAmounts;
  readonly allocationKeys = [
    ['idea', 'IdeaMinor'], ['productLabor', 'ProductLaborMinor'],
    ['marketingLabor', 'MarketingLaborMinor'], ['saleAttribution', 'SaleAttributionMinor']
  ] as const;

  locale: Locale = 'en';
  tab: Tab = 'catalog';
  busy = false;
  error: TextKey | null = null;
  status: TextKey | null = null;
  products: Product[] = [];
  campaigns: CampaignRef[] = [];
  sales: SaleRef[] = [];
  catalogFile: File | null = null;
  campaignFile: File | null = null;
  choices: CatalogChoice[] = [];
  sourceUuid = localStorage.getItem('marketing-agent.source') || crypto.randomUUID();
  readonly catalogKinds = ['physical', 'digital'] as const;
  readonly digitalFormats = ['software', 'ebook', 'video', 'music', 'course', 'other'] as const;
  readonly currencyCodes = [...sellReadyCurrencies.keys()];
  manual = {physical: productDraft(), digital: productDraft()};
  draft: Draft | null = null;
  campaignId = '';
  version = 0;
  dirty = false;
  approved = false;
  review: Review | null = null;
  recommendation: Recommendation | null = null;
  performance: Performance | null = null;
  actor = '';
  reason = '';
  confirmation = false;
  agreement = { seller: '', version: '', commissionBps: 0, accepted: false };
  saleId = '';
  saleProduct = '';
  saleKind: 'sale' | 'refund' | 'cancel' = 'sale';
  saleCurrency = 'USD';
  marketSource = '';
  externalReference = '';
  transactionDate = '';
  budgetInput = '';
  bidInput = '';
  assumptionInputs: Partial<Record<typeof assumptions[number], string>> = {};

  actual: Partial<Record<SaleAmount, string>> = {};
  recovery: Partial<Record<RecoveryAmount, string>> = {};
  costBasisUnknown = false;
  saleAgreement = { version: '', rate: 0, accepted: false, allocationAuthorized: false };
  events: LedgerEvent[] = [];
  private pendingEvent: { fingerprint: string; saleId: string; eventId: string } | null = null;

  constructor() {
    const stored = localStorage.getItem('marketing-agent.locale') as Locale;
    this.setLocale(locales.includes(stored) ? stored : 'en');
    void this.refresh();
  }

  t(key: TextKey) { return translate(this.locale, key); }

  setLocale(value: Locale) {
    if (this.locale !== value) {
      const separator = (locale: Locale) => new Intl.NumberFormat(numberLocale(locale)).formatToParts(1.1)
        .find(part => part.type === 'decimal')!.value;
      const before = separator(this.locale);
      const after = separator(value);
      const digits = new Intl.NumberFormat(numberLocale(this.locale), {useGrouping: false});
      const reformat = (input: string) => Array.from({length: 10}, (_, digit) => digit)
        .reduce((text, digit) => text.replaceAll(digits.format(digit), String(digit)), input).replaceAll(before, after);
      for (const kind of this.catalogKinds) {
        this.manual[kind].costInput = reformat(this.manual[kind].costInput);
        this.manual[kind].askingInput = reformat(this.manual[kind].askingInput);
      }
      this.budgetInput = reformat(this.budgetInput);
      this.bidInput = reformat(this.bidInput);
      for (const group of [this.assumptionInputs, this.actual, this.recovery] as Record<string, string>[])
        for (const key of Object.keys(group)) group[key] = reformat(group[key]);
    }
    this.locale = value;
    localStorage.setItem('marketing-agent.locale', value);
    document.documentElement.lang = value;
    document.documentElement.dir = value === 'ar' ? 'rtl' : 'ltr';
  }

  go(tab: Tab) {
    this.tab = tab;
    this.error = this.status = null;
  }

  amount(value: number | null | undefined): string {
    return value == null ? this.t('unknown') : new Intl.NumberFormat(this.locale).format(value);
  }

  money(value: number | null | undefined, currency: string | null | undefined): string {
    return value == null || !currency ? this.t('unknown') : displayMoney(value, this.locale, currency);
  }

  saleLabel(sale: SaleRef): string {
    const date = new Intl.DateTimeFormat(this.locale, {dateStyle: 'medium', timeZone: 'UTC'})
      .format(new Date(sale.transactionDate + 'T00:00:00Z'));
    return [this.productName(sale.productId), sale.marketSource, sale.externalReference ?? sale.saleId.slice(0,8),
      date, this.money(sale.merchandiseMinor, sale.currency)].filter(Boolean).join(' · ');
  }

  updateCampaignCurrency(currency: string) {
    if (!this.draft || this.draft.currency === currency) return;
    this.draft.currency = currency;
    this.draft.agreementId = null;
    this.budgetInput = this.bidInput = '';
    this.assumptionInputs = {};
    this.invalidate();
  }

  updateSaleCurrency(currency: string) {
    if (currency === this.saleCurrency) return;
    this.saleCurrency = currency;
    this.actual = {};
  }

  private syncCampaignMoney() {
    if (!this.draft) return;
    const {currency, budgetMinor, bidCapMinor} = this.draft;
    this.budgetInput = moneyInput(budgetMinor, this.locale, currency);
    this.bidInput = moneyInput(bidCapMinor, this.locale, currency);
    this.assumptionInputs = Object.fromEntries(assumptions.map(key =>
      [key, moneyInput(this.draft!.assumptions[key], this.locale, currency)]));
  }

  productName(id: string): string { return this.products.find(product => product.id === id)?.name ?? id; }
  get chosenProduct() { return this.products.find(product => product.id === this.draft?.productId); }
  get actualState() { return saleState(this.events.at(-1)); }
  get exportReference() { return tracking(this.campaignId, this.version); }

  private async action(task: () => Promise<void>) {
    if (this.busy) return;
    this.busy = true;
    this.error = this.status = null;
    try { await task(); }
    catch (error) {
      this.error = error instanceof ApiError
        ? error.status === 409 ? 'conflict' : error.status < 500 ? 'invalid' : 'unavailable'
        : error instanceof SyntaxError || error instanceof RangeError ? 'invalid' : 'unavailable';
    } finally {
      this.busy = false;
      this.cd.markForCheck();
    }
  }

  refresh() { return this.action(() => this.loadLists()); }

  private async loadLists() {
    [this.products, this.campaigns, this.sales] = await Promise.all([
      request<Product[]>('/catalog'), request<CampaignRef[]>('/campaigns'), request<SaleRef[]>('/ledger')
    ]);
  }

  catalogChanged(event: Event) {
    this.catalogFile = (event.target as HTMLInputElement).files?.[0] ?? null;
    this.choices = [];
    const file = this.catalogFile;
    if (file) void this.action(async () => { this.choices = await readCatalogChoices(file); });
  }

  importCatalog() {
    return this.action(async () => {
      if (!this.catalogFile) throw new RangeError();
      const selected = this.choices.filter(item => item.selected);
      if (selected.length < 1 || selected.length > 100) throw new RangeError();
      const form = new FormData();
      form.set('catalog', this.catalogFile);
      form.set('sourceInstance', this.sourceUuid);
      for (const item of selected) form.append('selectedId', item.id);
      await request('/catalog/import', 'POST', form);
      localStorage.setItem('marketing-agent.source', this.sourceUuid);
      await this.loadLists();
      this.status = 'saved';
    });
  }

  addManualProduct(kind: 'physical' | 'digital') {
    return this.action(async () => {
      const {name, sku, downloadUrl, digitalFormat, currency, costInput, askingInput} = this.manual[kind];
      await request('/catalog/manual/' + kind, 'POST', {
        name, sku: sku.trim() || null, currency,
        costMinor: costInput.trim() ? parseMoney(costInput, this.locale, currency) : null,
        askingMinor: askingInput.trim() ? parseMoney(askingInput, this.locale, currency) : null,
        ...(kind === 'digital' ? {digitalFormat, downloadUrl: downloadUrl.trim() || null} : {})
      });
      this.manual[kind] = productDraft();
      await this.loadLists();
      this.status = 'saved';
    });
  }

  newDraft() {
    const tomorrow = new Date(Date.now() + 86_400_000).toISOString();
    const end = new Date(Date.now() + 8 * 86_400_000).toISOString();
    const product = this.products[0];
    this.campaignId = '';
    this.version = 0;
    this.draft = {
      schemaVersion: 1, productId: product?.id ?? '', uiLocale: this.locale, objective: '', audience: '',
      geography: '', channel: 'ebay', startUtc: tomorrow, endUtc: end, currency: product?.currency ?? 'USD',
      budgetMinor: 0, bidCapMinor: 0, agreementId: null, mediaHashes: [],
      assumptions: { merchandiseMinor: product?.askingMinor ?? null, itemCostMinor: product?.costMinor ?? null,
        marketplaceFeesMinor: null, fulfillmentMinor: null, providerFeesMinor: null },
      creatives: [{ locale: this.locale, headline: '', body: '', cta: '' }]
    };
    this.syncCampaignMoney();
    this.invalidate();
  }

  invalidate() {
    this.dirty = true;
    this.review = this.recommendation = this.performance = null;
    this.approved = this.confirmation = false;
    this.reason = '';
  }

  changeProduct(id: string) {
    if (!this.draft) return;
    this.draft.productId = id;
    this.draft.mediaHashes = [];
    const product = this.products.find(row => row.id === id);
    if (product?.currency && product.currency !== this.draft.currency) this.updateCampaignCurrency(product.currency);
    this.assumptionInputs = {
      itemCostMinor: moneyInput(product?.costMinor ?? null, this.locale, this.draft.currency),
      merchandiseMinor: moneyInput(product?.askingMinor ?? null, this.locale, this.draft.currency)
    };
    this.invalidate();
  }

  toggleMedia(hash: string, checked: boolean) {
    if (!this.draft) return;
    this.draft.mediaHashes = checked ? [...this.draft.mediaHashes, hash] : this.draft.mediaHashes.filter(item => item !== hash);
    this.invalidate();
  }

  addCreative() {
    if (!this.draft) return;
    const locale = locales.find(item => !this.draft?.creatives.some(creative => creative.locale === item));
    if (locale) this.draft.creatives.push({ locale, headline: '', body: '', cta: '' });
    this.invalidate();
  }

  removeCreative(index: number) {
    this.draft?.creatives.splice(index, 1);
    this.invalidate();
  }

  selectCampaign(id: string) {
    if (id) return this.action(() => this.loadCampaign(id));
    this.draft = null;
    this.campaignId = '';
    this.invalidate();
    return Promise.resolve();
  }

  private async loadCampaign(id: string) {
    const campaign = await request<{ version: number; draft: Draft }>(`/campaigns/${id}`);
    this.invalidate();
    this.campaignId = id;
    this.version = campaign.version;
    this.draft = campaign.draft;
    this.syncCampaignMoney();
    this.approved = this.campaigns.some(item => item.id === id && item.version === this.version && item.approved);
    this.dirty = false;
  }

  importCampaign() {
    return this.action(async () => {
      if (!this.campaignFile || this.campaignFile.size > 256 * 1024) throw new RangeError();
      const result = await request<{ id: string }>('/campaigns/import', 'POST', await this.campaignFile.text());
      await this.loadLists();
      await this.loadCampaign(result.id);
      this.status = 'saved';
    });
  }

  saveCampaign() {
    return this.action(async () => {
      if (!this.draft) throw new RangeError();
      const draft = structuredClone(this.draft);
      draft.budgetMinor = parseMoney(this.budgetInput, this.locale, draft.currency);
      draft.bidCapMinor = parseMoney(this.bidInput, this.locale, draft.currency);
      for (const key of assumptions) {
        const input = this.assumptionInputs[key]?.trim();
        draft.assumptions[key] = input ? parseMoney(input, this.locale, draft.currency) : null;
      }
      draft.agreementId = draft.agreementId || null;
      const path = this.campaignId ? `/campaigns/${this.campaignId}?revision=${this.version}` : '/campaigns';
      const result = await request<{ id: string }>(path, this.campaignId ? 'PUT' : 'POST', draft);
      await this.loadLists();
      await this.loadCampaign(result.id);
      this.status = 'saved';
    });
  }

  registerAgreement() {
    return this.action(async () => {
      if (!this.draft || !this.agreement.accepted) throw new RangeError();
      const row = await request<{ id: string }>('/commercial-agreements', 'POST', {
        ...this.agreement, commissionBps: minor(this.agreement.commissionBps), currency: this.draft.currency, basis: 'merchandise'
      });
      this.draft.agreementId = row.id;
      this.agreement.accepted = false;
      this.invalidate();
      this.status = 'saved';
    });
  }

  reviewCampaign() {
    return this.action(async () => {
      if (this.dirty || !this.campaignId) throw new RangeError();
      this.confirmation = false;
      const path = `/campaigns/${this.campaignId}`;
      const [review, recommendation, performance] = await Promise.all([
        request<Review>(path + '/preview'), request<Recommendation>(path + '/recommendation'),
        request<Performance>(path + '/performance')
      ]);
      if (this.version !== review.version) throw new ApiError(409);
      [this.review, this.recommendation, this.performance] = [review, recommendation, performance];
    });
  }

  approveCampaign() {
    return this.action(async () => {
      if (this.dirty || !this.review || !this.confirmation || !this.review.estimate) throw new RangeError();
      await request(`/campaigns/${this.campaignId}/approval`, 'POST', {
        revision: this.version, digest: this.review.digest, actor: this.actor, exceptionReason: this.reason || null
      });
      this.confirmation = false;
      this.approved = true;
      this.status = 'saved';
    });
  }

  exportCampaign() {
    return this.action(async () => {
      if (this.dirty || !this.approved) throw new RangeError();
      const blob = await request<Blob>(`/campaigns/${this.campaignId}/export?revision=${this.version}`, 'POST');
      const url = URL.createObjectURL(blob);
      const download = document.createElement('a');
      download.href = url;
      download.download = `campaign-${this.campaignId}-v${this.version}.zip`;
      download.click();
      setTimeout(() => URL.revokeObjectURL(url), 10_000);
    });
  }

  selectSale(id: string) {
    return this.action(async () => {
      const sale = this.sales.find(item => item.saleId === id);
      const events = sale ? await request<LedgerEvent[]>(`/ledger/${sale.saleId}`) : [];
      this.saleId = id;
      this.events = events;
      this.saleProduct = sale?.productId ?? '';
      this.saleKind = sale ? 'refund' : 'sale';
      this.recovery = {};
    });
  }

  recordSale() {
    return this.action(async () => {
      if (!this.saleProduct || (this.saleKind === 'sale' &&
        (!this.marketSource.trim() || !this.externalReference.trim() || !this.transactionDate))) throw new RangeError();
      const body = this.saleKind === 'sale' ? {
        productId: this.saleProduct, kind: this.saleKind,
        marketSource: this.marketSource, externalReference: this.externalReference, transactionDate: this.transactionDate,
        sale: { currency: this.saleCurrency, ...Object.fromEntries(saleAmounts.map(key =>
          [key, key === 'itemCostMinor' && this.costBasisUnknown ? 0 : parseMoney(this.actual[key] ?? '', this.locale, this.saleCurrency)])) },
        costBasisUnknown: this.costBasisUnknown,
        ...(this.saleAgreement.accepted ? {
          agreementAccepted: true, agreement: { version: this.saleAgreement.version, currency: this.saleCurrency,
            commissionBps: minor(this.saleAgreement.rate), allocationAuthorized: this.saleAgreement.allocationAuthorized }
        } : {})
      } : {
        productId: this.saleProduct, kind: this.saleKind,
        recovery: Object.fromEntries(recoveryAmounts.map(key => [
          key, this.saleKind === 'cancel' && (key === 'merchandiseMinor' || key === 'shippingRevenueMinor')
            ? 0 : parseMoney(this.recovery[key] || '0', this.locale, this.actualState!.currency)
        ]))
      };
      const fingerprint = JSON.stringify([this.saleId, body]);
      if (this.pendingEvent && this.pendingEvent.fingerprint !== fingerprint) throw new ApiError(409);
      const pending = this.pendingEvent ?? { fingerprint, eventId: crypto.randomUUID(), saleId: this.saleId || crypto.randomUUID() };
      this.pendingEvent = pending;
      try {
        await request('/ledger', 'POST', { ...body, eventId: pending.eventId, saleId: pending.saleId });
      } catch (error) {
        if (error instanceof ApiError && error.status < 500) this.pendingEvent = null;
        throw error;
      }
      this.pendingEvent = null;
      this.saleId = pending.saleId;
      this.saleKind = 'refund';
      this.recovery = {};
      this.events = await request<LedgerEvent[]>(`/ledger/${pending.saleId}`);
      await this.loadLists();
      this.status = 'saved';
    });
  }
}
