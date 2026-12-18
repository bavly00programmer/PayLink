import { useState, type FormEvent, type ReactNode } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  adminAccountKeys,
  blockCustomer,
  fetchAdminCustomers,
  unblockCustomer,
  type AdminCustomerSummary,
} from '../api/adminAccounts';
import { formatError, formatUtcTimestamp } from '../utils/format';
import { getAccountStatusBadgeClasses } from '../utils/statusStyles';
import { BUTTON_VARIANTS, INPUT_CLASSES } from '../utils/uiStyles';
import { ConfirmDialog } from './ui/ConfirmDialog';

interface CustomerSearchAndBlockTableProps {
  searchInputId: string;
  externalStatus?: string | null;
  externalError?: string | null;
  isExternalMutating?: boolean;
  onActionStart?: () => void;
  renderExtraActions?: (customer: AdminCustomerSummary, isMutating: boolean) => ReactNode;
}

function formatVelocityBlockExpiry(blockedUntilUtc: string): string {
  const targetMs = Date.parse(blockedUntilUtc);
  if (!Number.isFinite(targetMs)) {
    return `Velocity block until ${blockedUntilUtc}`;
  }
  const diffMs = targetMs - Date.now();
  const formatted = formatUtcTimestamp(blockedUntilUtc);
  if (diffMs > 0) {
    const minutes = Math.max(1, Math.ceil(diffMs / 60_000));
    return `Velocity block · ${minutes}m left (until ${formatted})`;
  }
  return `Velocity block expired (${formatted})`;
}

/**
 * Shared customer search-and-block table serving Admin and Support Role Workspaces,
 * including temporary velocity-block (`blockedUntilUtc`) expiry display and block confirmation.
 */
export function CustomerSearchAndBlockTable({
  searchInputId,
  externalStatus = null,
  externalError = null,
  isExternalMutating = false,
  onActionStart,
  renderExtraActions,
}: CustomerSearchAndBlockTableProps) {
  const queryClient = useQueryClient();
  const [searchInput, setSearchInput] = useState('');
  const [submittedQuery, setSubmittedQuery] = useState('');
  const [actionStatus, setActionStatus] = useState<string | null>(null);
  const [actionError, setActionError] = useState<string | null>(null);
  const [confirmBlockCustomer, setConfirmBlockCustomer] = useState<AdminCustomerSummary | null>(
    null,
  );

  const customersQuery = useQuery({
    queryKey: adminAccountKeys.customers(submittedQuery),
    queryFn: ({ signal }) => fetchAdminCustomers(submittedQuery, signal),
  });

  const blockToggleMutation = useMutation({
    mutationFn: (customer: AdminCustomerSummary) =>
      customer.isBlocked ? unblockCustomer(customer.userId) : blockCustomer(customer.userId),
    onMutate: () => {
      setActionStatus(null);
      setActionError(null);
      onActionStart?.();
    },
    onSuccess: async (_data, customer) => {
      setActionStatus(
        customer.isBlocked ? `${customer.fullName} unblocked.` : `${customer.fullName} blocked.`,
      );
      await queryClient.invalidateQueries({ queryKey: adminAccountKeys.allCustomers });
    },
    onError: (err) => setActionError(formatError(err)),
  });

  function handleSearchSubmit(e: FormEvent) {
    e.preventDefault();
    setSubmittedQuery(searchInput.trim());
  }

  const customers = Array.isArray(customersQuery.data) ? customersQuery.data : [];
  const isMutating = blockToggleMutation.isPending || isExternalMutating;
  const displayedStatus = externalStatus ?? actionStatus;
  const displayedError = externalError ?? actionError;

  return (
    <div className="space-y-4">
      <form onSubmit={handleSearchSubmit} className="flex flex-wrap items-end gap-3">
        <div className="min-w-64 flex-1">
          <label htmlFor={searchInputId} className="block text-xs font-medium text-slate-700">
            Search customers
          </label>
          <input
            id={searchInputId}
            type="text"
            value={searchInput}
            onChange={(e) => setSearchInput(e.target.value)}
            placeholder="Email, name, phone, or customer ID"
            className={`mt-1 ${INPUT_CLASSES}`}
          />
        </div>
        <button type="submit" className={BUTTON_VARIANTS.primary}>
          Search
        </button>
      </form>

      {displayedStatus ? (
        <p role="status" className="rounded-md bg-emerald-50 px-3 py-2 text-sm text-emerald-700">
          {displayedStatus}
        </p>
      ) : null}

      {displayedError ? (
        <p role="alert" className="rounded-md bg-rose-50 px-3 py-2 text-sm text-rose-700">
          {displayedError}
        </p>
      ) : null}

      {customersQuery.isLoading ? (
        <p className="text-sm text-slate-500">Loading customers...</p>
      ) : customersQuery.isError ? (
        <p role="alert" className="rounded-md bg-rose-50 px-3 py-2 text-sm text-rose-700">
          {formatError(customersQuery.error)}
        </p>
      ) : customers.length === 0 ? (
        <p className="text-sm text-slate-500">No customers matched your search.</p>
      ) : (
        <div className="overflow-x-auto">
          <table className="min-w-full divide-y divide-slate-200 text-sm">
            <thead>
              <tr className="text-left text-xs font-semibold uppercase tracking-wide text-slate-500">
                <th className="py-2 pr-4">Customer</th>
                <th className="py-2 pr-4">Phone</th>
                <th className="py-2 pr-4">Verification</th>
                <th className="py-2 pr-4">Status</th>
                <th className="py-2 text-right">Actions</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-slate-100">
              {customers.map((customer) => {
                const isVelocityBlocked =
                  !customer.isBlocked &&
                  customer.blockedUntilUtc !== null &&
                  Date.parse(customer.blockedUntilUtc) > Date.now();

                return (
                  <tr key={customer.userId}>
                    <td className="py-3 pr-4">
                      <p className="font-medium text-slate-900">{customer.fullName}</p>
                      <p className="text-xs text-slate-500">{customer.email}</p>
                    </td>
                    <td className="py-3 pr-4 text-slate-600">{customer.phoneNumber ?? '—'}</td>
                    <td className="py-3 pr-4">
                      <span className="rounded-full border border-slate-200 bg-slate-100 px-2.5 py-0.5 text-xs font-medium text-slate-700">
                        {customer.verificationLevel}
                      </span>
                    </td>
                    <td className="py-3 pr-4">
                      <div className="flex flex-col items-start gap-1">
                        <span
                          className={`rounded-full border px-2.5 py-0.5 text-xs font-medium ${
                            isVelocityBlocked
                              ? 'border-amber-200 bg-amber-50 text-amber-800'
                              : getAccountStatusBadgeClasses(customer.isBlocked)
                          }`}
                        >
                          {customer.isBlocked
                            ? 'Blocked'
                            : isVelocityBlocked
                              ? 'Velocity Blocked'
                              : 'Active'}
                        </span>
                        {customer.blockedUntilUtc ? (
                          <span className="text-xs text-amber-700">
                            {formatVelocityBlockExpiry(customer.blockedUntilUtc)}
                          </span>
                        ) : null}
                      </div>
                    </td>
                    <td className="py-3 text-right">
                      <div className="inline-flex flex-wrap justify-end gap-2">
                        {renderExtraActions?.(customer, isMutating)}
                        <button
                          type="button"
                          disabled={isMutating}
                          onClick={() => {
                            if (customer.isBlocked) {
                              blockToggleMutation.mutate(customer);
                            } else {
                              setConfirmBlockCustomer(customer);
                            }
                          }}
                          className={`rounded-md border px-2.5 py-1 text-xs font-medium disabled:opacity-50 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-indigo-500 focus-visible:ring-offset-1 ${
                            customer.isBlocked
                              ? 'border-emerald-200 bg-emerald-50 text-emerald-700 hover:bg-emerald-100'
                              : 'border-rose-200 bg-rose-50 text-rose-700 hover:bg-rose-100'
                          }`}
                        >
                          {customer.isBlocked ? 'Unblock' : 'Block'}
                        </button>
                      </div>
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      )}

      <ConfirmDialog
        open={confirmBlockCustomer !== null}
        title="Block Customer"
        description={
          confirmBlockCustomer
            ? `Block ${confirmBlockCustomer.fullName} (${confirmBlockCustomer.email})? They will be unable to sign in or perform wallet and bill-payment actions until unblocked.`
            : ''
        }
        confirmLabel="Block Customer"
        isPending={blockToggleMutation.isPending}
        onCancel={() => setConfirmBlockCustomer(null)}
        onConfirm={() => {
          if (!confirmBlockCustomer) return;
          blockToggleMutation.mutate(confirmBlockCustomer);
          setConfirmBlockCustomer(null);
        }}
      />
    </div>
  );
}
