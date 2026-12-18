import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { App } from './App';

function renderApp() {
  const queryClient = new QueryClient({
    defaultOptions: {
      queries: {
        retry: false,
      },
    },
  });

  return render(
    <QueryClientProvider client={queryClient}>
      <MemoryRouter initialEntries={['/health']}>
        <App />
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

describe('App system health view', () => {
  afterEach(() => {
    vi.restoreAllMocks();
  });

  it('shows loading state and renders healthy status from /api/health', async () => {
    let resolveFetch!: (value: Response) => void;
    const fetchMock = vi.spyOn(globalThis, 'fetch').mockImplementation(
      () =>
        new Promise<Response>((resolve) => {
          resolveFetch = resolve;
        }),
    );

    renderApp();

    expect(screen.getByText(/checking/i)).toBeInTheDocument();
    expect(fetchMock).toHaveBeenCalledWith('/api/health', expect.any(Object));

    resolveFetch(
      new Response(JSON.stringify('healthy'), {
        status: 200,
        headers: { 'Content-Type': 'application/json' },
      }),
    );

    expect(await screen.findByText(/healthy/i)).toBeInTheDocument();
  });

  it('renders an error alert when /api/health returns a non-OK status', async () => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(
      new Response('Service Unavailable', { status: 503 }),
    );

    renderApp();

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent(/503/);
  });

  it('renders an error alert when /api/health rejects with a network error', async () => {
    vi.spyOn(globalThis, 'fetch').mockRejectedValue(new Error('Network down'));

    renderApp();

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent(/Network down/);
  });
});
