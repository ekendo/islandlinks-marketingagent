import { sellReadyCurrencies } from '../src/app/currency-scales.ts';
import {displayMoney, moneyInput, parseMoney} from '../src/app/money.ts';
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { zipSync, strToU8 } from 'fflate';
import { locales, minor, readCatalogChoices, saleState, tracking } from '../src/app/model.ts';
import { translate } from '../src/app/i18n.ts';

test('minor-unit values retain precision and distinguish null from zero', () => {
  assert.equal(minor('', true), null);
  assert.equal(minor('0', true), 0);
  assert.equal(minor('9007199254740991'), Number.MAX_SAFE_INTEGER);
  for (const invalid of ['', '-1', '1.5', '1e2', '9007199254740992']) {
    assert.throws(() => minor(invalid), RangeError);
  }
});

test('catalog selection reads JSON and portable ZIP with an initially unchecked product', async () => {
  const fixture = JSON.stringify({items: [{ id: '10000000-0000-4000-8000-000000000001', name: 'Sample' }]});
  const json = await readCatalogChoices(new File([fixture], 'catalog.v1.json'));
  assert.deepEqual(await readCatalogChoices(new File([zipSync({'catalog.v1.json': strToU8(fixture)})], 'catalog.zip')), json);
  assert.equal(json[0].selected, false);
  await assert.rejects(readCatalogChoices(new File([zipSync({'listing.md': strToU8('example')})], 'share.zip')));
});

test('live UI locales exist and tracking references are stable', () => {
  assert.equal(new Set(locales.map(locale => translate(locale, 'settings'))).size, 7);
  assert.equal(tracking('local-draft', 4), 'manual:local-draft:4');
});

test('the ledger displays authoritative zero and UNKNOWN as different values', () => {
  const base = {id: 1, kind: 'sale' as const, netDeltaMinor: 0, commissionDeltaMinor: null, recordedUtc: ''};
  const state = { Sale: { Currency: 'USD' }, Cancelled: false };
  assert.equal(saleState({...base, stateJson: JSON.stringify({...state, Settlement: null})})?.net, null);
  assert.equal(saleState({...base, stateJson: JSON.stringify({...state, Settlement: {NetProfitMinor: 0}})})?.net, 0);
});

test('major unit currency entry handles ISO precision, Arabic digits and safe bounds', () => {
  for (const [locale, currency, entry, minor] of [
    ['en', 'USD', '25.01', 2501],
    ['ja', 'JPY', '25', 25],
    ['fr', 'KWD', '25,001', 25001],
    ['ar', 'KWD', '٢٥٫٠٠١', 25001],
    ['en', 'USD', '90071992547409.91', Number.MAX_SAFE_INTEGER]
  ] as const) {
    assert.equal(parseMoney(entry, locale, currency), minor);
    assert.equal(parseMoney(moneyInput(minor, locale, currency), locale, currency), minor);
  }
  assert.throws(() => parseMoney('1.01', 'en', 'JPY'), RangeError);
  assert.throws(() => parseMoney('90071992547409.92', 'en', 'USD'), RangeError);
  assert.equal(displayMoney(500, 'en', 'USD'), '$5.00 USD');
  assert.equal(displayMoney(0, 'en', 'USD'), '$0.00 USD');
  assert.equal(displayMoney(-450, 'en', 'USD'), '-$4.50 USD');
  assert.match(displayMoney(-1234, 'ar', 'KWD'), /١٫٢٣٤/);
  assert.equal(moneyInput(null, 'en', 'USD'), '');
});

test('SellReady v1 regional and historical currency scales round-trip', () => {
  assert.equal(sellReadyCurrencies.size, 165);
  for (const locale of ['en', 'es', 'fr', 'ht', 'pt-BR', 'zh-CN', 'ar']) {
    for (const [code] of sellReadyCurrencies) {
      assert.equal(parseMoney(moneyInput(12345, locale, code), locale, code), 12345);
      assert.ok(displayMoney(12345, locale, code).endsWith(' ' + code));
    }
  }
  assert.equal(parseMoney('1.250', 'en', 'IQD'), 1250);
  assert.equal(parseMoney('12.50', 'en', 'XCD'), 1250);
  assert.equal(parseMoney('1250', 'en', 'XOF'), 1250);
  assert.equal(parseMoney('12.50', 'en', 'GHS'), 1250);
  assert.throws(() => parseMoney('12.50', 'en', 'XAF'), RangeError);
});
