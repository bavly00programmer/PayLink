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

export type AnalyticsDatePreset = 'today' | 'last7Days' | 'thisMonth';

function formatUtcDate(date: Date): string {
  return date.toISOString().slice(0, 10);
}

/** Computes a UTC `from`/`to` range for a quick financial analytics preset. */
export function getAnalyticsPresetRange(
  preset: AnalyticsDatePreset,
  now: Date = new Date(),
): FinancialAnalyticsRange {
  const todayUtc = new Date(Date.UTC(now.getUTCFullYear(), now.getUTCMonth(), now.getUTCDate()));
  const to = formatUtcDate(todayUtc);

  if (preset === 'today') {
    return { from: to, to };
  }
  if (preset === 'last7Days') {
    const fromDate = new Date(todayUtc);
    fromDate.setUTCDate(fromDate.getUTCDate() - 6);
    return { from: formatUtcDate(fromDate), to };
  }
  const monthStart = new Date(Date.UTC(now.getUTCFullYear(), now.getUTCMonth(), 1));
  return { from: formatUtcDate(monthStart), to };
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
