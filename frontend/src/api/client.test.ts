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

  it('extracts ValidationProblemDetails errors dictionary instead of generic title', async () => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(
      new Response(
        JSON.stringify({
          title: 'One or more validation errors occurred.',
          status: 400,
          errors: {
            Password: ['Passwords must have at least one non alphanumeric character.'],
            Email: ['The Email field is not a valid e-mail address.'],
          },
        }),
        {
          status: 400,
          headers: { 'Content-Type': 'application/problem+json' },
        },
      ),
    );

    await expect(apiFetch('/accounts/customers', { method: 'POST' })).rejects.toMatchObject({
      status: 400,
      message: expect.stringContaining('Passwords must have at least one non alphanumeric character.'),
    });
  });

  it('prefers detail over errors and falls back to message then title', async () => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValueOnce(
      new Response(
        JSON.stringify({
          detail: 'Insufficient wallet balance.',
          title: 'Bad Request',
          errors: { Amount: ['Ignored when detail is present.'] },
        }),
        { status: 400, headers: { 'Content-Type': 'application/json' } },
      ),
    );

    await expect(apiFetch('/payments')).rejects.toMatchObject({
      status: 400,
      message: 'Insufficient wallet balance.',
    });
  });
});
