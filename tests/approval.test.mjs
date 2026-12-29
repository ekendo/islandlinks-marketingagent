import { readFile } from 'node:fs/promises';
import assert from 'node:assert/strict';
import { approvalDigest } from '../apps/web/src/app/peer/approval-digest.ts';

const payload = JSON.parse(await readFile(new URL('./fixtures/approval.json', import.meta.url), 'utf8'));
const expected = (await readFile(new URL('./fixtures/approval.sha256', import.meta.url), 'utf8')).trim();
assert.equal(await approvalDigest(payload), expected);
assert.equal(await approvalDigest(Object.fromEntries(Object.entries(payload).reverse())), expected);
assert.notEqual(await approvalDigest({ ...payload, bid: 1 }), expected);
await assert.rejects(approvalDigest({ ...payload, budget: 9007199254740992 }), TypeError);
await assert.rejects(approvalDigest({ ...payload, budget: 0.5 }), TypeError);
await assert.rejects(approvalDigest({ ...payload, copy: '\ud800' }), TypeError);
console.log('6 TypeScript approval assertions passed.');
