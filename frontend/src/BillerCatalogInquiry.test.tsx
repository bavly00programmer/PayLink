import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { App } from './App';
import type { AccountSummary } from './api/auth';
import { setStoredToken } from './api/session';

const CUSTOMER_ACCOUNT: AccountSummary = {
  userId: 'cust-1',
  email: 'cust@paylink.test',
  fullName: 'Nadia Hassan',
  accountType: 'Customer',
  verificationLevel: 'Verified',
};

function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' },
  });
}

function renderWorkspace(initialPath = '/customer') {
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

const SAMPLE_BILLERS = [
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
        code: 'ELECTRO_BILL',
        name: 'Electricity Bill',
        feeCategory: 'Electricity',
        integrationMode: 'LiveSync',
        minAmount: 10,
        maxAmount: 10000,
        isActive: true,
        requiredInputFields: [
          {
            fieldName: 'MeterNumber',
            displayName: 'Meter Number',
            dataType: 'string',
            isRequired: true,
          },
          {
            fieldName: 'RegionCode',
            displayName: 'Region Code',
            dataType: 'number',
            isRequired: false,
          },
        ],
      },
    ],
  },
  {
    id: 2,
    code: 'TOPUPNET',
    name: 'TopUpNet',
    isActive: true,
    services: [
      {
        serviceId: 20,
        billerId: 2,
        billerCode: 'TOPUPNET',
        billerName: 'TopUpNet',
        billerIsActive: true,
        code: 'TOPUP_MOBILE',
        name: 'Mobile Top-Up',
        feeCategory: 'MobileTopUp',
        integrationMode: 'LiveAsync',
        minAmount: 5,
        maxAmount: 1000,
        isActive: true,
        requiredInputFields: [
          {
            fieldName: 'MobileNumber',
            displayName: 'Mobile Number',
            dataType: 'phone',
            isRequired: true,
          },
        ],
      },
    ],
  },
  {
    id: 3,
    code: 'NETCO',
    name: 'NetCo',
    isActive: true,
    services: [
      {
        serviceId: 30,
        billerId: 3,
        billerCode: 'NETCO',
        billerName: 'NetCo',
        billerIsActive: true,
        code: 'NETCO_BATCH',
        name: 'Enterprise Fiber Batch',
        feeCategory: 'Internet',
        integrationMode: 'Batch',
        minAmount: 50,
        maxAmount: 5000,
        isActive: true,
        requiredInputFields: [
          {
            fieldName: 'AccountNumber',
            displayName: 'Account Number',
            dataType: 'string',
            isRequired: true,
          },
        ],
      },
    ],
  },
];

function mockFetch(options?: {
  account?: AccountSummary;
  inquiryHandler?: (body: { billerServiceId: number; customerInput: Record<string, string> }) => Promise<Response>;
  feeQuoteHandler?: (url: string) => Promise<Response>;
}) {
  const account = options?.account ?? CUSTOMER_ACCOUNT;

  return vi.spyOn(globalThis, 'fetch').mockImplementation((input, init) => {
    const url = typeof input === 'string' ? input : input instanceof URL ? input.toString() : input.url;
    if (url.endsWith('/accounts/me')) {
      return Promise.resolve(jsonResponse(account));
    }
    if (url.endsWith('/wallet')) {
      return Promise.resolve(
        jsonResponse({
          ownerUserId: account.userId,
          currency: 'EGP',
          availableBalance: 500,
          heldBalance: 0,
        }),
      );
    }
    if (url.endsWith('/wallet/ledger')) {
      return Promise.resolve(jsonResponse([]));
    }
    if (url.endsWith('/billers')) {
      return Promise.resolve(jsonResponse(SAMPLE_BILLERS));
    }
    if (url.endsWith('/bill-inquiries') && init?.method === 'POST') {
      const parsed = JSON.parse(String(init.body)) as {
        billerServiceId: number;
        customerInput: Record<string, string>;
      };
      if (options?.inquiryHandler) {
        return options.inquiryHandler(parsed);
      }
      return Promise.resolve(
        jsonResponse({
          billerServiceId: parsed.billerServiceId,
          billerCode: 'ELECTROCO',
          serviceCode: 'ELECTRO_BILL',
          billAmount: 145.5,
          feeAmount: 4.5,
          totalAmount: 150.0,
          externalReference: 'INQ-9001',
        }),
      );
    }
    if (url.includes('/fees/quote')) {
      if (options?.feeQuoteHandler) {
        return options.feeQuoteHandler(url);
      }
      const parsedUrl = new URL(url, 'http://localhost');
      const billAmount = Number(parsedUrl.searchParams.get('billAmount') ?? '0');
      const serviceFee = Number((billAmount * 0.03).toFixed(2));
      return Promise.resolve(
        jsonResponse({
          billAmount,
          serviceFee,
          totalAmount: Number((billAmount + serviceFee).toFixed(2)),
          promotionApplied: false,
          promotionName: null,
        }),
      );
    }
    return Promise.reject(new Error(`Unexpected fetch to ${url}`));
  });
}

describe('Biller Catalog browsing and schema-driven Bill Inquiry', () => {
  beforeEach(() => {
    sessionStorage.clear();
    setStoredToken('valid-token');
  });

  afterEach(() => {
    vi.restoreAllMocks();
    sessionStorage.clear();
  });

  it('allows selecting an active Biller and Biller Service and renders Customer Input fields dynamically', async () => {
    mockFetch();
    renderWorkspace('/customer?tab=pay-bills');

    expect(await screen.findByRole('heading', { name: /biller catalog & bill inquiry/i })).toBeInTheDocument();

    const billerSelect = await screen.findByLabelText(/^biller$/i);
    expect(billerSelect).toHaveValue('ELECTROCO');

    const serviceSelect = screen.getByLabelText(/biller service/i);
    expect(serviceSelect).toHaveValue('10');

    const meterInput = screen.getByLabelText(/meter number/i);
    expect(meterInput).toHaveAttribute('type', 'text');
    expect(meterInput).toBeRequired();

    const regionInput = screen.getByLabelText(/region code/i);
    expect(regionInput).toHaveAttribute('type', 'number');
    expect(regionInput).not.toBeRequired();

    fireEvent.change(billerSelect, { target: { value: 'TOPUPNET' } });

    expect(screen.queryByLabelText(/meter number/i)).not.toBeInTheDocument();
    const mobileInput = await screen.findByLabelText(/mobile number/i);
    expect(mobileInput).toHaveAttribute('type', 'tel');
    expect(mobileInput).toBeRequired();
  });

  it('validates required and typed Customer Input fields before submitting Bill Inquiry', async () => {
    const fetchSpy = mockFetch();
    renderWorkspace('/customer?tab=pay-bills');

    const submitButton = await screen.findByRole('button', { name: /run bill inquiry/i });
    fireEvent.click(submitButton);

    expect(await screen.findByText(/meter number is required/i)).toBeInTheDocument();
    expect(screen.queryByText(/region code is required/i)).not.toBeInTheDocument();

    // Switch to TopUpNet (phone field) and enter an invalid phone number
    const billerSelect = screen.getByLabelText(/^biller$/i);
    fireEvent.change(billerSelect, { target: { value: 'TOPUPNET' } });

    const mobileInput = await screen.findByLabelText(/mobile number/i);
    fireEvent.change(mobileInput, { target: { value: 'abc' } });
    fireEvent.click(screen.getByRole('button', { name: /run bill inquiry/i }));

    expect(await screen.findByText(/mobile number must be a valid phone number/i)).toBeInTheDocument();

    // Verify POST /bill-inquiries was never called
    const inquiryCalls = fetchSpy.mock.calls.filter(([input]) => {
      const url = typeof input === 'string' ? input : input instanceof URL ? input.toString() : input.url;
      return url.endsWith('/bill-inquiries');
    });
    expect(inquiryCalls).toHaveLength(0);
  });

  it('renders and validates email, integer, and date Customer Input schemas', async () => {
    const customBillers = [
      {
        id: 3,
        code: 'GOVTAX',
        name: 'GovTax',
        isActive: true,
        services: [
          {
            serviceId: 30,
            billerId: 3,
            billerCode: 'GOVTAX',
            billerName: 'GovTax',
            billerIsActive: true,
            code: 'TAX_FILING',
            name: 'Tax Filing',
            feeCategory: 'Government',
            integrationMode: 'LiveSync',
            minAmount: 50,
            maxAmount: 50000,
            isActive: true,
            requiredInputFields: [
              { fieldName: 'TaxYear', displayName: 'Tax Year', dataType: 'integer', isRequired: true },
              { fieldName: 'ReceiptEmail', displayName: 'Receipt Email', dataType: 'email', isRequired: true },
              { fieldName: 'DueDate', displayName: 'Due Date', dataType: 'date', isRequired: false },
            ],
          },
        ],
      },
    ];

    vi.spyOn(globalThis, 'fetch').mockImplementation((input) => {
      const url = typeof input === 'string' ? input : input instanceof URL ? input.toString() : input.url;
      if (url.endsWith('/accounts/me')) return Promise.resolve(jsonResponse(CUSTOMER_ACCOUNT));
      if (url.endsWith('/wallet')) {
        return Promise.resolve(
          jsonResponse({ ownerUserId: 'cust-1', currency: 'EGP', availableBalance: 500, heldBalance: 0 }),
        );
      }
      if (url.endsWith('/wallet/ledger')) return Promise.resolve(jsonResponse([]));
      if (url.endsWith('/billers')) return Promise.resolve(jsonResponse(customBillers));
      if (url.includes('/fees/quote')) {
      if (options?.feeQuoteHandler) {
        return options.feeQuoteHandler(url);
      }
      const parsedUrl = new URL(url, 'http://localhost');
      const billAmount = Number(parsedUrl.searchParams.get('billAmount') ?? '0');
      const serviceFee = Number((billAmount * 0.03).toFixed(2));
      return Promise.resolve(
        jsonResponse({
          billAmount,
          serviceFee,
          totalAmount: Number((billAmount + serviceFee).toFixed(2)),
          promotionApplied: false,
          promotionName: null,
        }),
      );
    }
    return Promise.reject(new Error(`Unexpected fetch to ${url}`));
    });

    renderWorkspace('/customer?tab=pay-bills');

    const taxYearInput = await screen.findByLabelText(/tax year/i);
    const emailInput = screen.getByLabelText(/receipt email/i);
    const dateInput = screen.getByLabelText(/due date/i);

    expect(taxYearInput).toHaveAttribute('type', 'number');
    expect(emailInput).toHaveAttribute('type', 'email');
    expect(dateInput).toHaveAttribute('type', 'date');

    fireEvent.change(taxYearInput, { target: { value: '2026.5' } });
    fireEvent.change(emailInput, { target: { value: 'invalid-email' } });
    fireEvent.click(screen.getByRole('button', { name: /run bill inquiry/i }));

    expect(await screen.findByText(/tax year must be a whole number/i)).toBeInTheDocument();
    expect(screen.getByText(/receipt email must be a valid email address/i)).toBeInTheDocument();
  });

  it('submits a Bill Inquiry and displays bill amount, Service Fee, total amount, and external reference', async () => {
    let capturedBody: { billerServiceId: number; customerInput: Record<string, string> } | null = null;
    mockFetch({
      inquiryHandler: (body) => {
        capturedBody = body;
        return Promise.resolve(
          jsonResponse({
            billerServiceId: body.billerServiceId,
            billerCode: 'ELECTROCO',
            serviceCode: 'ELECTRO_BILL',
            billAmount: 145.5,
            feeAmount: 4.5,
            totalAmount: 150.0,
            externalReference: 'INQ-9001',
          }),
        );
      },
    });

    renderWorkspace('/customer?tab=pay-bills');

    const meterInput = await screen.findByLabelText(/meter number/i);
    fireEvent.change(meterInput, { target: { value: 'MTR-12345' } });
    fireEvent.click(screen.getByRole('button', { name: /run bill inquiry/i }));

    const summary = await screen.findByLabelText(/bill inquiry result/i);
    expect(summary).toHaveTextContent('EGP 145.50');
    expect(summary).toHaveTextContent('Service Fee');
    expect(summary).toHaveTextContent('EGP 4.50');
    expect(summary).toHaveTextContent('EGP 150.00');
    expect(summary).toHaveTextContent('INQ-9001');

    expect(capturedBody).toEqual({
      billerServiceId: 10,
      customerInput: { MeterNumber: 'MTR-12345' },
    });
  });

  it('displays clear error feedback on Bill Inquiry refusal or timeout', async () => {
    mockFetch({
      inquiryHandler: () =>
        Promise.resolve(
          jsonResponse(
            {
              title: 'Gateway Timeout',
              status: 504,
              detail: 'Biller inquiry timed out.',
            },
            504,
          ),
        ),
    });

    renderWorkspace('/customer?tab=pay-bills');

    const meterInput = await screen.findByLabelText(/meter number/i);
    fireEvent.change(meterInput, { target: { value: 'MTR-99999' } });
    fireEvent.click(screen.getByRole('button', { name: /run bill inquiry/i }));

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('Biller inquiry timed out.');
    expect(screen.queryByLabelText(/bill inquiry result/i)).not.toBeInTheDocument();
  });

  it('exposes Biller Catalog and Bill Inquiry in the Agent workspace', async () => {
    mockFetch({
      account: {
        userId: 'agent-1',
        email: 'agent@paylink.test',
        fullName: 'Omar Agent',
        accountType: 'Agent',
        verificationLevel: null,
      },
    });

    renderWorkspace('/agent?tab=pay-on-behalf');

    expect(await screen.findByRole('heading', { name: /agent workspace/i })).toBeInTheDocument();
    const meterInput = await screen.findByLabelText(/meter number/i);
    fireEvent.change(meterInput, { target: { value: 'MTR-777' } });
    fireEvent.click(screen.getByRole('button', { name: /run bill inquiry/i }));

    const summary = await screen.findByLabelText(/bill inquiry result/i);
    expect(summary).toHaveTextContent('INQ-9001');
  });

  it('clears prior Bill Inquiry Summary when any Customer Input field is edited', async () => {
    mockFetch();
    renderWorkspace('/customer?tab=pay-bills');

    const meterInput = await screen.findByLabelText(/meter number/i);
    fireEvent.change(meterInput, { target: { value: 'MTR-12345' } });
    fireEvent.click(screen.getByRole('button', { name: /run bill inquiry/i }));

    expect(await screen.findByLabelText(/bill inquiry result/i)).toBeInTheDocument();

    fireEvent.change(meterInput, { target: { value: 'MTR-99999' } });

    expect(screen.queryByLabelText(/bill inquiry result/i)).not.toBeInTheDocument();
  });

  it('clears Bill Inquiry Summary when Direct Bill Amount is entered so it cannot silently override the summary', async () => {
    mockFetch();
    renderWorkspace('/customer?tab=pay-bills');

    const meterInput = await screen.findByLabelText(/meter number/i);
    fireEvent.change(meterInput, { target: { value: 'MTR-12345' } });
    fireEvent.click(screen.getByRole('button', { name: /run bill inquiry/i }));

    expect(await screen.findByLabelText(/bill inquiry result/i)).toBeInTheDocument();

    const directAmountInput = screen.getByLabelText(/direct bill amount/i);
    fireEvent.change(directAmountInput, { target: { value: '200' } });

    expect(screen.queryByLabelText(/bill inquiry result/i)).not.toBeInTheDocument();
  });

  it('fetches GET /fees/quote for Direct Bill Amount without prior Bill Inquiry and previews bill amount, Service Fee, promotion status, and total', async () => {
    let capturedQuoteUrl: string | null = null;
    mockFetch({
      feeQuoteHandler: (url) => {
        capturedQuoteUrl = url;
        return Promise.resolve(
          jsonResponse({
            billAmount: 100,
            serviceFee: 1.5,
            totalAmount: 101.5,
            promotionApplied: true,
            promotionName: 'Summer Top-Up Promo',
          }),
        );
      },
    });

    renderWorkspace('/customer?tab=pay-bills');

    const billerSelect = await screen.findByLabelText(/^biller$/i);
    fireEvent.change(billerSelect, { target: { value: 'TOPUPNET' } });

    const mobileInput = await screen.findByLabelText(/mobile number/i);
    fireEvent.change(mobileInput, { target: { value: '01012345678' } });

    const directAmountInput = screen.getByLabelText(/direct bill amount/i);
    fireEvent.change(directAmountInput, { target: { value: '100' } });

    const preview = await screen.findByLabelText(/service fee quote preview/i);
    expect(preview).toHaveTextContent('EGP 100.00');
    expect(preview).toHaveTextContent('EGP 1.50');
    expect(preview).toHaveTextContent('EGP 101.50');
    expect(preview).toHaveTextContent('Summer Top-Up Promo');
    expect(capturedQuoteUrl).toContain('/fees/quote?');
    expect(capturedQuoteUrl).toContain('billerServiceId=20');
    expect(capturedQuoteUrl).toContain('category=MobileTopUp');
    expect(capturedQuoteUrl).toContain('billAmount=100');
  });

  it('shows an explicit batch-only notice and disables live Bill Inquiry and payment controls for Batch-mode services', async () => {
    const fetchSpy = mockFetch();
    renderWorkspace('/customer?tab=pay-bills');

    const billerSelect = await screen.findByLabelText(/^biller$/i);
    fireEvent.change(billerSelect, { target: { value: 'NETCO' } });

    const batchNotice = await screen.findByLabelText(/batch service notice/i);
    expect(batchNotice).toHaveTextContent(/batch/i);

    const inquiryButton = screen.getByRole('button', { name: /run bill inquiry/i });
    expect(inquiryButton).toBeDisabled();

    const directAmountInput = screen.getByLabelText(/direct bill amount/i);
    expect(directAmountInput).toBeDisabled();

    expect(screen.queryByRole('button', { name: /pay bill/i })).not.toBeInTheDocument();

    fireEvent.click(inquiryButton);
    const inquiryCalls = fetchSpy.mock.calls.filter(([input]) => {
      const url = typeof input === 'string' ? input : input instanceof URL ? input.toString() : input.url;
      return url.endsWith('/bill-inquiries');
    });
    expect(inquiryCalls).toHaveLength(0);
  });
});
