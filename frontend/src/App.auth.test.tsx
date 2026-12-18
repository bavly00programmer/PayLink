import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { act, fireEvent, render, screen, waitFor } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { App } from './App';
import { apiFetch } from './api/client';
import { getStoredToken, setStoredToken } from './api/session';

function renderApp(initialEntries: string[] = ['/']) {
  const queryClient = new QueryClient({
    defaultOptions: {
      queries: {
        retry: false,
      },
    },
  });

  return render(
    <QueryClientProvider client={queryClient}>
      <MemoryRouter initialEntries={initialEntries}>
        <App />
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

describe('Auth & sessionStorage lifecycle', () => {
  beforeEach(() => {
    sessionStorage.clear();
  });

  afterEach(() => {
    vi.restoreAllMocks();
    sessionStorage.clear();
  });

  it('logs in an existing user, stores Bearer token in sessionStorage, and routes to Customer workspace', async () => {
    vi.spyOn(globalThis, 'fetch').mockImplementation(async (input) => {
      const url = typeof input === 'string' ? input : input.toString();
      if (url === '/api/accounts/login') {
        return new Response(JSON.stringify({ accessToken: 'customer-token-1' }), {
          status: 200,
          headers: { 'Content-Type': 'application/json' },
        });
      }
      if (url === '/api/accounts/me') {
        return new Response(
          JSON.stringify({
            userId: 'cust-1',
            email: 'amina@paylink.test',
            fullName: 'Amina Hassan',
            accountType: 'Customer',
            verificationLevel: 'Basic',
          }),
          { status: 200, headers: { 'Content-Type': 'application/json' } },
        );
      }
      return new Response(null, { status: 404 });
    });

    renderApp(['/login']);

    fireEvent.change(screen.getByLabelText(/email/i), { target: { value: 'amina@paylink.test' } });
    fireEvent.change(screen.getByLabelText(/password/i), { target: { value: 'Pass!1234' } });
    fireEvent.click(screen.getByRole('button', { name: /sign in/i }));

    expect(await screen.findByRole('heading', { name: /customer workspace/i })).toBeInTheDocument();
    expect(getStoredToken()).toBe('customer-token-1');
    expect(screen.getByLabelText(/verification level/i)).toHaveTextContent(/basic/i);
  });

  it('registers a new customer, logs them in, and stores Bearer token in sessionStorage', async () => {
    vi.spyOn(globalThis, 'fetch').mockImplementation(async (input) => {
      const url = typeof input === 'string' ? input : input.toString();
      if (url === '/api/accounts/customers') {
        return new Response(
          JSON.stringify({
            userId: 'cust-2',
            email: 'omar@paylink.test',
            fullName: 'Omar Ali',
            accountType: 'Customer',
          }),
          { status: 201, headers: { 'Content-Type': 'application/json' } },
        );
      }
      if (url === '/api/accounts/login') {
        return new Response(JSON.stringify({ accessToken: 'new-cust-token' }), {
          status: 200,
          headers: { 'Content-Type': 'application/json' },
        });
      }
      if (url === '/api/accounts/me') {
        return new Response(
          JSON.stringify({
            userId: 'cust-2',
            email: 'omar@paylink.test',
            fullName: 'Omar Ali',
            accountType: 'Customer',
            verificationLevel: 'Basic',
          }),
          { status: 200, headers: { 'Content-Type': 'application/json' } },
        );
      }
      return new Response(null, { status: 404 });
    });

    renderApp(['/register']);

    expect(screen.getByText(/at least 8 characters/i)).toBeInTheDocument();
    expect(screen.getByText(/uppercase/i)).toBeInTheDocument();
    expect(screen.getByText(/lowercase/i)).toBeInTheDocument();
    expect(screen.getByText(/at least one digit/i)).toBeInTheDocument();
    expect(screen.getByText(/special character/i)).toBeInTheDocument();

    fireEvent.change(screen.getByLabelText(/full name/i), { target: { value: 'Omar Ali' } });
    fireEvent.change(screen.getByLabelText(/email/i), { target: { value: 'omar@paylink.test' } });
    fireEvent.change(screen.getByLabelText(/phone number/i), { target: { value: '+201000000123' } });
    fireEvent.change(screen.getByLabelText(/password/i), { target: { value: 'Pass!1234' } });
    fireEvent.click(screen.getByRole('button', { name: /create account/i }));

    expect(await screen.findByRole('heading', { name: /customer workspace/i })).toBeInTheDocument();
    expect(getStoredToken()).toBe('new-cust-token');
  });

  it('displays a clear Account blocked message when login returns 403 Forbidden', async () => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(new Response(null, { status: 403 }));

    renderApp(['/login']);

    fireEvent.change(screen.getByLabelText(/email/i), { target: { value: 'blocked@paylink.test' } });
    fireEvent.change(screen.getByLabelText(/password/i), { target: { value: 'Pass!1234' } });
    fireEvent.click(screen.getByRole('button', { name: /sign in/i }));

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent(/account blocked/i);
    expect(getStoredToken()).toBeNull();
  });

  it('preserves session across reload when token is in sessionStorage and signs out cleanly', async () => {
    setStoredToken('persisted-token');

    vi.spyOn(globalThis, 'fetch').mockResolvedValue(
      new Response(
        JSON.stringify({
          userId: 'agent-1',
          email: 'agent@paylink.test',
          fullName: 'Agent Karim',
          accountType: 'Agent',
          verificationLevel: null,
        }),
        { status: 200, headers: { 'Content-Type': 'application/json' } },
      ),
    );

    renderApp(['/']);

    expect(await screen.findByRole('heading', { name: /agent workspace/i })).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: /sign out/i }));

    expect(await screen.findByRole('heading', { name: /sign in/i })).toBeInTheDocument();
    expect(getStoredToken()).toBeNull();
  });

  it('clears sessionStorage and redirects to login when an API call returns 401', async () => {
    setStoredToken('stale-token');

    let expireSession = false;

    vi.spyOn(globalThis, 'fetch').mockImplementation(async (input) => {
      const url = typeof input === 'string' ? input : input.toString();
      if (url === '/api/accounts/me') {
        return new Response(
          JSON.stringify({
            userId: 'cust-1',
            email: 'amina@paylink.test',
            fullName: 'Amina Hassan',
            accountType: 'Customer',
            verificationLevel: 'Verified',
          }),
          { status: 200, headers: { 'Content-Type': 'application/json' } },
        );
      }
      if (!expireSession && url === '/api/wallet') {
        return new Response(
          JSON.stringify({
            ownerUserId: 'cust-1',
            currency: 'EGP',
            availableBalance: 0,
            heldBalance: 0,
          }),
          { status: 200, headers: { 'Content-Type': 'application/json' } },
        );
      }
      if (!expireSession && url === '/api/wallet/ledger') {
        return new Response(JSON.stringify([]), {
          status: 200,
          headers: { 'Content-Type': 'application/json' },
        });
      }
      if (!expireSession && url === '/api/billers') {
        return new Response(JSON.stringify([]), {
          status: 200,
          headers: { 'Content-Type': 'application/json' },
        });
      }
      if (!expireSession && url === '/api/payments') {
        return new Response(JSON.stringify([]), {
          status: 200,
          headers: { 'Content-Type': 'application/json' },
        });
      }
      return new Response(null, { status: 401 });
    });

    renderApp(['/customer']);
    expect(await screen.findByRole('heading', { name: /customer workspace/i })).toBeInTheDocument();

    expireSession = true;

    await act(async () => {
      await expect(apiFetch('/wallet')).rejects.toThrow();
    });

    await waitFor(() => {
      expect(screen.getByRole('heading', { name: /sign in/i })).toBeInTheDocument();
    });
    expect(getStoredToken()).toBeNull();
  });
});
