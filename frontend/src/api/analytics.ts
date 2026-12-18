import { apiFetch } from './client';

/** Per-Biller Service payment and failure breakdown within a financial analytics range. */
export interface BillerDailyAnalytics {
  billerServiceId: number;
  paymentCount: number;
  failureCount: number;
  failureRate: number;
  failuresByStatus: Record<string, number>;
}

/** Aggregated financial analytics returned by `GET /admin/analytics/financial`. */
export interface FinancialAnalytics {
  from: string;
  to: string;
  paymentCount: number;
  grossPaymentVolume: number;
  feeRevenue: number;
  agentCommissions: number;
  failureRate: number;
  byBiller: BillerDailyAnalytics[];
}

export interface FinancialAnalyticsRange {
  from: string;
  to: string;
}

/** TanStack Query keys for financial analytics. */
export const analyticsKeys = {
  financial: (range: FinancialAnalyticsRange) =>
    ['analytics', 'financial', range.from, range.to] as const,
};

/**
 * Validates a financial analytics date range. Returns a user-facing error when
 * either bound is missing or `to` precedes `from` (`to >= from` is required,
 * mirroring the backend contract); otherwise null.
 */
export function validateFinancialAnalyticsRange(range: FinancialAnalyticsRange): string | null {
  if (!range.from) return "The 'from' date is required.";
  if (!range.to) return "The 'to' date is required.";
  if (range.to < range.from) return "The 'to' date must be on or after 'from'.";
  return null;
}

/** Fetches financial analytics for a date range via `GET /admin/analytics/financial`. */
export function fetchFinancialAnalytics(
  range: FinancialAnalyticsRange,
  signal?: AbortSignal,
): Promise<FinancialAnalytics> {
  const params = new URLSearchParams({ from: range.from, to: range.to });
  return apiFetch<FinancialAnalytics>(`/admin/analytics/financial?${params.toString()}`, {
    signal,
  });
}
