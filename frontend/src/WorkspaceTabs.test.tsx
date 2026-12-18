import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { AuthProvider } from './auth/AuthContext';
import {
  AdminWorkspacePage,
  AgentWorkspacePage,
  CustomerWorkspacePage,
  SupportWorkspacePage,
} from './pages/workspaces';

function renderWithProviders(ui: React.ReactElement, initialEntry = '/') {
  const queryClient = new QueryClient({
    defaultOptions: { queries: { retry: false } },
  });

  return render(
    <QueryClientProvider client={queryClient}>
      <AuthProvider>
        <MemoryRouter initialEntries={[initialEntry]}>{ui}</MemoryRouter>
      </AuthProvider>
    </QueryClientProvider>,
  );
}

describe('Accessible Role Workspace tabbed navigation', () => {
  beforeEach(() => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(
      new Response(JSON.stringify([]), {
        status: 200,
        headers: { 'Content-Type': 'application/json' },
      }),
    );
  });

  afterEach(() => {
    vi.restoreAllMocks();
  });

  it('organizes Customer workspace behind accessible tabs with keyboard navigation', () => {
    renderWithProviders(<CustomerWorkspacePage />);

    const tablist = screen.getByRole('tablist');
    expect(tablist).toBeInTheDocument();

    const walletTab = screen.getByRole('tab', { name: /wallet/i });
    const billsTab = screen.getByRole('tab', { name: /pay bills/i });
    const historyTab = screen.getByRole('tab', { name: /payment history/i });

    expect(walletTab).toHaveAttribute('aria-selected', 'true');
    expect(billsTab).toHaveAttribute('aria-selected', 'false');
    expect(screen.getByRole('tabpanel')).toBeInTheDocument();

    // Keyboard ArrowRight moves to Pay Bills
    fireEvent.keyDown(walletTab, { key: 'ArrowRight' });
    expect(billsTab).toHaveAttribute('aria-selected', 'true');
    expect(screen.getByRole('heading', { name: /biller catalog/i })).toBeInTheDocument();

    // Click Payment History tab
    fireEvent.click(historyTab);
    expect(historyTab).toHaveAttribute('aria-selected', 'true');
    expect(screen.getByRole('heading', { name: /payment history/i })).toBeInTheDocument();
  });

  it('syncs Admin workspace active tab with ?tab= URL query parameter', () => {
    renderWithProviders(<AdminWorkspacePage />, '/admin?tab=analytics');

    const analyticsTab = screen.getByRole('tab', { name: /analytics/i });
    expect(analyticsTab).toHaveAttribute('aria-selected', 'true');
    expect(screen.getByRole('heading', { name: /financial analytics/i })).toBeInTheDocument();
  });

  it('organizes Agent and Support workspaces behind accessible tabs', () => {
    const { unmount } = renderWithProviders(<AgentWorkspacePage />);
    expect(screen.getByRole('tab', { name: /customer/i })).toHaveAttribute('aria-selected', 'true');
    fireEvent.click(screen.getByRole('tab', { name: /pay on behalf/i }));
    expect(screen.getByRole('heading', { name: /biller catalog/i })).toBeInTheDocument();
    unmount();

    renderWithProviders(<SupportWorkspacePage />);
    expect(screen.getByRole('tab', { name: /refund queue/i })).toHaveAttribute('aria-selected', 'true');
    fireEvent.click(screen.getByRole('tab', { name: /customer accounts/i }));
    expect(screen.getByRole('heading', { name: /customer accounts/i })).toBeInTheDocument();
  });
});
