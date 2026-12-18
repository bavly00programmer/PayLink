import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { setStoredToken } from './session';
import {
  fetchFinancialAnalytics,
  validateFinancialAnalyticsRange,
} from './analytics';
import {
  formatCategorizedFailures,
  formatFailureRate,
} from '../components/AdminFinancialAnalyticsSection';

function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' },
  });
}

describe('financial analytics API client', () => {
  beforeEach(() => {
    sessionStorage.clear();
    setStoredToken('admin-token');
  });

  afterEach(() => {
    vi.restoreAllMocks();
    sessionStorage.clear();
  });

  it('fetches analytics with from/to query parameters', async () => {
    const analytics = {
      from: '2026-12-01',
      to: '2026-12-18',
      paymentCount: 2,
      grossPaymentVolume: 305.5,
      feeRevenue: 5.5,
      agentCommissions: 1.2,
      failureRate: 0.5,
      byBiller: [],
    };
    const fetchMock = vi.spyOn(globalThis, 'fetch').mockResolvedValue(jsonResponse(analytics));

    const result = await fetchFinancialAnalytics({ from: '2026-12-01', to: '2026-12-18' });

    expect(result).toEqual(analytics);
    expect(fetchMock.mock.calls[0]?.[0]).toBe(
      '/api/admin/analytics/financial?from=2026-12-01&to=2026-12-18',
    );
  });

  it('validates the date range with to >= from', () => {
    expect(validateFinancialAnalyticsRange({ from: '', to: '2026-12-18' })).toBe(
      "The 'from' date is required.",
    );
    expect(validateFinancialAnalyticsRange({ from: '2026-12-01', to: '' })).toBe(
      "The 'to' date is required.",
    );
    expect(validateFinancialAnalyticsRange({ from: '2026-12-19', to: '2026-12-18' })).toBe(
      "The 'to' date must be on or after 'from'.",
    );
    expect(validateFinancialAnalyticsRange({ from: '2026-12-18', to: '2026-12-18' })).toBeNull();
    expect(validateFinancialAnalyticsRange({ from: '2026-12-01', to: '2026-12-18' })).toBeNull();
  });

  it('formats failure rates as one-decimal percentages', () => {
    expect(formatFailureRate(0)).toBe('0.0%');
    expect(formatFailureRate(0.5)).toBe('50.0%');
    expect(formatFailureRate(1)).toBe('100.0%');
    expect(formatFailureRate(1 / 3)).toBe('33.3%');
  });

  it('formats categorized failures sorted by category, or None when empty', () => {
    expect(formatCategorizedFailures({ Timeout: 2, BillerRefusal: 1 })).toBe(
      'BillerRefusal: 1, Timeout: 2',
    );
    expect(formatCategorizedFailures({})).toBe('None');
  });
});
