export class ApiError extends Error {
  constructor(readonly status: number) { super(`HTTP ${status}`); }
}

export async function request<T>(path: string, method = 'GET', body?: object | FormData | string): Promise<T> {
  const response = await fetch('/api/v1' + path, {
    method, cache: 'no-store',
    headers: {
      ...(method !== 'GET' ? {'X-MarketingAgent-Local': '1'} : {}),
      ...(body instanceof FormData || body === undefined ? {} : {'Content-Type': 'application/json'})
    },
    body: body === undefined ? undefined : typeof body === 'string' || body instanceof FormData ? body : JSON.stringify(body),
    signal: AbortSignal.timeout(30_000)
  });
  if (!response.ok) throw new ApiError(response.status);
  if (response.headers.get('Content-Type')?.includes('application/zip')) return await response.blob() as T;
  return await response.json() as T;
}
