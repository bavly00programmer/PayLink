import { useState, type FormEvent } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  adminAccountKeys,
  blockCustomer,
  fetchAdminCustomers,
  unblockCustomer,
  type AdminCustomerSummary,
} from '../api/adminAccounts';
import { ApiError } from '../api/client';

function formatError(err: unknown): string {
  if (err instanceof ApiError || err instanceof Error) {
    return err.message;
  }
  return 'An unexpected error occurred.';
}

/**
 * SupportEmployee Role Workspace section for searching customer accounts and
 * blocking or unblocking them (shared Admin/Support account endpoints).
 */
export function SupportCustomerAccountSection() {
  const queryClient = useQueryClient();
  const [searchInput, setSearchInput] = useState('');
  const [submittedQuery, setSubmittedQuery] = useState('');
  const [actionStatus, setActionStatus] = useState<string | null>(null);
  const [actionError, setActionError] = useState<string | null>(null);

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
    },
    onSuccess: async (_data, customer) => {
      setActionStatus(
        customer.isBlocked
          ? `${customer.fullName} unblocked.`
          : `${customer.fullName} blocked.`,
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

  return (
    <section
      aria-labelledby="support-customer-accounts-heading"
      className="space-y-4 rounded-xl border border-slate-200 bg-white p-6 shadow-sm"
    >
      <div>
        <h2 id="support-customer-accounts-heading" className="text-lg font-semibold text-slate-900">Customer Accounts</h2>
        <p className="mt-1 text-sm text-slate-600">
          Search customer accounts and block or unblock them from the Support workspace.
        </p>
      </div>

      <form onSubmit={handleSearchSubmit} className="flex flex-wrap items-end gap-3">
        <div className="min-w-64 flex-1">
          <label
            htmlFor="support-customer-search"
            className="block text-xs font-medium text-slate-700"
          >
            Search customers
          </label>
          <input
            id="support-customer-search"
            type="text"
            value={searchInput}
            onChange={(e) => setSearchInput(e.target.value)}
            placeholder="Email, name, phone, or customer ID"
            className="mt-1 w-full rounded-md border border-slate-300 bg-white px-3 py-1.5 text-sm text-slate-900 focus:border-indigo-500 focus:outline-none"
          />
        </div>
        <button
          type="submit"
          className="rounded-md bg-indigo-600 px-4 py-1.5 text-sm font-medium text-white hover:bg-indigo-700"
        >
          Search
        </button>
      </form>

      {actionStatus ? (
        <p role="status" className="rounded-md bg-emerald-50 px-3 py-2 text-sm text-emerald-700">
          {actionStatus}
        </p>
      ) : null}

      {actionError ? (
        <p role="alert" className="rounded-md bg-rose-50 px-3 py-2 text-sm text-rose-700">
          {actionError}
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
              {customers.map((customer) => (
                <tr key={customer.userId}>
                  <td className="py-3 pr-4">
                    <p className="font-medium text-slate-900">{customer.fullName}</p>
                    <p className="text-xs text-slate-500">{customer.email}</p>
                  </td>
                  <td className="py-3 pr-4 text-slate-600">
                    {customer.phoneNumber ?? '—'}
                  </td>
                  <td className="py-3 pr-4">
                    <span className="rounded-full bg-slate-100 px-2.5 py-0.5 text-xs font-medium text-slate-700">
                      {customer.verificationLevel}
                    </span>
                  </td>
                  <td className="py-3 pr-4">
                    <span
                      className={`rounded-full px-2.5 py-0.5 text-xs font-medium ${
                        customer.isBlocked
                          ? 'bg-rose-50 text-rose-700'
                          : 'bg-emerald-50 text-emerald-700'
                      }`}
                    >
                      {customer.isBlocked ? 'Blocked' : 'Active'}
                    </span>
                  </td>
                  <td className="py-3 text-right">
                    <button
                      type="button"
                      disabled={blockToggleMutation.isPending}
                      onClick={() => blockToggleMutation.mutate(customer)}
                      className={`rounded-md border px-2.5 py-1 text-xs font-medium disabled:opacity-50 ${
                        customer.isBlocked
                          ? 'border-emerald-200 bg-emerald-50 text-emerald-700 hover:bg-emerald-100'
                          : 'border-rose-200 bg-rose-50 text-rose-700 hover:bg-rose-100'
                      }`}
                    >
                      {customer.isBlocked ? 'Unblock' : 'Block'}
                    </button>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </section>
  );
}
