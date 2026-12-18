/** Formats a numeric amount in the given currency, optionally with an explicit +/- sign for ledger entries. */
export function formatMoney(amount: number, currency = 'EGP', signed = false): string {
  const prefix = signed ? (amount > 0 ? '+' : amount < 0 ? '-' : '') : '';
  const value = signed ? Math.abs(amount) : amount;
  return `${prefix}${currency} ${value.toFixed(2)}`;
}

/** Formats a numeric amount in Egyptian Pounds. */
export function formatEgp(amount: number): string {
  return formatMoney(amount, 'EGP');
}

/** Formats a UTC ISO timestamp into a readable local date/time string, falling back to the raw value if invalid. */
export function formatUtcTimestamp(isoUtc: string): string {
  const date = new Date(isoUtc);
  if (Number.isNaN(date.getTime())) {
    return isoUtc;
  }
  return date.toLocaleString(undefined, {
    year: 'numeric',
    month: 'short',
    day: 'numeric',
    hour: '2-digit',
    minute: '2-digit',
  });
}

/** Formats a 0–1 failure rate as a one-decimal percentage (e.g. `50.0%`). */
export function formatFailureRate(failureRate: number): string {
  return `${(failureRate * 100).toFixed(1)}%`;
}

/**
 * Formats categorized failure counts as `Category: count` pairs ordered by
 * category name (e.g. `BillerRefusal: 1, Timeout: 2`), or `None` when empty.
 */
export function formatCategorizedFailures(failuresByStatus: Record<string, number>): string {
  const entries = Object.entries(failuresByStatus).sort(([a], [b]) => a.localeCompare(b));
  if (entries.length === 0) return 'None';
  return entries.map(([category, count]) => `${category}: ${count}`).join(', ');
}

/** Formats a payment's Biller and Biller Service label with an ID fallback. */
export function formatBillerServiceLabel(payment: {
  billerName?: string | null;
  serviceName?: string | null;
  billerServiceId: number;
}): string {
  if (payment.billerName && payment.serviceName) {
    return `${payment.billerName} — ${payment.serviceName}`;
  }
  return payment.billerName ?? payment.serviceName ?? `Service #${payment.billerServiceId}`;
}

/** Extracts a readable error message from an unknown thrown value. */
export function formatError(err: unknown, fallback = 'An unexpected error occurred.'): string {
  if (err instanceof Error && err.message) {
    return err.message;
  }
  return fallback;
}
