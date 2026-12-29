import { createHash } from 'node:crypto';
import { readFile } from 'node:fs/promises';
import { expect, test } from '@playwright/test';
import { unzipSync, strFromU8 } from 'fflate';

const api = '/api/v1';
const write = { 'X-MarketingAgent-Local': '1' };

test('local SellReady, reviewed export and ledger reconciliation', async ({ page, request }, testInfo) => {
  const external: string[] = [];
  const origin = new URL(testInfo.project.use.baseURL!).origin;
  await page.route('**/*', async route => {
    if (new URL(route.request().url()).origin !== origin) {
      external.push(route.request().url());
      await route.abort();
    } else await route.continue();
  });
  await page.goto('/');
  await expect(page.getByRole('heading', {level: 1})).toHaveText('Catalog');
  await expect(page.locator('.layout')).toHaveCSS('display', 'grid');
  const fixture = process.env.SELLREADY_FIXTURE;
  expect(fixture).toBeTruthy();
  await expect(page.getByLabel('Select a file')).toBeEnabled();
  await page.getByLabel('Select a file').setInputFiles(fixture!);
  await page.getByRole('checkbox', {name: 'Cup'}).check();
  await page.getByRole('button', {name: 'Import', exact: true}).click();
  await expect(page.getByRole('heading', {name: 'Cup', exact: true})).toBeVisible();
  await expect(page.getByRole('img', {name: 'Cup'})).toBeVisible();
  const product = (await (await request.get(api + '/catalog')).json()).find((row: {name: string}) => row.name === 'Cup');
  expect(product.media.length).toBe(1);

  const physical = page.getByRole('form', {name: 'Add physical product'});
  await physical.getByLabel('Name', {exact: true}).fill('Synthetic storage box');
  await physical.getByLabel('Currency code').fill('XAF');
  await physical.getByRole('textbox', {name: /^Asking price.*XAF/}).fill('2500');
  await physical.getByRole('button', {name: 'Add physical product'}).click();
  await expect(page.getByRole('heading', {name: 'Synthetic storage box'})).toBeVisible();

  const digital = page.getByRole('form', {name: 'Add digital product'});
  await digital.getByLabel('Name', {exact: true}).fill('Synthetic e-book');
  await digital.getByLabel('Digital format').selectOption('ebook');
  await digital.getByRole('textbox', {name: /^Item cost.*USD/}).fill('1.25');
  await digital.getByRole('button', {name: 'Add digital product'}).click();
  await expect(page.getByRole('heading', {name: 'Synthetic e-book'})).toBeVisible();
  await expect(page.getByText('$1.25 USD', {exact: true})).toBeVisible();
  const catalog = await (await request.get(api + '/catalog')).json();
  expect(catalog.find((row: {name: string}) => row.name === 'Synthetic storage box'))
    .toMatchObject({kind: 'physical', askingMinor: 2500, currency: 'XAF'});
  expect(catalog.find((row: {name: string}) => row.name === 'Synthetic e-book'))
    .toMatchObject({kind: 'digital', digitalFormat: 'ebook', costMinor: 125});

  await page.getByRole('button', {name: 'Campaigns', exact: true}).click();
  await page.getByRole('button', {name: 'New draft'}).click();
  await page.getByLabel('Objective').fill('Sell one mug');
  await page.getByLabel('Audience').fill('Independent collectors');
  await page.getByLabel('Geography').fill('US');
  await page.getByLabel('Creative language').selectOption('ar');
  await page.getByLabel('Headline').fill('كوب تجريبي');
  await page.getByLabel('Description').fill('مثال محلي');
  await page.getByLabel('Call to action').fill('راجع المنتج');
  for (const [name, value] of Object.entries({
    'Merchandise revenue': '25.00', 'Item cost': '8.00', 'Marketplace fees': '3.00',
    'Fulfillment cost': '4.00', 'Provider fees': '0.50', 'Budget': '2.00', 'Bid cap': '0.20'
  })) await page.getByRole('textbox', {name: new RegExp('^' + name + '.*USD')}).fill(value);
  await page.locator('.select-image input').check();
  await page.getByRole('button', {name: 'Save draft'}).click();
  const picker = page.getByLabel('Saved campaign');
  await expect(picker).not.toHaveValue('');
  const id = await picker.inputValue();
  const campaign = api + '/campaigns/' + id;
  await page.getByRole('button', {name: 'Review saved revision'}).click();
  await expect(page.getByText('Record verified observations before comparing results.')).toBeVisible();
  await expect(page.locator('article[dir=rtl]')).toContainText('كوب تجريبي');
  await expect(page.getByText('Observed spend')).toBeVisible();
  const preview = await (await request.get(campaign + '/preview')).json();
  const approval = {revision: preview.version, digest: preview.digest, actor: 'Synthetic reviewer', exceptionReason: null};
  expect((await request.post(campaign + '/export?revision=1', {headers: write})).status()).toBe(409);
  expect((await request.post(campaign + '/approval', {data: approval})).status()).toBe(403);
  expect((await request.post(campaign + '/approval', {headers: write, data: {...approval, digest: '00'}})).status()).toBe(409);
  const original = (await (await request.get(campaign)).json()).draft;
  const changed = {...original, objective: 'Revised objective'};
  expect((await request.put(campaign + '?revision=1', {headers: write, data: changed})).ok()).toBeTruthy();

  await page.getByLabel('Reviewer name').fill('Synthetic reviewer');
  await page.getByLabel('I reviewed this exact revision for manual export.').check();
  await page.getByRole('button', {name: 'Approve revision'}).click();
  await expect(page.getByRole('alert')).toContainText('conflicts');
  await picker.selectOption('');
  await picker.selectOption(id);
  await expect(page.getByLabel('Objective')).toHaveValue('Revised objective');
  await page.getByRole('button', {name: 'Review saved revision'}).click();
  await page.getByLabel('I reviewed this exact revision for manual export.').check();
  await page.getByRole('button', {name: 'Approve revision'}).click();
  await expect(page.getByText('Approved for manual export', {exact: true})).toBeVisible();
  const downloaded = page.waitForEvent('download');
  await page.getByRole('button', {name: 'Download approved ZIP'}).click();
  const packageFile = await downloaded;
  const files = unzipSync(await readFile((await packageFile.path())!));
  const manifest = JSON.parse(strFromU8(files['manifest.json']));
  expect(manifest.revision).toBe(2);
  for (const entry of manifest.entries) {
    expect(createHash('sha256').update(files[entry.path]).digest('hex')).toBe(entry.sha256);
  }
  expect(strFromU8(files['tracking-reference.txt']).trim()).toBe(`manual:${id}:2`);
  await page.getByLabel('Headline').fill('Edited after review');
  await expect(page.getByRole('button', {name: 'Download approved ZIP'})).toHaveCount(0);
  await page.getByRole('button', {name: 'Save draft'}).click();
  await expect.poll(async () => (await (await request.get(campaign)).json()).version).toBe(3);
  expect((await request.post(campaign + '/export?revision=2', {headers: write})).status()).toBe(409);

  await page.getByRole('button', {name: 'Ledger', exact: true}).click();
  await page.getByRole('combobox', {name: 'Product', exact: true}).selectOption(product.id);
  for (const [name, value] of Object.entries({
    'Merchandise revenue': '25.00', 'Item cost': '8.00', 'Marketplace fees': '3.00',
    'Fulfillment cost': '4.00', 'Provider fees': '0.50', 'Shipping revenue': '0', 'Advertising expense': '2.00'
  })) await page.getByRole('textbox', {name: new RegExp('^' + name + '.*USD')}).fill(value);
  await page.getByLabel('Marketplace source code').fill('ebay');
  await page.getByLabel('External order reference').fill('SYN-001');
  await page.getByLabel('Transaction date').fill('2026-01-01');
  await page.getByLabel('Seller accepted commission on merchandise revenue.').check();
  await page.getByLabel('Agreement version').fill('synthetic-v1');
  await page.getByLabel('Commission rate (basis points)').fill('1000');
  await page.getByLabel('Agreement authorizes four-way allocation').check();
  await page.getByRole('button', {name: 'Record event'}).click();
  await expect(page.locator('dd').filter({hasText: '$5.00 USD'})).toBeVisible();
  await expect(page.getByText('$1.25 USD', {exact: true})).toHaveCount(4);
  await page.getByRole('textbox', {name: /^Merchandise revenue.*USD/}).fill('5.00');
  await page.getByRole('button', {name: 'Record event'}).click();
  await expect(page.locator('dd').filter({hasText: '$0.50 USD'})).toBeVisible();
  await page.getByRole('button', {name: 'Campaigns', exact: true}).click();
  await page.getByLabel('Import campaign JSON').setInputFiles({
    name: 'campaign-draft.v1.json', mimeType: 'application/json',
    buffer: Buffer.from(JSON.stringify({...original, objective: 'Imported draft'}))
  });
  await page.getByRole('button', {name: 'Import', exact: true}).click();
  await expect(page.getByLabel('Objective')).toHaveValue('Imported draft');
  await expect(page.getByRole('button', {name: 'Download approved ZIP'})).toHaveCount(0);
  expect(external).toEqual([]);
});

test('seven locales, Arabic RTL, keyboard focus and responsive widths', async ({ page }) => {
  await page.goto('/');
  await page.keyboard.press('Tab');
  await expect(page.getByText('Skip to content')).toBeFocused();
  await page.getByRole('button', {name: 'Settings', exact: true}).click();
  const headings = {
    en: 'Settings', es: 'Ajustes', fr: 'Paramètres', ht: 'Paramèt',
    'pt-BR': 'Configurações', 'zh-CN': '设置', ar: 'الإعدادات'
  };
  for (const [locale, heading] of Object.entries(headings)) {
    await page.locator('#interface-language').selectOption(locale);
    await expect(page.locator('html')).toHaveAttribute('lang', locale);
    await expect(page.locator('html')).toHaveAttribute('dir', locale === 'ar' ? 'rtl' : 'ltr');
    await expect(page.getByRole('heading', {level: 1})).toHaveText(heading);
  }
  await page.reload();
  await expect(page.locator('html')).toHaveAttribute('lang', 'ar');
  for (const width of [360, 768, 1440]) {
    await page.setViewportSize({width, height: 950});
    await expect(page.locator('body')).toBeVisible();
    expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(width);
  }
});
