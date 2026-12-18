import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { setStoredToken } from './session';
import {
  createServicePromotion,
  disableServicePromotion,
  fetchFeeQuote,
  fetchServicePromotions,
} from './fees';

function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' },
  });
}

describe('fees API client', () => {
  beforeEach(() => {
    sessionStorage.clear();
    setStoredToken('admin-token');
  });

  afterEach(() => {
    vi.restoreAllMocks();
    sessionStorage.clear();
  });

  it('fetches, creates, and disables promotions and requests fee quotes', async () => {
    const promotion = {
      id: 'promo-1',
      billerServiceId: 10,
      name: 'Summer Zero Fee',
      startsAt: '2026-06-01T00:00:00Z',
      endsAt: '2026-06-30T23:59:59Z',
      isEnabled: true,
    };
    const quote = {
      billAmount: 250,
      serviceFee: 0,
      totalAmount: 250,
      promotionApplied: true,
      promotionName: 'Summer Zero Fee',
    };

    const fetchMock = vi
      .spyOn(globalThis, 'fetch')
      .mockResolvedValueOnce(jsonResponse([promotion]))
      .mockResolvedValueOnce(jsonResponse(promotion, 201))
      .mockResolvedValueOnce(new Response(null, { status: 204 }))
      .mockResolvedValueOnce(jsonResponse(quote));

    const list = await fetchServicePromotions(10);
    expect(list).toEqual([promotion]);
    expect(fetchMock.mock.calls[0]?.[0]).toBe('/api/admin/fees/promotions/10');

    const created = await createServicePromotion({
      billerServiceId: 10,
      name: 'Summer Zero Fee',
      startsAt: '2026-06-01T00:00:00Z',
      endsAt: '2026-06-30T23:59:59Z',
    });
    expect(created).toEqual(promotion);
    expect(fetchMock.mock.calls[1]?.[0]).toBe('/api/admin/fees/promotions');
    expect((fetchMock.mock.calls[1]?.[1] as RequestInit).method).toBe('POST');

    await disableServicePromotion('promo-1');
    expect(fetchMock.mock.calls[2]?.[0]).toBe('/api/admin/fees/promotions/promo-1');
    expect((fetchMock.mock.calls[2]?.[1] as RequestInit).method).toBe('DELETE');

    const quoted = await fetchFeeQuote({
      billerServiceId: 10,
      category: 'Electricity',
      billAmount: 250,
    });
    expect(quoted).toEqual(quote);
    expect(fetchMock.mock.calls[3]?.[0]).toBe(
      '/api/fees/quote?billerServiceId=10&category=Electricity&billAmount=250',
    );
  });
});
