"""Check attribution uniqueness, old retries and targeted reversal after migration."""
import os
import sqlite3
import tempfile
import uuid

from check_api import request, run, upload, catalog
import json
import sys

def stop(server):
    server.terminate()
    server.wait(timeout=10)

def uid():
    return str(uuid.uuid4())

with tempfile.TemporaryDirectory() as folder:
    path = os.path.join(folder, 'migration.sqlite')
    server = run(path, sys.argv[3])
    try:
        product = upload(json.dumps(catalog()).encode(), 'catalog.json')['ids'][0]
        sale = {
            'kind': 'sale', 'productId': product, 'saleId': uid(), 'eventId': uid(),
            'sale': {'currency': 'USD', 'merchandiseMinor': 2500, 'shippingRevenueMinor': 0,
                     'itemCostMinor': 800, 'marketplaceFeesMinor': 300, 'fulfillmentMinor': 400,
                     'adSpendMinor': 200, 'providerFeesMinor': 50},
        }
        old = request('/api/v1/ledger', sale)
        software = request('/api/v1/catalog/software', {'name': 'Legacy app', 'downloadUrl': 'https://example.invalid/app'}, expect=201)
    finally:
        stop(server)
    rollback = os.path.join(folder, 'rollback.sqlite')
    with sqlite3.connect(path) as original, sqlite3.connect(rollback) as backup:
        original.backup(backup)
    server = run(path)
    try:
        assert request('/api/v1/ledger', sale)['id'] == old['id']
        migrated = request('/api/v1/catalog/' + software['id'])
        assert migrated['kind'] == 'software' and migrated['digitalFormat'] == 'software'
        assert migrated['downloadUrl'] == software['downloadUrl']
        assert request('/api/v1/catalog/' + product)['sourceInstance'] is not None

        identified = {**sale, 'saleId': uid(), 'eventId': uid(), 'marketSource': 'eBay',
                      'externalReference': 'Sale-001', 'transactionDate': '2026-01-01'}
        first = request('/api/v1/ledger', identified)
        assert request('/api/v1/ledger', identified)['id'] == first['id']
        request('/api/v1/ledger', {**identified, 'saleId': uid(), 'eventId': uid(),
                                  'marketSource': ' EBAY ', 'externalReference': 'sale-001'}, expect=409)
        second = {**identified, 'saleId': uid(), 'eventId': uid(), 'externalReference': 'Sale-002'}
        request('/api/v1/ledger', second)
        rows = {item['saleId']: item for item in request('/api/v1/ledger')}
        assert rows[sale['saleId']]['externalReference'] is None
        assert rows[identified['saleId']]['externalReference'] == 'Sale-001'
        assert rows[identified['saleId']]['transactionDate'] == '2026-01-01'
        assert rows[second['saleId']]['currency'] == 'USD'
        assert rows[second['saleId']]['merchandiseMinor'] == 2500
        refund = {'kind': 'refund', 'eventId': uid(), 'saleId': second['saleId'], 'productId': product,
                  'recovery': {'merchandiseMinor': 500}}
        assert request('/api/v1/ledger', refund)['netDeltaMinor'] == -500
        assert len(request('/api/v1/ledger/' + identified['saleId'])) == 1
        assert len(request('/api/v1/ledger/' + second['saleId'])) == 2
    finally:
        stop(server)
    with sqlite3.connect(path) as store:
        assert store.execute('PRAGMA integrity_check').fetchone() == ('ok',)
        try:
            store.execute('UPDATE Ledger SET MarketSource = NULL')
        except sqlite3.IntegrityError:
            pass
        else:
            raise AssertionError('Ledger immutability trigger missing after upgrade')
    server = run(rollback, sys.argv[3])
    try:
        assert request('/api/v1/ledger', sale)['id'] == old['id']
        assert len(request('/api/v1/ledger')) == 1
    finally:
        stop(server)
print('Pre-migration backup opened and legacy event replayed by the PR #5 API.')
print('PR #5 migration, legacy retry, duplicate attribution guard and targeted refund passed.')
