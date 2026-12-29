type WireValue = null | boolean | number | string | WireValue[] | { [key: string]: WireValue };

function canonical(value: WireValue): string {
  if (typeof value === 'number' && !Number.isSafeInteger(value)) {
    throw new TypeError('Approval values must be safe integers.');
  }
  if (typeof value === 'string' && !value.isWellFormed()) {
    throw new TypeError('Approval strings must be valid Unicode.');
  }
  if (value === null || typeof value !== 'object') {
    return JSON.stringify(value);
  }
  if (Array.isArray(value)) {
    return '[' + value.map(canonical).join(',') + ']';
  }
  return '{' + Object.keys(value).sort().map(key => canonical(key) + ':' + canonical(value[key])).join(',') + '}';
}

export async function approvalDigest(payload: WireValue): Promise<string> {
  const bytes = new TextEncoder().encode(canonical(payload));
  const digest = await crypto.subtle.digest('SHA-256', bytes);
  return Array.from(new Uint8Array(digest), value => value.toString(16).padStart(2, '0')).join('');
}
