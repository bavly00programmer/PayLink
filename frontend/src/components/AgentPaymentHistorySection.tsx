import { useMemo, useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { agentKeys, fetchAgentCommissions, type AgentCommissionResult } from '../api/agents';
import { fetchPayments, paymentKeys, type PaymentResponse } from '../api/payments';
import { useReceiptPolling } from '../hooks/useReceiptPolling';
import { PaymentReceiptCard } from './PaymentReceiptCard';
import { formatBillerServiceLabel, formatEgp } from '../utils/format';
import { getPaymentStatusBadgeClasses } from '../utils/statusStyles';

function formatPaymentDate(payment: PaymentResponse): string {
  const firstOccurredAt = payment.history[0]?.occurredAt;
  return firstOccurredAt ? new Date(firstOccurredAt).toLocaleString() : 'N/A';
}

function getCommissionBadgeClasses(status: string): string {
  switch (status) {
    case 'Credited':
      return 'bg-emerald-50 text-emerald-700 border-emerald-200';
    case 'PendingCredit':
    case 'AwaitingOutcome':
      return 'bg-amber-50 text-amber-700 border-amber-200';
    case 'NotEligible':
      return 'bg-slate-100 text-slate-600 border-slate-200';
    default:
      return 'bg-slate-100 text-slate-700 border-slate-200';
  }
}

/** Agent initiated payment history list from GET /payments with earned commission visibility. */
export function AgentPaymentHistorySection() {
  const [selectedReference, setSelectedReference] = useState<string | null>(null);

  const paymentsQuery = useQuery({
    queryKey: paymentKeys.list,
    queryFn: ({ signal }) => fetchPayments(signal),
  });

  const commissionsQuery = useQuery({
    queryKey: agentKeys.commissions,
    queryFn: ({ signal }) => fetchAgentCommissions(signal),
  });

  const commissionByReference = useMemo(() => {
    const map = new Map<string, AgentCommissionResult>();
    for (const item of commissionsQuery.data ?? []) {
      map.set(item.paymentReference, item);
    }
    return map;
  }, [commissionsQuery.data]);

  const totalCreditedCommission = useMemo(() => {
    return (commissionsQuery.data ?? [])
      .filter((c) => c.status === 'Credited')
      .reduce((sum, c) => sum + c.amount, 0);
  }, [commissionsQuery.data]);

  const payments = paymentsQuery.data ?? [];
  const selectedPayment = payments.find((p) => p.reference === selectedReference) ?? null;
  const { displayedPayment, isPolling, isRefreshing, refreshStatus } =
    useReceiptPolling(selectedPayment);

  return (
    <section
      aria-labelledby="agent-payment-history-heading"
      className="rounded-xl border border-slate-200 bg-white p-6 shadow-sm"
    >
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div>
          <h2 id="agent-payment-history-heading" className="text-lg font-semibold text-slate-900">
            Agent Payment History & Commissions
          </h2>
          <p className="mt-1 text-sm text-slate-600">
            Payments initiated on behalf of customers and their earned agent commission status.
          </p>
        </div>

        <div className="rounded-lg border border-emerald-200 bg-emerald-50 px-3.5 py-2 text-right">
          <p className="text-xs font-medium text-emerald-800">Total Credited Commission</p>
          <p className="text-base font-bold text-emerald-900">
            {formatEgp(totalCreditedCommission)}
          </p>
        </div>
      </div>

      {paymentsQuery.isLoading ? (
        <p className="mt-4 text-sm text-slate-500">Loading agent payment history...</p>
      ) : paymentsQuery.isError ? (
        <p className="mt-4 text-sm text-rose-700">Unable to load agent payment history.</p>
      ) : payments.length === 0 ? (
        <p className="mt-4 text-sm text-slate-500">No agent-initiated payments yet.</p>
      ) : (
        <div className="mt-4 overflow-x-auto">
          <table className="min-w-full divide-y divide-slate-200 text-left text-sm">
            <thead>
              <tr className="text-xs font-semibold uppercase tracking-wide text-slate-500">
                <th className="py-2 pr-4">Reference</th>
                <th className="py-2 pr-4">Customer</th>
                <th className="py-2 pr-4">Biller Service</th>
                <th className="py-2 pr-4">Status</th>
                <th className="py-2 pr-4">Total</th>
                <th className="py-2 pr-4">Commission</th>
                <th className="py-2 pr-4">Date</th>
                <th className="py-2 text-right">Actions</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-slate-100">
              {payments.map((payment) => {
                const isSelected = payment.reference === selectedReference;
                const commission = commissionByReference.get(payment.reference);

                return (
                  <tr key={payment.reference}>
                    <td className="py-3 pr-4 font-mono text-xs font-semibold text-slate-900">
                      {payment.reference}
                    </td>
                    <td className="py-3 pr-4 text-xs text-slate-700">
                      {payment.customerName || payment.customerEmail ? (
                        <div>
                          {payment.customerName && (
                            <p className="font-medium text-slate-900">{payment.customerName}</p>
                          )}
                          {payment.customerEmail && (
                            <p className="text-slate-600">{payment.customerEmail}</p>
                          )}
                        </div>
                      ) : (
                        <span className="font-mono">{payment.customerId}</span>
                      )}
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
                    <td className="py-3 pr-4">
                      {commissionsQuery.isLoading ? (
                        <span className="text-xs text-slate-400">Loading...</span>
                      ) : commissionsQuery.isError ? (
                        <span className="text-xs text-rose-600">Unavailable</span>
                      ) : commission ? (
                        <div className="flex flex-wrap items-center gap-1.5">
                          <span className="font-medium text-slate-900">
                            {formatEgp(commission.amount)}
                          </span>
                          <span
                            className={`inline-flex items-center rounded-full border px-2 py-0.5 text-xs font-semibold ${getCommissionBadgeClasses(
                              commission.status,
                            )}`}
                          >
                            {commission.status}
                          </span>
                        </div>
                      ) : (
                        <span className="text-xs text-slate-400">—</span>
                      )}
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
        <div className="mt-4">
          <PaymentReceiptCard
            payment={displayedPayment}
            isPolling={isPolling}
            onStartNewPayment={() => setSelectedReference(null)}
            actionLabel="Close Receipt"
            onRefreshStatus={refreshStatus}
            isRefreshing={isRefreshing}
          />
        </div>
      )}
    </section>
  );
}
