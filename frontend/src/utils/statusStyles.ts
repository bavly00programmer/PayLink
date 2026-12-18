import type { NotificationStatus, PaymentStatus, RefundRequestStatus } from '../api/payments';

export type PromotionStatus = 'Active' | 'Scheduled' | 'Ended' | 'Disabled';

const BADGE_TONES = {
  success: 'border-emerald-200 bg-emerald-50 text-emerald-800',
  danger: 'border-rose-200 bg-rose-50 text-rose-800',
  warning: 'border-amber-200 bg-amber-50 text-amber-800',
  info: 'border-sky-200 bg-sky-50 text-sky-800',
  neutral: 'border-slate-200 bg-slate-100 text-slate-700',
} as const;

/** Returns unified Tailwind badge classes for a payment status. */
export function getPaymentStatusBadgeClasses(status: PaymentStatus): string {
  switch (status) {
    case 'Completed':
      return BADGE_TONES.success;
    case 'Failed':
    case 'Rejected':
      return BADGE_TONES.danger;
    case 'Unknown':
      return BADGE_TONES.warning;
    default:
      return BADGE_TONES.info;
  }
}

/** Returns unified Tailwind badge classes for a notification delivery status. */
export function getNotificationStatusBadgeClasses(status: NotificationStatus): string {
  switch (status) {
    case 'Sent':
      return BADGE_TONES.success;
    case 'PendingRetry':
      return BADGE_TONES.warning;
    case 'Undelivered':
      return BADGE_TONES.danger;
    default:
      return BADGE_TONES.info;
  }
}

/** Returns unified Tailwind badge classes for a promotion lifecycle status. */
export function getPromotionStatusBadgeClasses(status: PromotionStatus): string {
  switch (status) {
    case 'Active':
      return BADGE_TONES.success;
    case 'Scheduled':
      return BADGE_TONES.warning;
    case 'Ended':
      return BADGE_TONES.neutral;
    case 'Disabled':
      return BADGE_TONES.danger;
  }
}

/** Returns unified Tailwind badge classes for an active/inactive boolean state. */
export function getActiveStatusBadgeClasses(isActive: boolean): string {
  return isActive ? BADGE_TONES.success : BADGE_TONES.neutral;
}

/** Returns unified Tailwind badge classes for a customer account block status. */
export function getAccountStatusBadgeClasses(isBlocked: boolean): string {
  return isBlocked ? BADGE_TONES.danger : BADGE_TONES.success;
}

/** Returns unified Tailwind badge classes for a refund request status. */
export function getRefundRequestStatusBadgeClasses(status: RefundRequestStatus): string {
  switch (status) {
    case 'Approved':
      return BADGE_TONES.success;
    case 'Rejected':
      return BADGE_TONES.danger;
    case 'PendingApproval':
      return BADGE_TONES.warning;
    default:
      return BADGE_TONES.info;
  }
}
