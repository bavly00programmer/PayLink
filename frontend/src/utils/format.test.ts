import { describe, expect, it } from 'vitest';
import {
  formatCategorizedFailures,
  formatEgp,
  formatError,
  formatFailureRate,
  formatMoney,
  formatUtcTimestamp,
} from './format';
import {
  getActiveStatusBadgeClasses,
  getNotificationStatusBadgeClasses,
  getPaymentStatusBadgeClasses,
} from './statusStyles';

describe('format utilities', () => {
  it('formats EGP currency amounts with two decimals', () => {
    expect(formatEgp(0)).toBe('EGP 0.00');
    expect(formatEgp(125.5)).toBe('EGP 125.50');
  });

  it('formats signed and unsigned ledger money amounts', () => {
    expect(formatMoney(100, 'EGP')).toBe('EGP 100.00');
    expect(formatMoney(50, 'EGP', true)).toBe('+EGP 50.00');
    expect(formatMoney(-25.5, 'EGP', true)).toBe('-EGP 25.50');
    expect(formatMoney(0, 'EGP', true)).toBe('EGP 0.00');
  });

  it('formats valid UTC timestamps and falls back to raw input for invalid dates', () => {
    expect(formatUtcTimestamp('not-a-date')).toBe('not-a-date');
    const formatted = formatUtcTimestamp('2026-12-18T10:30:00Z');
    expect(formatted).not.toBe('2026-12-18T10:30:00Z');
    expect(formatted.length).toBeGreaterThan(0);
  });

  it('formats failure rates and categorized failures', () => {
    expect(formatFailureRate(0.25)).toBe('25.0%');
    expect(formatCategorizedFailures({ Timeout: 2, BillerRefusal: 1 })).toBe(
      'BillerRefusal: 1, Timeout: 2',
    );
    expect(formatCategorizedFailures({})).toBe('None');
  });

  it('extracts message from Error instances or returns fallback', () => {
    expect(formatError(new Error('Boom'))).toBe('Boom');
    expect(formatError('unknown', 'Fallback')).toBe('Fallback');
  });
});

describe('statusStyles utilities', () => {
  it('returns distinct badge classes for payment statuses', () => {
    expect(getPaymentStatusBadgeClasses('Completed')).toContain('emerald');
    expect(getPaymentStatusBadgeClasses('Failed')).toContain('rose');
    expect(getPaymentStatusBadgeClasses('Rejected')).toContain('rose');
    expect(getPaymentStatusBadgeClasses('Unknown')).toContain('amber');
    expect(getPaymentStatusBadgeClasses('Pending')).toContain('sky');
  });

  it('returns distinct badge classes for notification and active statuses', () => {
    expect(getNotificationStatusBadgeClasses('Sent')).toContain('emerald');
    expect(getNotificationStatusBadgeClasses('PendingRetry')).toContain('amber');
    expect(getNotificationStatusBadgeClasses('Undelivered')).toContain('rose');
    expect(getActiveStatusBadgeClasses(true)).toContain('emerald');
    expect(getActiveStatusBadgeClasses(false)).toContain('slate');
  });
});
