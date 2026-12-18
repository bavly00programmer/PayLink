import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { App } from './App';
import type { AccountSummary } from './api/auth';
import type { BillerSummary } from './api/billers';
import { setStoredToken } from './api/session';
import { AuthProvider } from './auth/AuthContext';

const ADMIN_ACCOUNT: AccountSummary = {
  userId: 'admin-1',
  email: 'admin@paylink.test',
  fullName: 'System Admin',
  accountType: 'Admin',
  verificationLevel: null,
};

const JOB_ID = '11111111-1111-1111-1111-111111111111';
const REPORT_ID = '22222222-2222-2222-2222-222222222222';

const CSV_CONTENT = 'ExternalPaymentReference,Amount\nPAY-1,152.50\nPAY-2,300.00\n';

function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' },
  });
}

function makeBillers(): BillerSummary[] {
  return [
    {
      id: 1,
      code: 'ELECTROCO',
      name: 'ElectroCo',
      isActive: true,
      services: [
        {
          serviceId: 10,
          billerId: 1,
          billerCode: 'ELECTROCO',
          billerName: 'ElectroCo',
          billerIsActive: true,
          code: 'ELEC_BILL',
          name: 'Electricity Bill',
          feeCategory: 'Electricity',
          integrationMode: 'LiveSync',
          minAmount: 10,
          maxAmount: 5000,
          isActive: true,
          requiredInputFields: [],
        },
        {
          serviceId: 11,
          billerId: 1,
          billerCode: 'ELECTROCO',
          billerName: 'ElectroCo',
          billerIsActive: true,
          code: 'WATER_BILL',
          name: 'Water Bill',
          feeCategory: 'Water',
          integrationMode: 'LiveSync',
          minAmount: 5,
          maxAmount: 2000,
          isActive: true,
          requiredInputFields: [],
        },
      ],
    },
  ];
}

const REPORT = {
  id: REPORT_ID,
  billerServiceId: 10,
  settlementDate: '2026-12-17',
  fileName: 'settlement-2026-12-17.csv',
  settlementRecordCount: 3,
  matchedCount: 1,
  settledVolume: 452.5,
  discrepancies: [
    {
      reference: 'PAY-MISSING',
      settlementAmount: 100,
      internalAmount: null,
      category: 'MissingInternalPayment',
      internalStatus: null,
      status: 'RequiresSupportReview',
    },
    {
      reference: 'PAY-AMOUNT',
      settlementAmount: 200,
      internalAmount: 190,
      category: 'AmountMismatch',
      internalStatus: 'Completed',
      status: 'RequiresSupportReview',
    },
  ],
};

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
        <MemoryRouter initialEntries={['/admin?tab=reconciliation']}>
          <App />
        </MemoryRouter>
      </AuthProvider>
    </QueryClientProvider>,
  );
}

describe('Admin settlement reconciliation', () => {
  beforeEach(() => {
    sessionStorage.clear();
    setStoredToken('admin-token');
  });

  afterEach(() => {
    vi.restoreAllMocks();
    sessionStorage.clear();
  });

  async function findSection() {
    const section = await screen.findByRole('region', {
      name: /settlement reconciliation/i,
    });
    await within(section).findByLabelText('Biller Service');
    return section;
  }

  it('reads a selected CSV file client-side and submits it as a JSON reconciliation job', async () => {
    const billers = makeBillers();
    let submittedBody: unknown = null;

    vi.spyOn(globalThis, 'fetch').mockImplementation(async (input, init) => {
      const url = typeof input === 'string' ? input : input.toString();
      const method = (init?.method ?? 'GET').toUpperCase();
      if (url === '/api/accounts/me') return jsonResponse(ADMIN_ACCOUNT);
      if (url === '/api/admin/billers') return jsonResponse(billers);
      if (url.startsWith('/api/admin/fees/promotions/')) return jsonResponse([]);
      if (url === '/api/admin/reconciliation/jobs' && method === 'POST') {
        submittedBody = JSON.parse(String(init?.body));
        return jsonResponse({ id: JOB_ID, status: 'Pending', reportId: null, error: null }, 202);
      }
      if (url === `/api/admin/reconciliation/jobs/${JOB_ID}`) {
        return jsonResponse({ id: JOB_ID, status: 'Pending', reportId: null, error: null });
      }
      return jsonResponse({ detail: `Unhandled ${method} ${url}` }, 404);
    });

    renderAdminWorkspace();
    const section = await findSection();

    const file = new File([CSV_CONTENT], 'settlement-2026-12-17.csv', { type: 'text/csv' });
    fireEvent.change(within(section).getByLabelText('Settlement CSV File'), {
      target: { files: [file] },
    });

    const csvTextarea = within(section).getByLabelText('Or Paste CSV Content');
    await waitFor(() => {
      expect((csvTextarea as HTMLTextAreaElement).value).toBe(CSV_CONTENT);
    });
    expect(
      (within(section).getByLabelText('File Name') as HTMLInputElement).value,
    ).toBe('settlement-2026-12-17.csv');

    fireEvent.change(within(section).getByLabelText('Settlement Date'), {
      target: { value: '2026-12-17' },
    });
    fireEvent.click(within(section).getByRole('button', { name: /submit reconciliation job/i }));

    await waitFor(() => {
      expect(submittedBody).toEqual({
        billerServiceId: 10,
        settlementDate: '2026-12-17',
        fileName: 'settlement-2026-12-17.csv',
        csvContent: CSV_CONTENT,
      });
    });
  });

  it('polls the job until completion and renders the report summary and discrepancy table', async () => {
    const billers = makeBillers();
    let jobGetCount = 0;
    let reportGetCount = 0;
    let submittedBody: unknown = null;

    vi.spyOn(globalThis, 'fetch').mockImplementation(async (input, init) => {
      const url = typeof input === 'string' ? input : input.toString();
      const method = (init?.method ?? 'GET').toUpperCase();
      if (url === '/api/accounts/me') return jsonResponse(ADMIN_ACCOUNT);
      if (url === '/api/admin/billers') return jsonResponse(billers);
      if (url.startsWith('/api/admin/fees/promotions/')) return jsonResponse([]);
      if (url === '/api/admin/reconciliation/jobs' && method === 'POST') {
        submittedBody = JSON.parse(String(init?.body));
        return jsonResponse({ id: JOB_ID, status: 'Pending', reportId: null, error: null }, 202);
      }
      if (url === `/api/admin/reconciliation/jobs/${JOB_ID}`) {
        jobGetCount += 1;
        if (jobGetCount < 3) {
          return jsonResponse({ id: JOB_ID, status: 'Pending', reportId: null, error: null });
        }
        return jsonResponse({
          id: JOB_ID,
          status: 'Completed',
          reportId: REPORT_ID,
          error: null,
        });
      }
      if (url === `/api/admin/reconciliation/reports/${REPORT_ID}`) {
        reportGetCount += 1;
        return jsonResponse(REPORT);
      }
      return jsonResponse({ detail: `Unhandled ${method} ${url}` }, 404);
    });

    renderAdminWorkspace();
    const section = await findSection();

    fireEvent.change(within(section).getByLabelText('Settlement Date'), {
      target: { value: '2026-12-17' },
    });
    fireEvent.change(within(section).getByLabelText('Or Paste CSV Content'), {
      target: { value: CSV_CONTENT },
    });
    fireEvent.click(within(section).getByRole('button', { name: /submit reconciliation job/i }));

    // Polling lifecycle: Pending is shown, then the report is fetched once Completed.
    expect(await within(section).findByText(/pending/i)).toBeInTheDocument();

    await waitFor(
      () => {
        expect(within(section).getByText('PAY-MISSING')).toBeInTheDocument();
      },
      { timeout: 5000 },
    );

    expect(jobGetCount).toBeGreaterThanOrEqual(3);
    expect(reportGetCount).toBe(1);
    expect(submittedBody).toEqual({
      billerServiceId: 10,
      settlementDate: '2026-12-17',
      fileName: 'settlement.csv',
      csvContent: CSV_CONTENT,
    });

    // Report summary
    const report = within(section).getByTestId('reconciliation-report');
    expect(within(report).getByText('settlement-2026-12-17.csv')).toBeInTheDocument();
    expect(within(report).getByText('3')).toBeInTheDocument();
    expect(within(report).getByText('1')).toBeInTheDocument();
    expect(within(report).getByText('EGP 452.50')).toBeInTheDocument();

    // Itemized discrepancy table
    expect(within(report).getByText('PAY-AMOUNT')).toBeInTheDocument();
    expect(within(report).getAllByText('RequiresSupportReview')).toHaveLength(2);
    expect(within(report).getByText('EGP 100.00')).toBeInTheDocument();
    expect(within(report).getByText('EGP 190.00')).toBeInTheDocument();
    expect(within(report).getByText('EGP 200.00')).toBeInTheDocument();

    // Polling stops once the job is complete.
    const pollsAtCompletion = jobGetCount;
    await new Promise((resolve) => setTimeout(resolve, 1600));
    expect(jobGetCount).toBe(pollsAtCompletion);
  }, 15000);

  it('surfaces a failed job error and does not fetch a report', async () => {
    const billers = makeBillers();
    let reportGetCount = 0;
    let jobGetCount = 0;

    vi.spyOn(globalThis, 'fetch').mockImplementation(async (input, init) => {
      const url = typeof input === 'string' ? input : input.toString();
      const method = (init?.method ?? 'GET').toUpperCase();
      if (url === '/api/accounts/me') return jsonResponse(ADMIN_ACCOUNT);
      if (url === '/api/admin/billers') return jsonResponse(billers);
      if (url.startsWith('/api/admin/fees/promotions/')) return jsonResponse([]);
      if (url === '/api/admin/reconciliation/jobs' && method === 'POST') {
        return jsonResponse({ id: JOB_ID, status: 'Pending', reportId: null, error: null }, 202);
      }
      if (url === `/api/admin/reconciliation/jobs/${JOB_ID}`) {
        jobGetCount += 1;
        return jsonResponse({
          id: JOB_ID,
          status: 'Failed',
          reportId: null,
          error: 'Settlement processing failed. Check the file and submit it again.',
        });
      }
      if (url.startsWith('/api/admin/reconciliation/reports/')) {
        reportGetCount += 1;
        return jsonResponse(REPORT);
      }
      return jsonResponse({ detail: `Unhandled ${method} ${url}` }, 404);
    });

    renderAdminWorkspace();
    const section = await findSection();

    fireEvent.change(within(section).getByLabelText('Settlement Date'), {
      target: { value: '2026-12-17' },
    });
    fireEvent.change(within(section).getByLabelText('Or Paste CSV Content'), {
      target: { value: CSV_CONTENT },
    });
    fireEvent.click(within(section).getByRole('button', { name: /submit reconciliation job/i }));

    expect(
      await within(section).findByText(
        'Settlement processing failed. Check the file and submit it again.',
      ),
    ).toBeInTheDocument();
    expect(reportGetCount).toBe(0);

    const pollsAtFailure = jobGetCount;
    await new Promise((resolve) => setTimeout(resolve, 1600));
    expect(jobGetCount).toBe(pollsAtFailure);
  }, 15000);

  it('validates settlement date and CSV content before submitting', async () => {
    const billers = makeBillers();
    let postCount = 0;

    vi.spyOn(globalThis, 'fetch').mockImplementation(async (input, init) => {
      const url = typeof input === 'string' ? input : input.toString();
      const method = (init?.method ?? 'GET').toUpperCase();
      if (url === '/api/accounts/me') return jsonResponse(ADMIN_ACCOUNT);
      if (url === '/api/admin/billers') return jsonResponse(billers);
      if (url.startsWith('/api/admin/fees/promotions/')) return jsonResponse([]);
      if (url === '/api/admin/reconciliation/jobs' && method === 'POST') {
        postCount += 1;
        return jsonResponse({ id: JOB_ID, status: 'Pending', reportId: null, error: null }, 202);
      }
      return jsonResponse({ detail: `Unhandled ${method} ${url}` }, 404);
    });

    renderAdminWorkspace();
    const section = await findSection();

    fireEvent.click(within(section).getByRole('button', { name: /submit reconciliation job/i }));
    expect(
      await within(section).findByText(/settlement date is required/i),
    ).toBeInTheDocument();
    expect(postCount).toBe(0);

    fireEvent.change(within(section).getByLabelText('Settlement Date'), {
      target: { value: '2026-12-17' },
    });
    fireEvent.click(within(section).getByRole('button', { name: /submit reconciliation job/i }));
    expect(
      await within(section).findByText(/settlement csv content is required/i),
    ).toBeInTheDocument();
    expect(postCount).toBe(0);
  });

  it('rejects a non-CSV file selection instead of reading it', async () => {
    const billers = makeBillers();
    let postCount = 0;

    vi.spyOn(globalThis, 'fetch').mockImplementation(async (input, init) => {
      const url = typeof input === 'string' ? input : input.toString();
      const method = (init?.method ?? 'GET').toUpperCase();
      if (url === '/api/accounts/me') return jsonResponse(ADMIN_ACCOUNT);
      if (url === '/api/admin/billers') return jsonResponse(billers);
      if (url.startsWith('/api/admin/fees/promotions/')) return jsonResponse([]);
      if (url === '/api/admin/reconciliation/jobs' && method === 'POST') {
        postCount += 1;
        return jsonResponse({ id: JOB_ID, status: 'Pending', reportId: null, error: null }, 202);
      }
      return jsonResponse({ detail: `Unhandled ${method} ${url}` }, 404);
    });

    renderAdminWorkspace();
    const section = await findSection();

    fireEvent.change(within(section).getByLabelText('Settlement Date'), {
      target: { value: '2026-12-17' },
    });
    const textFile = new File(['not,a,settlement'], 'notes.txt', { type: 'text/plain' });
    fireEvent.change(within(section).getByLabelText('Settlement CSV File'), {
      target: { files: [textFile] },
    });

    expect(
      await within(section).findByText(/please select a \.csv settlement file/i),
    ).toBeInTheDocument();
    expect(
      (within(section).getByLabelText('Or Paste CSV Content') as HTMLTextAreaElement).value,
    ).toBe('');

    fireEvent.click(within(section).getByRole('button', { name: /submit reconciliation job/i }));
    expect(
      await within(section).findByText(/settlement csv content is required/i),
    ).toBeInTheDocument();
    expect(postCount).toBe(0);
  });

  it('stops polling and surfaces the error when polling the job fails', async () => {
    const billers = makeBillers();
    let jobGetCount = 0;

    vi.spyOn(globalThis, 'fetch').mockImplementation(async (input, init) => {
      const url = typeof input === 'string' ? input : input.toString();
      const method = (init?.method ?? 'GET').toUpperCase();
      if (url === '/api/accounts/me') return jsonResponse(ADMIN_ACCOUNT);
      if (url === '/api/admin/billers') return jsonResponse(billers);
      if (url.startsWith('/api/admin/fees/promotions/')) return jsonResponse([]);
      if (url === '/api/admin/reconciliation/jobs' && method === 'POST') {
        return jsonResponse({ id: JOB_ID, status: 'Pending', reportId: null, error: null }, 202);
      }
      if (url === `/api/admin/reconciliation/jobs/${JOB_ID}`) {
        jobGetCount += 1;
        return jsonResponse({ detail: 'Job lookup unavailable' }, 500);
      }
      return jsonResponse({ detail: `Unhandled ${method} ${url}` }, 404);
    });

    renderAdminWorkspace();
    const section = await findSection();

    fireEvent.change(within(section).getByLabelText('Settlement Date'), {
      target: { value: '2026-12-17' },
    });
    fireEvent.change(within(section).getByLabelText('Or Paste CSV Content'), {
      target: { value: CSV_CONTENT },
    });
    fireEvent.click(within(section).getByRole('button', { name: /submit reconciliation job/i }));

    expect(await within(section).findByText('Job lookup unavailable')).toBeInTheDocument();

    const pollsAtError = jobGetCount;
    await new Promise((resolve) => setTimeout(resolve, 1600));
    expect(jobGetCount).toBe(pollsAtError);
  }, 15000);

  it('lists recent reconciliation jobs and reopens a completed discrepancy report', async () => {
    const billers = makeBillers();
    const recentJobs = [
      {
        id: JOB_ID,
        billerServiceId: 10,
        settlementDate: '2026-12-17',
        fileName: 'settlement-2026-12-17.csv',
        submittedAtUtc: '2026-12-18T10:00:00Z',
        status: 'Completed',
        reportId: REPORT_ID,
        error: null,
      },
      {
        id: '33333333-3333-3333-3333-333333333333',
        billerServiceId: 11,
        settlementDate: '2026-12-16',
        fileName: 'bad-file.csv',
        submittedAtUtc: '2026-12-17T09:00:00Z',
        status: 'Failed',
        reportId: null,
        error: 'Settlement processing failed.',
      },
    ];

    vi.spyOn(globalThis, 'fetch').mockImplementation(async (input, init) => {
      const url = typeof input === 'string' ? input : input.toString();
      const method = (init?.method ?? 'GET').toUpperCase();
      if (url === '/api/accounts/me') return jsonResponse(ADMIN_ACCOUNT);
      if (url === '/api/admin/billers') return jsonResponse(billers);
      if (url.startsWith('/api/admin/fees/promotions/')) return jsonResponse([]);
      if (url === '/api/admin/reconciliation/jobs' && method === 'GET') {
        return jsonResponse(recentJobs);
      }
      if (url === `/api/admin/reconciliation/reports/${REPORT_ID}` && method === 'GET') {
        return jsonResponse(REPORT);
      }
      return jsonResponse({ detail: `Unhandled ${method} ${url}` }, 404);
    });

    renderAdminWorkspace();
    const section = await findSection();

    expect(await within(section).findByText('settlement-2026-12-17.csv')).toBeInTheDocument();
    expect(within(section).getByText('bad-file.csv')).toBeInTheDocument();

    fireEvent.click(within(section).getByRole('button', { name: /view report/i }));

    const reportPanel = await within(section).findByTestId('reconciliation-report');
    expect(within(reportPanel).getByText('PAY-MISSING')).toBeInTheDocument();
    expect(within(reportPanel).getByText('PAY-AMOUNT')).toBeInTheDocument();
  });
});
