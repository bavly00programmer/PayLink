import { useState, type FormEvent } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  adminAccountKeys,
  createAgentAccount,
  createSupportEmployeeAccount,
  fetchAdminAgents,
  upgradeCustomerVerification,
  type AdminCustomerSummary,
} from '../api/adminAccounts';
import { formatError, formatUtcTimestamp } from '../utils/format';
import { CustomerSearchAndBlockTable } from './CustomerSearchAndBlockTable';

/**
 * Admin Role Workspace section for searching customers, upgrading verification,
 * blocking/unblocking customer accounts, and creating new Agent accounts.
 */
export function AdminCustomerAndAgentSection() {
  const queryClient = useQueryClient();
  const [actionStatus, setActionStatus] = useState<string | null>(null);
  const [actionError, setActionError] = useState<string | null>(null);

  const [agentFullName, setAgentFullName] = useState('');
  const [agentEmail, setAgentEmail] = useState('');
  const [agentPhoneNumber, setAgentPhoneNumber] = useState('');
  const [agentPassword, setAgentPassword] = useState('');
  const [terminalCode, setTerminalCode] = useState('');
  const [agentStatus, setAgentStatus] = useState<string | null>(null);
  const [agentError, setAgentError] = useState<string | null>(null);

  const [supportFullName, setSupportFullName] = useState('');
  const [supportEmail, setSupportEmail] = useState('');
  const [supportPhoneNumber, setSupportPhoneNumber] = useState('');
  const [supportPassword, setSupportPassword] = useState('');
  const [supportStatus, setSupportStatus] = useState<string | null>(null);
  const [supportError, setSupportError] = useState<string | null>(null);

  const agentsQuery = useQuery({
    queryKey: adminAccountKeys.agents,
    queryFn: ({ signal }) => fetchAdminAgents(signal),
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
    onSuccess: async (created) => {
      setAgentStatus(`Agent ${created.fullName} (${created.email}) created.`);
      setAgentFullName('');
      setAgentEmail('');
      setAgentPhoneNumber('');
      setAgentPassword('');
      setTerminalCode('');
      await queryClient.invalidateQueries({ queryKey: adminAccountKeys.agents });
    },
    onError: (err) => setAgentError(formatError(err)),
  });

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

  const createSupportMutation = useMutation({
    mutationFn: () =>
      createSupportEmployeeAccount({
        email: supportEmail.trim(),
        phoneNumber: supportPhoneNumber.trim(),
        fullName: supportFullName.trim(),
        password: supportPassword,
      }),
    onMutate: () => {
      setSupportStatus(null);
      setSupportError(null);
    },
    onSuccess: (created) => {
      setSupportStatus(`Support Employee ${created.fullName} (${created.email}) created.`);
      setSupportFullName('');
      setSupportEmail('');
      setSupportPhoneNumber('');
      setSupportPassword('');
    },
    onError: (err) => setSupportError(formatError(err)),
  });

  function handleCreateSupportSubmit(e: FormEvent) {
    e.preventDefault();
    setSupportStatus(null);
    setSupportError(null);

    if (
      !supportFullName.trim() ||
      !supportEmail.trim() ||
      !supportPhoneNumber.trim() ||
      !supportPassword
    ) {
      setSupportError('Full name, email, phone number, and password are required.');
      return;
    }

    createSupportMutation.mutate();
  }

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

      <CustomerSearchAndBlockTable
        searchInputId="admin-customer-search"
        externalStatus={actionStatus}
        externalError={actionError}
        isExternalMutating={verifyMutation.isPending}
        onActionStart={() => {
          setActionStatus(null);
          setActionError(null);
        }}
        renderExtraActions={(customer, isMutating) =>
          customer.verificationLevel !== 'Verified' ? (
            <button
              type="button"
              disabled={isMutating}
              onClick={() => verifyMutation.mutate(customer)}
              className="rounded-md border border-indigo-200 bg-indigo-50 px-2.5 py-1 text-xs font-medium text-indigo-700 hover:bg-indigo-100 disabled:opacity-50 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-indigo-500 focus-visible:ring-offset-1"
            >
              Upgrade to Verified
            </button>
          ) : null
        }
      />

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
              className="mt-1 w-full rounded-md border border-slate-300 bg-white px-3 py-1.5 text-sm text-slate-900 focus:border-indigo-500 focus:outline-none focus-visible:ring-2 focus-visible:ring-indigo-500 focus-visible:ring-offset-1"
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
              className="mt-1 w-full rounded-md border border-slate-300 bg-white px-3 py-1.5 text-sm text-slate-900 focus:border-indigo-500 focus:outline-none focus-visible:ring-2 focus-visible:ring-indigo-500 focus-visible:ring-offset-1"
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
              className="mt-1 w-full rounded-md border border-slate-300 bg-white px-3 py-1.5 text-sm text-slate-900 focus:border-indigo-500 focus:outline-none focus-visible:ring-2 focus-visible:ring-indigo-500 focus-visible:ring-offset-1"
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
              className="mt-1 w-full rounded-md border border-slate-300 bg-white px-3 py-1.5 text-sm text-slate-900 focus:border-indigo-500 focus:outline-none focus-visible:ring-2 focus-visible:ring-indigo-500 focus-visible:ring-offset-1"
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
              className="mt-1 w-full rounded-md border border-slate-300 bg-white px-3 py-1.5 text-sm text-slate-900 focus:border-indigo-500 focus:outline-none focus-visible:ring-2 focus-visible:ring-indigo-500 focus-visible:ring-offset-1"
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

      <div className="space-y-3 rounded-lg border border-slate-200 bg-slate-50 p-4">
        <div>
          <h3 className="text-sm font-semibold text-slate-900">Provisioned Agents Directory</h3>
          <p className="mt-0.5 text-xs text-slate-600">
            All provisioned Agent accounts and their assigned terminal codes.
          </p>
        </div>

        {agentsQuery.isLoading ? (
          <p className="text-sm text-slate-500">Loading provisioned agents...</p>
        ) : agentsQuery.isError ? (
          <p role="alert" className="rounded-md bg-rose-50 px-3 py-2 text-sm text-rose-700">
            {formatError(agentsQuery.error)}
          </p>
        ) : (agentsQuery.data?.length ?? 0) === 0 ? (
          <p className="text-sm text-slate-500">No Agent accounts provisioned yet.</p>
        ) : (
          <div className="overflow-x-auto rounded-lg border border-slate-200 bg-white">
            <table className="min-w-full divide-y divide-slate-200 text-left text-sm">
              <thead>
                <tr className="text-xs font-semibold uppercase tracking-wide text-slate-500">
                  <th className="px-4 py-2.5">Agent</th>
                  <th className="px-4 py-2.5">Phone</th>
                  <th className="px-4 py-2.5">Terminal Code</th>
                  <th className="px-4 py-2.5">Created</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-slate-100">
                {agentsQuery.data?.map((agent) => (
                  <tr key={agent.userId}>
                    <td className="px-4 py-2.5">
                      <p className="font-medium text-slate-900">{agent.fullName}</p>
                      <p className="text-xs text-slate-600">{agent.email}</p>
                    </td>
                    <td className="px-4 py-2.5 text-xs text-slate-700">
                      {agent.phoneNumber ?? '—'}
                    </td>
                    <td className="px-4 py-2.5 font-mono text-xs font-semibold text-slate-900">
                      {agent.terminalCode}
                    </td>
                    <td className="px-4 py-2.5 text-xs text-slate-600">
                      {formatUtcTimestamp(agent.createdAtUtc)}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </div>

      <form
        onSubmit={handleCreateSupportSubmit}
        className="space-y-4 rounded-lg border border-slate-200 bg-slate-50 p-4"
      >
        <div>
          <h3 className="text-sm font-semibold text-slate-900">Create Support Employee Account</h3>
          <p className="mt-0.5 text-xs text-slate-600">
            Provision a new SupportEmployee account for customer care and refund review.
          </p>
        </div>

        <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-3">
          <div>
            <label
              htmlFor="create-support-full-name"
              className="block text-xs font-medium text-slate-700"
            >
              Support Full Name
            </label>
            <input
              id="create-support-full-name"
              type="text"
              value={supportFullName}
              onChange={(e) => setSupportFullName(e.target.value)}
              placeholder="e.g. Nadia Support"
              className="mt-1 w-full rounded-md border border-slate-300 bg-white px-3 py-1.5 text-sm text-slate-900 focus:border-indigo-500 focus:outline-none focus-visible:ring-2 focus-visible:ring-indigo-500 focus-visible:ring-offset-1"
            />
          </div>

          <div>
            <label
              htmlFor="create-support-email"
              className="block text-xs font-medium text-slate-700"
            >
              Support Email
            </label>
            <input
              id="create-support-email"
              type="email"
              value={supportEmail}
              onChange={(e) => setSupportEmail(e.target.value)}
              placeholder="support@paylink.test"
              className="mt-1 w-full rounded-md border border-slate-300 bg-white px-3 py-1.5 text-sm text-slate-900 focus:border-indigo-500 focus:outline-none focus-visible:ring-2 focus-visible:ring-indigo-500 focus-visible:ring-offset-1"
            />
          </div>

          <div>
            <label
              htmlFor="create-support-phone"
              className="block text-xs font-medium text-slate-700"
            >
              Support Phone Number
            </label>
            <input
              id="create-support-phone"
              type="tel"
              value={supportPhoneNumber}
              onChange={(e) => setSupportPhoneNumber(e.target.value)}
              placeholder="+201000000401"
              className="mt-1 w-full rounded-md border border-slate-300 bg-white px-3 py-1.5 text-sm text-slate-900 focus:border-indigo-500 focus:outline-none focus-visible:ring-2 focus-visible:ring-indigo-500 focus-visible:ring-offset-1"
            />
          </div>

          <div>
            <label
              htmlFor="create-support-password"
              className="block text-xs font-medium text-slate-700"
            >
              Support Password
            </label>
            <input
              id="create-support-password"
              type="password"
              value={supportPassword}
              onChange={(e) => setSupportPassword(e.target.value)}
              placeholder="Strong password"
              className="mt-1 w-full rounded-md border border-slate-300 bg-white px-3 py-1.5 text-sm text-slate-900 focus:border-indigo-500 focus:outline-none focus-visible:ring-2 focus-visible:ring-indigo-500 focus-visible:ring-offset-1"
            />
          </div>

          <div className="flex items-end">
            <button
              type="submit"
              disabled={createSupportMutation.isPending}
              className="w-full rounded-md bg-indigo-600 px-4 py-1.5 text-sm font-medium text-white hover:bg-indigo-700 disabled:opacity-50"
            >
              {createSupportMutation.isPending ? 'Creating Support...' : 'Create Support Employee'}
            </button>
          </div>
        </div>

        {supportStatus ? (
          <p role="status" className="rounded-md bg-emerald-50 px-3 py-2 text-sm text-emerald-700">
            {supportStatus}
          </p>
        ) : null}

        {supportError ? (
          <p role="alert" className="rounded-md bg-rose-50 px-3 py-2 text-sm text-rose-700">
            {supportError}
          </p>
        ) : null}
      </form>
    </section>
  );
}
