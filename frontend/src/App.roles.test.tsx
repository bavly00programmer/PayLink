import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { App } from './App';
import type { AccountSummary } from './api/auth';
import { setStoredToken } from './api/session';

function renderAt(initialPath: string) {
  const queryClient = new QueryClient({
    defaultOptions: {
      queries: {
        retry: false,
      },
    },
  });

  return render(
    <QueryClientProvider client={queryClient}>
      <MemoryRouter initialEntries={[initialPath]}>
        <App />
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

function mockAccount(account: AccountSummary) {
  setStoredToken('valid-token');
  vi.spyOn(globalThis, 'fetch').mockResolvedValue(
    new Response(JSON.stringify(account), {
      status: 200,
      headers: { 'Content-Type': 'application/json' },
    }),
  );
}

describe('Role Workspace routing & route guards', () => {
  beforeEach(() => {
    sessionStorage.clear();
  });

  afterEach(() => {
    vi.restoreAllMocks();
    sessionStorage.clear();
  });

  it.each([
    {
      accountType: 'Customer' as const,
      verificationLevel: 'Verified' as const,
      expectedHeading: /customer workspace/i,
    },
    {
      accountType: 'Agent' as const,
      verificationLevel: null,
      expectedHeading: /agent workspace/i,
    },
    {
      accountType: 'Admin' as const,
      verificationLevel: null,
      expectedHeading: /admin workspace/i,
    },
    {
      accountType: 'SupportEmployee' as const,
      verificationLevel: null,
      expectedHeading: /support workspace/i,
    },
  ])(
    'routes $accountType account from / to its Role Workspace',
    async ({ accountType, verificationLevel, expectedHeading }) => {
      mockAccount({
        userId: `${accountType.toLowerCase()}-1`,
        email: `${accountType.toLowerCase()}@paylink.test`,
        fullName: `Test ${accountType}`,
        accountType,
        verificationLevel,
      });

      renderAt('/');

      expect(await screen.findByRole('heading', { name: expectedHeading })).toBeInTheDocument();
      if (verificationLevel) {
        expect(screen.getByLabelText(/verification level/i)).toHaveTextContent(verificationLevel);
      }
    },
  );

  it('blocks Customer from accessing /admin and offers link back to Customer workspace', async () => {
    mockAccount({
      userId: 'cust-1',
      email: 'cust@paylink.test',
      fullName: 'Customer User',
      accountType: 'Customer',
      verificationLevel: 'Basic',
    });

    renderAt('/admin');

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent(/access denied/i);
    expect(screen.getByRole('link', { name: /go to your workspace/i })).toHaveAttribute(
      'href',
      '/customer',
    );
  });

  it('blocks Agent from accessing /support', async () => {
    mockAccount({
      userId: 'agent-1',
      email: 'agent@paylink.test',
      fullName: 'Agent User',
      accountType: 'Agent',
      verificationLevel: null,
    });

    renderAt('/support');

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent(/access denied/i);
  });

  it('redirects unauthenticated users from protected workspace routes to /login', async () => {
    renderAt('/admin');

    expect(await screen.findByRole('heading', { name: /sign in to paylink/i })).toBeInTheDocument();
  });
});
