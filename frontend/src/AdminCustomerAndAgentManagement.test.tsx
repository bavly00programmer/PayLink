import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { App } from './App';
import type { AccountSummary } from './api/auth';
import { setStoredToken } from './api/session';
import { AuthProvider } from './auth/AuthContext';

const ADMIN_ACCOUNT: AccountSummary = {
  userId: 'admin-1',
  email: 'admin@paylink.test',
  fullName: 'System Admin',
  accountType: 'Admin',
  verificationLevel: null,
};

interface MockCustomer {
  userId: string;
  email: string;
  fullName: string;
  phoneNumber: string | null;
  verificationLevel: 'Basic' | 'Verified';
  isBlocked: boolean;
  blockedUntilUtc: string | null;
  createdAtUtc: string;
}

function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' },
  });
}

function makeCustomers(): MockCustomer[] {
  return [
    {
      userId: 'cust-1',
      email: 'alice@paylink.test',
      fullName: 'Alice Smith',
      phoneNumber: '+201000000201',
      verificationLevel: 'Basic',
      isBlocked: false,
      blockedUntilUtc: null,
      createdAtUtc: '2026-12-18T10:00:00Z',
    },
    {
      userId: 'cust-2',
      email: 'bob@paylink.test',
      fullName: 'Bob Jones',
      phoneNumber: '+201000000202',
      verificationLevel: 'Verified',
      isBlocked: true,
      blockedUntilUtc: null,
      createdAtUtc: '2026-12-18T09:00:00Z',
    },
  ];
}

function renderAdminWorkspace() {
  const queryClient = new QueryClient({
    defaultOptions: {
      queries: { retry: false },
      mutations: { retry: false },
    },
  });

  return render(
    <QueryClientProvider client={queryClient}>
      <AuthProvider>
        <MemoryRouter initialEntries={['/admin?tab=customers']}>
          <App />
        </MemoryRouter>
      </AuthProvider>
    </QueryClientProvider>,
  );
}

describe('Admin Customer & Agent management', () => {
  beforeEach(() => {
    sessionStorage.clear();
    setStoredToken('admin-token');
  });

  afterEach(() => {
    vi.restoreAllMocks();
    sessionStorage.clear();
  });

  it('lists customers and searches by email, name, or ID', async () => {
    const customers = makeCustomers();
    const fetchMock = vi.spyOn(globalThis, 'fetch').mockImplementation(async (input) => {
      const url = typeof input === 'string' ? input : input instanceof Request ? input.url : String(input);
      const parsed = new URL(url, 'http://localhost');
      const path = parsed.pathname;

      if (path === '/api/accounts/me') return jsonResponse(ADMIN_ACCOUNT);
      if (path === '/api/admin/billers') return jsonResponse([]);
      if (path === '/api/admin/accounts/agents') return jsonResponse([]);
      if (path === '/api/admin/customers') {
        const q = (parsed.searchParams.get('query') ?? '').trim().toLowerCase();
        const filtered = q
          ? customers.filter(
              (c) =>
                c.userId.toLowerCase() === q ||
                c.email.toLowerCase().includes(q) ||
                c.fullName.toLowerCase().includes(q),
            )
          : customers;
        return jsonResponse(filtered);
      }
      return jsonResponse({ message: `Unhandled ${path}` }, 404);
    });

    renderAdminWorkspace();

    expect(await screen.findByRole('heading', { name: /Customer & Agent Management/i })).toBeInTheDocument();
    expect(await screen.findByText('alice@paylink.test')).toBeInTheDocument();
    expect(screen.getByText('bob@paylink.test')).toBeInTheDocument();

    const searchInput = screen.getByLabelText(/Search customers/i);
    fireEvent.change(searchInput, { target: { value: 'alice' } });
    fireEvent.submit(searchInput.closest('form')!);

    await waitFor(() => {
      expect(screen.getByText('alice@paylink.test')).toBeInTheDocument();
      expect(screen.queryByText('bob@paylink.test')).not.toBeInTheDocument();
    });

    expect(fetchMock).toHaveBeenCalledWith(
      expect.stringContaining('/api/admin/customers?query=alice'),
      expect.anything(),
    );
  });

  it('upgrades customer verification level and blocks or unblocks customer accounts with immediate feedback', async () => {
    const customers = makeCustomers();
    const fetchMock = vi.spyOn(globalThis, 'fetch').mockImplementation(async (input, init) => {
      const url = typeof input === 'string' ? input : input instanceof Request ? input.url : String(input);
      const parsed = new URL(url, 'http://localhost');
      const path = parsed.pathname;
      const method = (init?.method ?? 'GET').toUpperCase();

      if (path === '/api/accounts/me') return jsonResponse(ADMIN_ACCOUNT);
      if (path === '/api/admin/billers') return jsonResponse([]);
      if (path === '/api/admin/customers' && method === 'GET') {
        return jsonResponse(customers.map((c) => ({ ...c })));
      }
      if (path === '/api/admin/accounts/customers/cust-1/verification' && method === 'PATCH') {
        const body = JSON.parse(String(init?.body ?? '{}')) as { verificationLevel?: 'Basic' | 'Verified' };
        const target = customers.find((c) => c.userId === 'cust-1');
        if (target && body.verificationLevel) {
          target.verificationLevel = body.verificationLevel;
        }
        return new Response(null, { status: 204 });
      }
      if (path === '/api/admin/accounts/customers/cust-1/block' && method === 'POST') {
        const target = customers.find((c) => c.userId === 'cust-1');
        if (target) target.isBlocked = true;
        return new Response(null, { status: 204 });
      }
      if (path === '/api/admin/accounts/customers/cust-2/unblock' && method === 'POST') {
        const target = customers.find((c) => c.userId === 'cust-2');
        if (target) target.isBlocked = false;
        return new Response(null, { status: 204 });
      }
      return jsonResponse({ message: `Unhandled ${method} ${path}` }, 404);
    });

    renderAdminWorkspace();

    const aliceRow = (await screen.findByText('alice@paylink.test')).closest('tr')!;
    const bobRow = screen.getByText('bob@paylink.test').closest('tr')!;

    // Upgrade Alice from Basic -> Verified
    fireEvent.click(within(aliceRow).getByRole('button', { name: /Upgrade to Verified/i }));
    await waitFor(() => {
      expect(within(aliceRow).getByText('Verified')).toBeInTheDocument();
    });
    expect(screen.getByRole('status')).toHaveTextContent(/Alice Smith.*Verified/i);

    // Block Alice with confirmation prompt
    fireEvent.click(within(aliceRow).getByRole('button', { name: /^Block$/i }));
    fireEvent.click(within(screen.getByRole('dialog')).getByRole('button', { name: /^Cancel$/i }));
    expect(within(aliceRow).getByText('Active')).toBeInTheDocument();

    fireEvent.click(within(aliceRow).getByRole('button', { name: /^Block$/i }));
    fireEvent.click(within(screen.getByRole('dialog')).getByRole('button', { name: /block customer/i }));
    await waitFor(() => {
      expect(within(aliceRow).getByText('Blocked')).toBeInTheDocument();
    });
    expect(screen.getByRole('status')).toHaveTextContent(/Alice Smith.*blocked/i);

    // Unblock Bob
    fireEvent.click(within(bobRow).getByRole('button', { name: /^Unblock$/i }));
    await waitFor(() => {
      expect(within(bobRow).getByText('Active')).toBeInTheDocument();
    });
    expect(screen.getByRole('status')).toHaveTextContent(/Bob Jones.*unblocked/i);

    expect(fetchMock).toHaveBeenCalledWith(
      '/api/admin/accounts/customers/cust-1/verification',
      expect.objectContaining({
        method: 'PATCH',
        body: JSON.stringify({ verificationLevel: 'Verified' }),
      }),
    );
  });

  it('validates and creates a new Agent account with email, password, and terminal code', async () => {
    const fetchMock = vi.spyOn(globalThis, 'fetch').mockImplementation(async (input, init) => {
      const url = typeof input === 'string' ? input : input instanceof Request ? input.url : String(input);
      const parsed = new URL(url, 'http://localhost');
      const path = parsed.pathname;
      const method = (init?.method ?? 'GET').toUpperCase();

      if (path === '/api/accounts/me') return jsonResponse(ADMIN_ACCOUNT);
      if (path === '/api/admin/billers') return jsonResponse([]);
      if (path === '/api/admin/customers') return jsonResponse([]);
      if (path === '/api/admin/accounts/agents' && method === 'GET') return jsonResponse([]);
      if (path === '/api/admin/accounts/agents' && method === 'POST') {
        const body = JSON.parse(String(init?.body ?? '{}')) as {
          email: string;
          phoneNumber: string;
          fullName: string;
          password: string;
          terminalCode: string;
        };
        return jsonResponse(
          {
            userId: 'agent-99',
            email: body.email,
            fullName: body.fullName,
            accountType: 'Agent',
          },
          201,
        );
      }
      return jsonResponse({ message: `Unhandled ${method} ${path}` }, 404);
    });

    renderAdminWorkspace();

    expect(await screen.findByRole('heading', { name: /Create Agent Account/i })).toBeInTheDocument();

    // Submit empty form -> validation error, no POST sent
    fireEvent.click(screen.getByRole('button', { name: /Create Agent/i }));
    expect(await screen.findByRole('alert')).toHaveTextContent(/required/i);

    fireEvent.change(screen.getByLabelText(/Agent Full Name/i), { target: { value: 'Omar Agent' } });
    fireEvent.change(screen.getByLabelText(/Agent Email/i), { target: { value: 'omar.agent@paylink.test' } });
    fireEvent.change(screen.getByLabelText(/Agent Phone Number/i), { target: { value: '+201000000301' } });
    fireEvent.change(screen.getByLabelText(/Agent Password/i), { target: { value: 'Agent!1234' } });
    fireEvent.change(screen.getByLabelText(/Terminal Code/i), { target: { value: 'TERM-301' } });

    fireEvent.click(screen.getByRole('button', { name: /Create Agent/i }));

    await waitFor(() => {
      expect(screen.getByRole('status')).toHaveTextContent(/Omar Agent.*omar\.agent@paylink\.test/i);
    });

    expect(fetchMock).toHaveBeenCalledWith(
      '/api/admin/accounts/agents',
      expect.objectContaining({
        method: 'POST',
        body: JSON.stringify({
          email: 'omar.agent@paylink.test',
          phoneNumber: '+201000000301',
          fullName: 'Omar Agent',
          password: 'Agent!1234',
          terminalCode: 'TERM-301',
        }),
      }),
    );

    // Inputs should reset after creation
    expect((screen.getByLabelText(/Agent Email/i) as HTMLInputElement).value).toBe('');
    expect((screen.getByLabelText(/Terminal Code/i) as HTMLInputElement).value).toBe('');
  });

  it('displays blockedUntilUtc velocity block expiry countdown when present', async () => {
    const futureIso = new Date(Date.now() + 15 * 60_000).toISOString();
    vi.spyOn(globalThis, 'fetch').mockImplementation(async (input) => {
      const url = typeof input === 'string' ? input : input.toString();
      if (url === '/api/accounts/me') {
        return jsonResponse(ADMIN_ACCOUNT);
      }
      if (url.endsWith('/api/admin/customers')) {
        return jsonResponse([
          {
            userId: 'cust-vel',
            email: 'vel@paylink.test',
            fullName: 'Velocity User',
            phoneNumber: '+201000000099',
            verificationLevel: 'Basic',
            isBlocked: false,
            blockedUntilUtc: futureIso,
            createdAtUtc: '2026-01-01T00:00:00Z',
          },
        ]);
      }
      return jsonResponse([]);
    });

    renderAdminWorkspace();

    const row = (await screen.findByText('Velocity User')).closest('tr')!;
    expect(within(row).getByText('Velocity Blocked')).toBeInTheDocument();
    expect(within(row).getByText(/\d+m left/i)).toBeInTheDocument();
  });

  it('validates and creates a new SupportEmployee account', async () => {
    const fetchMock = vi.spyOn(globalThis, 'fetch').mockImplementation(async (input, init) => {
      const url = typeof input === 'string' ? input : input instanceof Request ? input.url : String(input);
      const parsed = new URL(url, 'http://localhost');
      const path = parsed.pathname;
      const method = (init?.method ?? 'GET').toUpperCase();

      if (path === '/api/accounts/me') return jsonResponse(ADMIN_ACCOUNT);
      if (path === '/api/admin/billers') return jsonResponse([]);
      if (path === '/api/admin/customers') return jsonResponse([]);
      if (path === '/api/admin/accounts/agents') return jsonResponse([]);
      if (path === '/api/admin/accounts/support-employees' && method === 'POST') {
        const body = JSON.parse(String(init?.body ?? '{}')) as {
          email: string;
          phoneNumber: string;
          fullName: string;
          password: string;
        };
        return jsonResponse(
          {
            userId: 'support-99',
            email: body.email,
            fullName: body.fullName,
            accountType: 'SupportEmployee',
          },
          201,
        );
      }
      return jsonResponse({ message: `Unhandled ${method} ${path}` }, 404);
    });

    renderAdminWorkspace();

    const heading = await screen.findByRole('heading', { name: /Create Support Employee Account/i });
    const form = heading.closest('form')!;

    fireEvent.click(within(form).getByRole('button', { name: /Create Support Employee/i }));
    expect(await within(form).findByRole('alert')).toHaveTextContent(/required/i);

    fireEvent.change(within(form).getByLabelText(/Support Full Name/i), { target: { value: 'Nadia Support' } });
    fireEvent.change(within(form).getByLabelText(/Support Email/i), { target: { value: 'nadia.support@paylink.test' } });
    fireEvent.change(within(form).getByLabelText(/Support Phone Number/i), { target: { value: '+201000000401' } });
    fireEvent.change(within(form).getByLabelText(/Support Password/i), { target: { value: 'Support!1234' } });

    fireEvent.click(within(form).getByRole('button', { name: /Create Support Employee/i }));

    await waitFor(() => {
      expect(within(form).getByRole('status')).toHaveTextContent(/Nadia Support.*nadia\.support@paylink\.test/i);
    });

    expect(fetchMock).toHaveBeenCalledWith(
      '/api/admin/accounts/support-employees',
      expect.objectContaining({
        method: 'POST',
        body: JSON.stringify({
          email: 'nadia.support@paylink.test',
          phoneNumber: '+201000000401',
          fullName: 'Nadia Support',
          password: 'Support!1234',
        }),
      }),
    );

    expect((within(form).getByLabelText(/Support Email/i) as HTMLInputElement).value).toBe('');
  });

  it('lists provisioned Agents with terminalCode and refreshes when a new Agent is created', async () => {
    const agents = [
      {
        userId: 'agent-1',
        email: 'existing.agent@paylink.test',
        fullName: 'Existing Agent',
        phoneNumber: '+201000000300',
        terminalCode: 'TERM-101',
        isBlocked: false,
        blockedUntilUtc: null,
        createdAtUtc: '2026-12-18T08:00:00Z',
      },
    ];

    vi.spyOn(globalThis, 'fetch').mockImplementation(async (input, init) => {
      const url = typeof input === 'string' ? input : input instanceof Request ? input.url : String(input);
      const parsed = new URL(url, 'http://localhost');
      const path = parsed.pathname;
      const method = (init?.method ?? 'GET').toUpperCase();

      if (path === '/api/accounts/me') return jsonResponse(ADMIN_ACCOUNT);
      if (path === '/api/admin/billers') return jsonResponse([]);
      if (path === '/api/admin/customers') return jsonResponse([]);
      if (path === '/api/admin/accounts/agents' && method === 'GET') {
        return jsonResponse([...agents]);
      }
      if (path === '/api/admin/accounts/agents' && method === 'POST') {
        const body = JSON.parse(String(init?.body ?? '{}')) as {
          email: string;
          phoneNumber: string;
          fullName: string;
          password: string;
          terminalCode: string;
        };
        agents.unshift({
          userId: 'agent-99',
          email: body.email,
          fullName: body.fullName,
          phoneNumber: body.phoneNumber,
          terminalCode: body.terminalCode,
          isBlocked: false,
          blockedUntilUtc: null,
          createdAtUtc: '2026-12-18T12:00:00Z',
        });
        return jsonResponse(
          {
            userId: 'agent-99',
            email: body.email,
            fullName: body.fullName,
            accountType: 'Agent',
          },
          201,
        );
      }
      return jsonResponse({ message: `Unhandled ${method} ${path}` }, 404);
    });

    renderAdminWorkspace();

    const directoryHeading = await screen.findByRole('heading', { name: /Provisioned Agents Directory/i });
    const directorySection = directoryHeading.closest('div')!.parentElement!;
    expect(await within(directorySection).findByText('Existing Agent')).toBeInTheDocument();
    expect(within(directorySection).getByText('TERM-101')).toBeInTheDocument();

    fireEvent.change(screen.getByLabelText(/Agent Full Name/i), { target: { value: 'New Agent' } });
    fireEvent.change(screen.getByLabelText(/Agent Email/i), { target: { value: 'new.agent@paylink.test' } });
    fireEvent.change(screen.getByLabelText(/Agent Phone Number/i), { target: { value: '+201000000309' } });
    fireEvent.change(screen.getByLabelText(/Agent Password/i), { target: { value: 'Agent!1234' } });
    fireEvent.change(screen.getByLabelText(/Terminal Code/i), { target: { value: 'TERM-309' } });
    fireEvent.click(screen.getByRole('button', { name: /Create Agent/i }));

    expect(await within(directorySection).findByText('New Agent')).toBeInTheDocument();
    expect(within(directorySection).getByText('TERM-309')).toBeInTheDocument();
  });
});
