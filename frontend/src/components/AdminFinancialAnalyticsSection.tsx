import { useMemo, useState, type FormEvent } from 'react';
import { useQuery } from '@tanstack/react-query';
import {
  analyticsKeys,
  fetchFinancialAnalytics,
  getAnalyticsPresetRange,
  validateFinancialAnalyticsRange,
  type AnalyticsDatePreset,
  type FinancialAnalyticsRange,
} from '../api/analytics';
import { billerCatalogKeys, fetchAdminBillers } from '../api/billers';
import {
  formatCategorizedFailures,
  formatEgp,
  formatError,
  formatFailureRate,
} from '../utils/format';

const ANALYTICS_PRESETS: ReadonlyArray<{ id: AnalyticsDatePreset; label: string }> = [
  { id: 'today', label: 'Today' },
  { id: 'last7Days', label: 'Last 7 Days' },
  { id: 'thisMonth', label: 'This Month' },
];

/**
 * Admin Role Workspace section for viewing financial KPIs and the per-biller
 * failure breakdown for a selected date range.
 */
export function AdminFinancialAnalyticsSection() {
  const [initialRange] = useState<FinancialAnalyticsRange>(() => getAnalyticsPresetRange('today'));
  const [fromDate, setFromDate] = useState(initialRange.from);
  const [toDate, setToDate] = useState(initialRange.to);
  const [appliedRange, setAppliedRange] = useState<FinancialAnalyticsRange | null>(initialRange);
  const [formError, setFormError] = useState<string | null>(null);

  // Resolves Biller Service ids in the breakdown to catalog names when available.
  const billersQuery = useQuery({
    queryKey: billerCatalogKeys.adminBillers,
    queryFn: ({ signal }) => fetchAdminBillers(signal),
  });

  const serviceNamesById = useMemo(() => {
    const names = new Map<number, string>();
    const billers = Array.isArray(billersQuery.data) ? billersQuery.data : [];
    for (const biller of billers) {
      for (const service of biller.services ?? []) {
        names.set(service.serviceId, `${service.billerName} — ${service.name}`);
      }
    }
    return names;
  }, [billersQuery.data]);

  const analyticsQuery = useQuery({
    queryKey: analyticsKeys.financial(appliedRange ?? { from: '', to: '' }),
    queryFn: ({ signal }) => fetchFinancialAnalytics(appliedRange!, signal),
    enabled: appliedRange !== null,
  });

  function applyPreset(preset: AnalyticsDatePreset) {
    const range = getAnalyticsPresetRange(preset);
    setFromDate(range.from);
    setToDate(range.to);
    setFormError(null);
    setAppliedRange(range);
  }

  function handleSubmit(e: FormEvent) {
    e.preventDefault();
    const validationError = validateFinancialAnalyticsRange({ from: fromDate, to: toDate });
    if (validationError) {
      setFormError(validationError);
      setAppliedRange(null);
      return;
    }
    setFormError(null);
    setAppliedRange({ from: fromDate, to: toDate });
  }

  const analytics = analyticsQuery.data;

  return (
    <section
      aria-labelledby="admin-analytics-heading"
      className="space-y-6 rounded-xl border border-slate-200 bg-white p-6 shadow-sm"
    >
      <div>
        <h2 id="admin-analytics-heading" className="text-lg font-semibold text-slate-900">
          Financial Analytics
        </h2>
        <p className="mt-1 text-sm text-slate-600">
          View payment volume, Service Fee revenue, agent commissions, and failure rates for a
          selected date range.
        </p>
      </div>

      <form
        onSubmit={handleSubmit}
        className="space-y-3 rounded-lg border border-slate-200 bg-slate-50 p-4"
      >
        <div className="flex flex-wrap items-center justify-between gap-2">
          <h3 className="text-sm font-semibold text-slate-900">Date Range</h3>
          <div className="flex flex-wrap gap-2" role="group" aria-label="Date range presets">
            {ANALYTICS_PRESETS.map((preset) => (
              <button
                key={preset.id}
                type="button"
                onClick={() => applyPreset(preset.id)}
                className="rounded-md border border-slate-300 bg-white px-2.5 py-1 text-xs font-medium text-slate-700 hover:bg-slate-100"
              >
                {preset.label}
              </button>
            ))}
          </div>
        </div>
        <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-3">
          <div>
            <label
              htmlFor="analytics-from-date"
              className="block text-xs font-medium text-slate-700"
            >
              From Date
            </label>
            <input
              id="analytics-from-date"
              type="date"
              value={fromDate}
              onChange={(e) => setFromDate(e.target.value)}
              className="mt-1 w-full rounded-md border border-slate-300 bg-white px-3 py-1.5 text-sm text-slate-900 focus:border-indigo-500 focus:outline-none focus-visible:ring-2 focus-visible:ring-indigo-500 focus-visible:ring-offset-1"
            />
          </div>
          <div>
            <label htmlFor="analytics-to-date" className="block text-xs font-medium text-slate-700">
              To Date
            </label>
            <input
              id="analytics-to-date"
              type="date"
              value={toDate}
              onChange={(e) => setToDate(e.target.value)}
              className="mt-1 w-full rounded-md border border-slate-300 bg-white px-3 py-1.5 text-sm text-slate-900 focus:border-indigo-500 focus:outline-none focus-visible:ring-2 focus-visible:ring-indigo-500 focus-visible:ring-offset-1"
            />
          </div>
        </div>

        {formError ? (
          <p role="alert" className="text-sm text-rose-600">
            {formError}
          </p>
        ) : null}

        <button
          type="submit"
          disabled={analyticsQuery.isFetching}
          className="rounded-md bg-indigo-600 px-4 py-1.5 text-sm font-medium text-white hover:bg-indigo-700 disabled:opacity-50"
        >
          {analyticsQuery.isFetching ? 'Loading...' : 'View Analytics'}
        </button>
      </form>

      {analyticsQuery.isFetching ? (
        <p className="text-sm text-slate-500">Loading financial analytics...</p>
      ) : null}
      {analyticsQuery.isError ? (
        <p role="alert" className="rounded-md bg-rose-50 px-3 py-2 text-sm text-rose-700">
          {formatError(analyticsQuery.error)}
        </p>
      ) : null}

      {analytics ? (
        <div data-testid="financial-analytics-results" className="space-y-6">
          <dl className="grid gap-3 sm:grid-cols-2 lg:grid-cols-5">
            <div className="rounded-lg border border-slate-200 bg-slate-50 p-4">
              <dt className="text-xs font-medium text-slate-500">Completed Payments</dt>
              <dd className="mt-0.5 text-base font-semibold text-slate-900">
                {analytics.paymentCount}
              </dd>
            </div>
            <div className="rounded-lg border border-slate-200 bg-slate-50 p-4">
              <dt className="text-xs font-medium text-slate-500">Gross Payment Volume</dt>
              <dd className="mt-0.5 text-base font-semibold text-slate-900">
                {formatEgp(analytics.grossPaymentVolume)}
              </dd>
            </div>
            <div className="rounded-lg border border-slate-200 bg-slate-50 p-4">
              <dt className="text-xs font-medium text-slate-500">Service Fee Revenue</dt>
              <dd className="mt-0.5 text-base font-semibold text-slate-900">
                {formatEgp(analytics.feeRevenue)}
              </dd>
            </div>
            <div className="rounded-lg border border-slate-200 bg-slate-50 p-4">
              <dt className="text-xs font-medium text-slate-500">Agent Commissions</dt>
              <dd className="mt-0.5 text-base font-semibold text-slate-900">
                {formatEgp(analytics.agentCommissions)}
              </dd>
            </div>
            <div className="rounded-lg border border-slate-200 bg-slate-50 p-4">
              <dt className="text-xs font-medium text-slate-500">Failure Rate</dt>
              <dd className="mt-0.5 text-base font-semibold text-slate-900">
                {formatFailureRate(analytics.failureRate)}
              </dd>
            </div>
          </dl>

          <div className="overflow-x-auto">
            <h4 className="text-xs font-semibold uppercase tracking-wide text-slate-600">
              Per-Biller Breakdown
            </h4>
            {analytics.byBiller.length === 0 ? (
              <p className="mt-2 text-sm text-slate-500">
                No payment activity in this date range.
              </p>
            ) : (
              <table
                aria-label="Per-biller breakdown"
                className="mt-2 min-w-full divide-y divide-slate-200 text-sm"
              >
                <thead>
                  <tr className="text-left text-xs font-semibold uppercase tracking-wide text-slate-500">
                    <th className="py-2 pr-4">Biller Service</th>
                    <th className="py-2 pr-4">Payments</th>
                    <th className="py-2 pr-4">Failures</th>
                    <th className="py-2 pr-4">Failure Rate</th>
                    <th className="py-2">Failure Reasons</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-slate-100">
                  {analytics.byBiller.map((biller) => (
                    <tr key={biller.billerServiceId}>
                      <td className="py-3 pr-4 text-slate-900">
                        {serviceNamesById.get(biller.billerServiceId) ??
                          `Biller Service #${biller.billerServiceId}`}
                      </td>
                      <td className="py-3 pr-4 text-slate-600">{biller.paymentCount}</td>
                      <td className="py-3 pr-4 text-slate-600">{biller.failureCount}</td>
                      <td className="py-3 pr-4 text-slate-600">
                        {formatFailureRate(biller.failureRate)}
                      </td>
                      <td className="py-3 text-slate-600">
                        {formatCategorizedFailures(biller.failuresByStatus)}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            )}
          </div>
        </div>
      ) : null}
    </section>
  );
}
