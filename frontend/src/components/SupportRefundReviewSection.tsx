import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  approveRefundRequest,
  fetchPendingRefundRequests,
  rejectRefundRequest,
  supportRefundKeys,
  type RefundRequestDto,
} from '../api/payments';
import { formatEgp, formatError } from '../utils/format';
import { ConfirmDialog } from './ui/ConfirmDialog';

/**
 * SupportEmployee Role Workspace section listing pending refund requests so
 * staff can inspect dispute details and approve or reject each request with
 * a documented rationale.
 */
export function SupportRefundReviewSection() {
  const queryClient = useQueryClient();
  const [rationales, setRationales] = useState<Record<string, string>>({});
  const [validationError, setValidationError] = useState<string | null>(null);
  const [confirmReject, setConfirmReject] = useState<{
    request: RefundRequestDto;
    rationale: string;
  } | null>(null);
  const [actionStatus, setActionStatus] = useState<string | null>(null);

  const pendingQuery = useQuery({
    queryKey: supportRefundKeys.pending,
    queryFn: ({ signal }) => fetchPendingRefundRequests(signal),
  });

  const approveMutation = useMutation({
    mutationFn: ({ request, rationale }: { request: RefundRequestDto; rationale: string }) =>
      approveRefundRequest(request.id, rationale),
    onSuccess: async (_data, { request }) => {
      setActionStatus(`Refund request for ${request.paymentReference} approved.`);
      setRationales((current) => {
        const next = { ...current };
        delete next[request.id];
        return next;
      });
      await queryClient.invalidateQueries({ queryKey: supportRefundKeys.all });
    },
  });

  const rejectMutation = useMutation({
    mutationFn: ({ request, rationale }: { request: RefundRequestDto; rationale: string }) =>
      rejectRefundRequest(request.id, rationale),
    onSuccess: async (_data, { request }) => {
      setActionStatus(`Refund request for ${request.paymentReference} rejected.`);
      setRationales((current) => {
        const next = { ...current };
        delete next[request.id];
        return next;
      });
      await queryClient.invalidateQueries({ queryKey: supportRefundKeys.all });
    },
  });

  function handleReview(request: RefundRequestDto, decision: 'approve' | 'reject') {
    setValidationError(null);
    setActionStatus(null);
    const rationale = (rationales[request.id] ?? '').trim();
    if (!rationale) {
      setValidationError('A rationale is required to approve or reject a refund request.');
      return;
    }
    if (decision === 'approve') {
      approveMutation.mutate({ request, rationale });
    } else {
      setConfirmReject({ request, rationale });
    }
  }

  const pendingRequests = Array.isArray(pendingQuery.data) ? pendingQuery.data : [];
  const isMutating = approveMutation.isPending || rejectMutation.isPending;
  const mutationError =
    validationError ??
    (approveMutation.isError
      ? formatError(approveMutation.error)
      : rejectMutation.isError
        ? formatError(rejectMutation.error)
        : null);

  return (
    <section
      aria-labelledby="support-refund-queue-heading"
      className="space-y-4 rounded-xl border border-slate-200 bg-white p-6 shadow-sm"
    >
      <div>
        <h2 id="support-refund-queue-heading" className="text-lg font-semibold text-slate-900">Pending Refund Requests</h2>
        <p className="mt-1 text-sm text-slate-600">
          Inspect each disputed payment and approve or reject it with a documented rationale.
        </p>
      </div>

      {actionStatus ? (
        <p role="status" className="rounded-md bg-emerald-50 px-3 py-2 text-sm text-emerald-700">
          {actionStatus}
        </p>
      ) : null}

      {mutationError ? (
        <p role="alert" className="rounded-md bg-rose-50 px-3 py-2 text-sm text-rose-700">
          {mutationError}
        </p>
      ) : null}

      {pendingQuery.isLoading ? (
        <p className="text-sm text-slate-500">Loading pending refund requests...</p>
      ) : pendingQuery.isError ? (
        <p role="alert" className="rounded-md bg-rose-50 px-3 py-2 text-sm text-rose-700">
          {formatError(pendingQuery.error)}
        </p>
      ) : pendingRequests.length === 0 ? (
        <p className="text-sm text-slate-500">No pending refund requests.</p>
      ) : (
        <ul className="divide-y divide-slate-100">
          {pendingRequests.map((request) => {
            const inputId = `refund-rationale-${request.id}`;
            return (
              <li key={request.id} className="py-4">
                <div className="flex flex-wrap items-start justify-between gap-3">
                  <div>
                    <p className="font-medium text-slate-900">{request.paymentReference}</p>
                    <p className="mt-0.5 text-xs text-slate-500">
                      Customer {request.customerId} · Requested{' '}
                      {new Date(request.requestedAtUtc).toLocaleString()}
                    </p>
                  </div>
                  <span className="rounded-full bg-sky-50 px-2.5 py-0.5 text-xs font-medium text-sky-800">
                    {formatEgp(request.amount)}
                  </span>
                </div>

                <p className="mt-2 text-sm text-slate-600">
                  <span className="font-medium text-slate-700">Dispute reason:</span>{' '}
                  {request.disputeReason}
                </p>

                <div className="mt-3 flex flex-wrap items-end gap-3">
                  <div className="min-w-64 flex-1">
                    <label
                      htmlFor={inputId}
                      className="block text-xs font-medium text-slate-700"
                    >
                      Rationale for {request.paymentReference}
                    </label>
                    <input
                      id={inputId}
                      type="text"
                      value={rationales[request.id] ?? ''}
                      onChange={(e) =>
                        setRationales((current) => ({ ...current, [request.id]: e.target.value }))
                      }
                      placeholder="Documented rationale (required)"
                      className="mt-1 w-full rounded-md border border-slate-300 bg-white px-3 py-1.5 text-sm text-slate-900 focus:border-indigo-500 focus:outline-none focus-visible:ring-2 focus-visible:ring-indigo-500 focus-visible:ring-offset-1"
                    />
                  </div>
                  <button
                    type="button"
                    disabled={isMutating}
                    onClick={() => handleReview(request, 'approve')}
                    className="rounded-md bg-indigo-600 px-3 py-1.5 text-sm font-medium text-white hover:bg-indigo-700 disabled:opacity-50"
                  >
                    Approve Refund
                  </button>
                  <button
                    type="button"
                    disabled={isMutating}
                    onClick={() => handleReview(request, 'reject')}
                    className="rounded-md border border-rose-200 bg-rose-50 px-3 py-1.5 text-sm font-medium text-rose-700 hover:bg-rose-100 disabled:opacity-50"
                  >
                    Reject Refund
                  </button>
                </div>
              </li>
            );
          })}
        </ul>
      )}
      <ConfirmDialog
        open={confirmReject !== null}
        title="Reject Refund"
        description={
          confirmReject
            ? `Reject refund request for ${confirmReject.request.paymentReference} (${formatEgp(confirmReject.request.amount)})? This action cannot be undone.`
            : ''
        }
        confirmLabel="Reject Refund"
        isPending={rejectMutation.isPending}
        onCancel={() => setConfirmReject(null)}
        onConfirm={() => {
          if (!confirmReject) return;
          rejectMutation.mutate(confirmReject);
          setConfirmReject(null);
        }}
      />
    </section>
  );
}
