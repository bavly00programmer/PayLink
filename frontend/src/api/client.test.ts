import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { ApiError, apiFetch, setUnauthorizedHandler } from './client';
import { clearStoredToken, getStoredToken, setStoredToken } from './session';
import { loginAccount } from './auth';

describe('api client & sessionStorage seam', () => {
  beforeEach(() => {
    sessionStorage.clear();
    setUnauthorizedHandler(null);
  });

  afterEach(() => {
    vi.restoreAllMocks();
    sessionStorage.clear();
    setUnauthorizedHandler(null);
  });

  it('attaches Bearer token from sessionStorage to outgoing requests', async () => {
    setStoredToken('tok-123');
    const fetchMock = vi.spyOn(globalThis, 'fetch').mockResolvedValue(
      new Response(JSON.stringify({ userId: 'u1' }), {
        status: 200,
        headers: { 'Content-Type': 'application/json' },
      }),
    );

    await apiFetch('/accounts/me');

    expect(fetchMock).toHaveBeenCalledWith(
      '/api/accounts/me',
      expect.objectContaining({
        headers: expect.any(Headers),
      }),
    );
    const headers = fetchMock.mock.calls[0][1]?.headers as Headers;
    expect(headers.get('Authorization')).toBe('Bearer tok-123');
  });

  it('clears sessionStorage and notifies unauthorized handler on 401', async () => {
    setStoredToken('expired-tok');
    const onUnauthorized = vi.fn();
    setUnauthorizedHandler(onUnauthorized);

    vi.spyOn(globalThis, 'fetch').mockResolvedValue(
      new Response(null, { status: 401 }),
    );

    await expect(apiFetch('/accounts/me')).rejects.toBeInstanceOf(ApiError);
    expect(getStoredToken()).toBeNull();
    expect(onUnauthorized).toHaveBeenCalledTimes(1);
  });

  it('surfaces 403 Forbidden from loginAccount as ApiError with status 403', async () => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(
      new Response(null, { status: 403 }),
    );

    await expect(
      loginAccount({ email: 'blocked@paylink.test', password: 'secret' }),
    ).rejects.toMatchObject({
      status: 403,
    });

    clearStoredToken();
  });
});
