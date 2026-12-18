import { useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { fetchPayments, paymentKeys, type PaymentResponse } from '../api/payments';
import { PaymentReceiptCard } from './PaymentReceiptCard';
import { formatBillerServiceLabel, formatEgp } from '../utils/format';
import { getPaymentStatusBadgeClasses } from '../utils/statusStyles';
import { useReceiptPolling } from '../hooks/useReceiptPolling';

import { RefundRequestForm } from './RefundRequestForm';

function formatPaymentDate(payment: PaymentResponse): string {
  const firstOccurredAt = payment.history[0]?.occurredAt;
  if (!firstOccurredAt) {
    return 'N/A';
  }
  return new Date(firstOccurredAt).toLocaleString();
}

/** Customer payment history list with status badges and expandable full receipt view. */
export function CustomerPaymentHistorySection() {
  const [selectedReference, setSelectedReference] = useState<string | null>(null);

  const paymentsQuery = useQuery({
    queryKey: paymentKeys.list,
    queryFn: ({ signal }) => fetchPayments(signal),
  });

  const payments = paymentsQuery.data ?? [];
  const selectedPayment = payments.find((p) => p.reference === selectedReference) ?? null;
  const { displayedPayment, isPolling, isRefreshing, refreshStatus } =
    useReceiptPolling(selectedPayment);

  return (
    <section
      aria-labelledby="payment-history-heading"
      className="rounded-xl border border-slate-200 bg-white p-6 shadow-sm"
    >
      <div>
        <h2 id="payment-history-heading" className="text-lg font-semibold text-slate-900">
          Payment History
        </h2>
        <p className="mt-1 text-sm text-slate-600">
          Review your past bill payments, inspect full receipts, or request a refund on completed payments.
        </p>
      </div>

      {paymentsQuery.isLoading ? (
        <p className="mt-4 text-sm text-slate-500">Loading payment history...</p>
      ) : paymentsQuery.isError ? (
        <p className="mt-4 text-sm text-rose-700">Unable to load payment history.</p>
      ) : payments.length === 0 ? (
        <p className="mt-4 text-sm text-slate-500">No payments yet.</p>
      ) : (
        <div className="mt-4 overflow-x-auto">
          <table className="min-w-full divide-y divide-slate-200 text-left text-sm">
            <thead>
              <tr className="text-xs font-semibold uppercase tracking-wide text-slate-500">
                <th className="py-2 pr-4">Reference</th>
                <th className="py-2 pr-4">Biller Service</th>
                <th className="py-2 pr-4">Status</th>
                <th className="py-2 pr-4">Total</th>
                <th className="py-2 pr-4">Date</th>
                <th className="py-2 text-right">Actions</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-slate-100">
              {payments.map((payment) => {
                const isSelected = payment.reference === selectedReference;
                return (
                  <tr key={payment.reference}>
                    <td className="py-3 pr-4 font-mono text-xs font-semibold text-slate-900">
                      {payment.reference}
                    </td>
                    <td className="py-3 pr-4 text-xs text-slate-700">
                      {formatBillerServiceLabel(payment)}
                    </td>
                    <td className="py-3 pr-4">
                      <span
                        className={`inline-flex items-center rounded-full border px-2.5 py-0.5 text-xs font-semibold ${getPaymentStatusBadgeClasses(
                          payment.status,
                        )}`}
                      >
                        {payment.status}
                      </span>
                    </td>
                    <td className="py-3 pr-4 font-medium text-slate-900">
                      {formatEgp(payment.totalAmount)}
                    </td>
                    <td className="py-3 pr-4 text-xs text-slate-500">
                      {formatPaymentDate(payment)}
                    </td>
                    <td className="py-3 text-right">
                      <button
                        type="button"
                        onClick={() =>
                          setSelectedReference(isSelected ? null : payment.reference)
                        }
                        className="rounded-lg border border-slate-300 bg-white px-3 py-1 text-xs font-medium text-slate-700 hover:bg-slate-50"
                      >
                        {isSelected ? 'Hide Receipt' : 'View Receipt'}
                      </button>
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      )}

      {displayedPayment && (
        <>
          <PaymentReceiptCard
            payment={displayedPayment}
            isPolling={isPolling}
            onStartNewPayment={() => setSelectedReference(null)}
            actionLabel="Close Receipt"
            onRefreshStatus={refreshStatus}
            isRefreshing={isRefreshing}
          />

          {displayedPayment.status === 'Completed' && (
            <RefundRequestForm
              key={displayedPayment.reference}
              payment={displayedPayment}
            />
          )}
        </>
      )}
    </section>
  );
}
