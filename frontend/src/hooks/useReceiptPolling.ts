import { useCallback, useEffect, useRef, useState } from 'react';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { agentKeys } from '../api/agents';
import {
  fetchPaymentByReference,
  isPendingPaymentStatus,
  paymentKeys,
  type PaymentResponse,
} from '../api/payments';
import { walletKeys } from '../api/wallet';

/**
 * Polls a selected non-terminal history payment until it reaches a terminal status,
 * and exposes a manual refresh helper for Unknown payments.
 */
export function useReceiptPolling(selectedPayment: PaymentResponse | null) {
  const queryClient = useQueryClient();
  const refreshedRefs = useRef<Set<string>>(new Set());
  const [isRefreshing, setIsRefreshing] = useState(false);

  const pollingEnabled = Boolean(
    selectedPayment && isPendingPaymentStatus(selectedPayment.status),
  );

  const pollingQuery = useQuery({
    queryKey: paymentKeys.byReference(selectedPayment?.reference ?? ''),
    queryFn: ({ signal }) => fetchPaymentByReference(selectedPayment!.reference, signal),
    enabled: pollingEnabled,
    refetchInterval: (query) => {
      const status = query.state.data?.status ?? selectedPayment?.status;
      return status && isPendingPaymentStatus(status) ? 1500 : false;
    },
  });

  const invalidateRelatedCaches = useCallback(() => {
    void queryClient.invalidateQueries({ queryKey: paymentKeys.list });
    void queryClient.invalidateQueries({ queryKey: walletKeys.balance });
    void queryClient.invalidateQueries({ queryKey: walletKeys.ledger });
    void queryClient.invalidateQueries({ queryKey: agentKeys.commissions });
  }, [queryClient]);

  useEffect(() => {
    const data = pollingQuery.data;
    if (!data || isPendingPaymentStatus(data.status)) {
      return;
    }
    if (refreshedRefs.current.has(data.reference)) {
      return;
    }
    refreshedRefs.current.add(data.reference);
    invalidateRelatedCaches();
  }, [pollingQuery.data, invalidateRelatedCaches]);

  const displayedPayment =
    selectedPayment && pollingQuery.data?.reference === selectedPayment.reference
      ? pollingQuery.data
      : selectedPayment;

  const isPolling = Boolean(
    displayedPayment && isPendingPaymentStatus(displayedPayment.status),
  );

  const refreshStatus = useCallback(async () => {
    if (!selectedPayment) {
      return;
    }
    setIsRefreshing(true);
    try {
      const latest = await queryClient.fetchQuery({
        queryKey: paymentKeys.byReference(selectedPayment.reference),
        queryFn: ({ signal }) => fetchPaymentByReference(selectedPayment.reference, signal),
      });
      if (!isPendingPaymentStatus(latest.status)) {
        invalidateRelatedCaches();
      }
    } finally {
      setIsRefreshing(false);
    }
  }, [selectedPayment, queryClient, invalidateRelatedCaches]);

  return {
    displayedPayment,
    isPolling,
    isRefreshing,
    refreshStatus,
  };
}
