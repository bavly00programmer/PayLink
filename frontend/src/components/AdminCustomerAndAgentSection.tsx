import { useState, type FormEvent } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  adminAccountKeys,
  blockCustomer,
  createAgentAccount,
  fetchAdminCustomers,
  unblockCustomer,
  upgradeCustomerVerification,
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
 * Admin Role Workspace section for searching customers, upgrading verification,
 * blocking/unblocking customer accounts, and creating new Agent accounts.
 */
export function AdminCustomerAndAgentSection() {
  const queryClient = useQueryClient();
  const [searchInput, setSearchInput] = useState('');
  const [submittedQuery, setSubmittedQuery] = useState('');
  const [actionStatus, setActionStatus] = useState<string | null>(null);
  const [actionError, setActionError] = useState<string | null>(null);

  const [agentFullName, setAgentFullName] = useState('');
  const [agentEmail, setAgentEmail] = useState('');
  const [agentPhoneNumber, setAgentPhoneNumber] = useState('');
  const [agentPassword, setAgentPassword] = useState('');
  const [terminalCode, setTerminalCode] = useState('');
  const [agentStatus, setAgentStatus] = useState<string | null>(null);
  const [agentError, setAgentError] = useState<string | null>(null);

  const customersQuery = useQuery({
    queryKey: adminAccountKeys.customers(submittedQuery),
    queryFn: ({ signal }) => fetchAdminCustomers(submittedQuery, signal),
  });

  const verifyMutation = useMutation({
    mutationFn: (customer: AdminCustomerSummary) =>
      upgradeCustomerVerification(customer.userId, 'Verified'),
    onMutate: () => {
      setActionStatus(null);
      setActionError(null);
    },
    onSuccess: async (_data, customer) => {
      setActionStatus(`${customer.fullName} upgraded to Verified.`);
      await queryClient.invalidateQueries({ queryKey: adminAccountKeys.allCustomers });
    },
    onError: (err) => setActionError(formatError(err)),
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

  const createAgentMutation = useMutation({
    mutationFn: () =>
      createAgentAccount({
        email: agentEmail.trim(),
        phoneNumber: agentPhoneNumber.trim(),
        fullName: agentFullName.trim(),
        password: agentPassword,
        terminalCode: terminalCode.trim(),
      }),
    onMutate: () => {
      setAgentStatus(null);
      setAgentError(null);
    },
    onSuccess: (created) => {
      setAgentStatus(`Agent ${created.fullName} (${created.email}) created.`);
      setAgentFullName('');
      setAgentEmail('');
      setAgentPhoneNumber('');
      setAgentPassword('');
      setTerminalCode('');
    },
    onError: (err) => setAgentError(formatError(err)),
  });

  function handleSearchSubmit(e: FormEvent) {
    e.preventDefault();
    setSubmittedQuery(searchInput.trim());
  }

  function handleCreateAgentSubmit(e: FormEvent) {
    e.preventDefault();
    setAgentStatus(null);
    setAgentError(null);

    if (
      !agentFullName.trim() ||
      !agentEmail.trim() ||
      !agentPhoneNumber.trim() ||
      !agentPassword ||
      !terminalCode.trim()
    ) {
      setAgentError('Full name, email, phone number, password, and terminal code are required.');
      return;
    }

    createAgentMutation.mutate();
  }

  const customers = Array.isArray(customersQuery.data) ? customersQuery.data : [];
  const isMutating = verifyMutation.isPending || blockToggleMutation.isPending;

  return (
    <section
      aria-labelledby="admin-customers-agents-heading"
      className="space-y-6 rounded-xl border border-slate-200 bg-white p-6 shadow-sm"
    >
      <div>
        <h2
          id="admin-customers-agents-heading"
          className="text-lg font-semibold text-slate-900"
        >
          Customer &amp; Agent Management
        </h2>
        <p className="mt-1 text-sm text-slate-600">
          Search customer accounts, upgrade verification levels, manage account blocks, and create Agent accounts.
        </p>
      </div>

      <form onSubmit={handleSearchSubmit} className="flex flex-wrap items-end gap-3">
        <div className="min-w-64 flex-1">
          <label
            htmlFor="admin-customer-search"
            className="block text-xs font-medium text-slate-700"
          >
            Search customers
          </label>
          <input
            id="admin-customer-search"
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
                    <div className="inline-flex flex-wrap justify-end gap-2">
                      {customer.verificationLevel !== 'Verified' ? (
                        <button
                          type="button"
                          disabled={isMutating}
                          onClick={() => verifyMutation.mutate(customer)}
                          className="rounded-md border border-indigo-200 bg-indigo-50 px-2.5 py-1 text-xs font-medium text-indigo-700 hover:bg-indigo-100 disabled:opacity-50"
                        >
                          Upgrade to Verified
                        </button>
                      ) : null}
                      <button
                        type="button"
                        disabled={isMutating}
                        onClick={() => blockToggleMutation.mutate(customer)}
                        className={`rounded-md border px-2.5 py-1 text-xs font-medium disabled:opacity-50 ${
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
              ))}
            </tbody>
          </table>
        </div>
      )}

      <form
        onSubmit={handleCreateAgentSubmit}
        className="space-y-4 rounded-lg border border-slate-200 bg-slate-50 p-4"
      >
        <div>
          <h3 className="text-sm font-semibold text-slate-900">Create Agent Account</h3>
          <p className="mt-0.5 text-xs text-slate-600">
            Provision a new Agent account with a unique terminal code.
          </p>
        </div>

        <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-3">
          <div>
            <label
              htmlFor="create-agent-full-name"
              className="block text-xs font-medium text-slate-700"
            >
              Agent Full Name
            </label>
            <input
              id="create-agent-full-name"
              type="text"
              value={agentFullName}
              onChange={(e) => setAgentFullName(e.target.value)}
              placeholder="e.g. Omar Agent"
              className="mt-1 w-full rounded-md border border-slate-300 bg-white px-3 py-1.5 text-sm text-slate-900 focus:border-indigo-500 focus:outline-none"
            />
          </div>

          <div>
            <label
              htmlFor="create-agent-email"
              className="block text-xs font-medium text-slate-700"
            >
              Agent Email
            </label>
            <input
              id="create-agent-email"
              type="email"
              value={agentEmail}
              onChange={(e) => setAgentEmail(e.target.value)}
              placeholder="agent@paylink.test"
              className="mt-1 w-full rounded-md border border-slate-300 bg-white px-3 py-1.5 text-sm text-slate-900 focus:border-indigo-500 focus:outline-none"
            />
          </div>

          <div>
            <label
              htmlFor="create-agent-phone"
              className="block text-xs font-medium text-slate-700"
            >
              Agent Phone Number
            </label>
            <input
              id="create-agent-phone"
              type="tel"
              value={agentPhoneNumber}
              onChange={(e) => setAgentPhoneNumber(e.target.value)}
              placeholder="+201000000301"
              className="mt-1 w-full rounded-md border border-slate-300 bg-white px-3 py-1.5 text-sm text-slate-900 focus:border-indigo-500 focus:outline-none"
            />
          </div>

          <div>
            <label
              htmlFor="create-agent-password"
              className="block text-xs font-medium text-slate-700"
            >
              Agent Password
            </label>
            <input
              id="create-agent-password"
              type="password"
              value={agentPassword}
              onChange={(e) => setAgentPassword(e.target.value)}
              placeholder="Strong password"
              className="mt-1 w-full rounded-md border border-slate-300 bg-white px-3 py-1.5 text-sm text-slate-900 focus:border-indigo-500 focus:outline-none"
            />
          </div>

          <div>
            <label
              htmlFor="create-agent-terminal-code"
              className="block text-xs font-medium text-slate-700"
            >
              Terminal Code
            </label>
            <input
              id="create-agent-terminal-code"
              type="text"
              value={terminalCode}
              onChange={(e) => setTerminalCode(e.target.value)}
              placeholder="e.g. TERM-301"
              className="mt-1 w-full rounded-md border border-slate-300 bg-white px-3 py-1.5 text-sm text-slate-900 focus:border-indigo-500 focus:outline-none"
            />
          </div>

          <div className="flex items-end">
            <button
              type="submit"
              disabled={createAgentMutation.isPending}
              className="w-full rounded-md bg-indigo-600 px-4 py-1.5 text-sm font-medium text-white hover:bg-indigo-700 disabled:opacity-50"
            >
              {createAgentMutation.isPending ? 'Creating Agent...' : 'Create Agent'}
            </button>
          </div>
        </div>

        {agentStatus ? (
          <p role="status" className="rounded-md bg-emerald-50 px-3 py-2 text-sm text-emerald-700">
            {agentStatus}
          </p>
        ) : null}

        {agentError ? (
          <p role="alert" className="rounded-md bg-rose-50 px-3 py-2 text-sm text-rose-700">
            {agentError}
          </p>
        ) : null}
      </form>
    </section>
  );
}
