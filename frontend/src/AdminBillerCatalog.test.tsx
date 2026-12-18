import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { App } from './App';
import type { AccountSummary } from './api/auth';
import type { BillerSummary } from './api/billers';
import { setStoredToken } from './api/session';
import { AuthProvider } from './auth/AuthContext';
import { BillerCatalogInquirySection } from './components/BillerCatalogInquirySection';

const ADMIN_ACCOUNT: AccountSummary = {
  userId: 'admin-1',
  email: 'admin@paylink.test',
  fullName: 'System Admin',
  accountType: 'Admin',
  verificationLevel: null,
};

function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' },
  });
}

function makeInitialBillers(): BillerSummary[] {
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
          requiredInputFields: [
            {
              fieldName: 'MeterNumber',
              displayName: 'Meter Number',
              dataType: 'string',
              isRequired: true,
            },
          ],
        },
      ],
    },
    {
      id: 2,
      code: 'OLDGAS',
      name: 'OldGas Co',
      isActive: false,
      services: [
        {
          serviceId: 20,
          billerId: 2,
          billerCode: 'OLDGAS',
          billerName: 'OldGas Co',
          billerIsActive: false,
          code: 'GAS_MONTHLY',
          name: 'Monthly Gas',
          feeCategory: 'Water',
          integrationMode: 'Batch',
          minAmount: 20,
          maxAmount: 1500,
          isActive: false,
          requiredInputFields: [],
        },
      ],
    },
  ];
}

describe('Admin Biller & Biller Service Catalog management', () => {
  beforeEach(() => {
    sessionStorage.clear();
    setStoredToken('admin-token');
  });

  afterEach(() => {
    vi.restoreAllMocks();
    sessionStorage.clear();
  });

  it('displays both active and inactive billers and services, and allows creating, renaming, and toggling billers', async () => {
    const store = makeInitialBillers();
    let nextBillerId = 3;

    const fetchMock = vi.spyOn(globalThis, 'fetch').mockImplementation(async (input, init) => {
      const url = typeof input === 'string' ? input : input.toString();
      const method = init?.method ?? 'GET';

      if (url.endsWith('/accounts/me')) {
        return jsonResponse(ADMIN_ACCOUNT);
      }
      if (url.endsWith('/admin/billers') && method === 'GET') {
        return jsonResponse(structuredClone(store));
      }
      if (url.endsWith('/billers') && method === 'GET') {
        return jsonResponse(
          structuredClone(
            store
              .filter((b) => b.isActive)
              .map((b) => ({
                ...b,
                services: b.services.filter((s) => s.isActive),
              })),
          ),
        );
      }
      if (url.endsWith('/admin/billers') && method === 'POST') {
        const body = JSON.parse(String(init?.body)) as { code: string; name: string; isActive?: boolean };
        const created: BillerSummary = {
          id: nextBillerId++,
          code: body.code.trim().toUpperCase(),
          name: body.name.trim(),
          isActive: body.isActive ?? true,
          services: [],
        };
        store.push(created);
        return jsonResponse(created, 201);
      }
      if (url.match(/\/admin\/billers\/\d+$/) && method === 'PUT') {
        const id = Number(url.split('/').pop());
        const body = JSON.parse(String(init?.body)) as { name: string };
        const target = store.find((b) => b.id === id)!;
        target.name = body.name.trim();
        return jsonResponse(structuredClone(target));
      }
      if (url.match(/\/admin\/billers\/\d+\/status$/) && method === 'PATCH') {
        const parts = url.split('/');
        const id = Number(parts[parts.length - 2]);
        const body = JSON.parse(String(init?.body)) as { isActive: boolean };
        const target = store.find((b) => b.id === id)!;
        target.isActive = body.isActive;
        return jsonResponse(structuredClone(target));
      }

      return jsonResponse({ detail: `Unhandled ${method} ${url}` }, 404);
    });

    const queryClient = new QueryClient({
      defaultOptions: { queries: { retry: false } },
    });

    const { rerender } = render(
      <QueryClientProvider client={queryClient}>
        <MemoryRouter initialEntries={['/admin']}>
          <App />
        </MemoryRouter>
      </QueryClientProvider>,
    );

    // Wait for both active and inactive billers to appear
    expect(await screen.findByText('ElectroCo')).toBeInTheDocument();
    expect(screen.getByText('OldGas Co')).toBeInTheDocument();
    expect(screen.getByText('Monthly Gas')).toBeInTheDocument();

    // Create a new biller
    fireEvent.change(screen.getByLabelText(/biller code/i), { target: { value: 'solarco' } });
    fireEvent.change(screen.getByLabelText(/biller name/i), { target: { value: 'SolarCo' } });
    fireEvent.click(screen.getByRole('button', { name: /create biller/i }));

    expect(await screen.findByText('SolarCo')).toBeInTheDocument();
    expect(screen.getByText('SOLARCO')).toBeInTheDocument();

    // Rename SolarCo -> SolarPower Co
    const solarCard = screen.getByTestId('admin-biller-3');
    fireEvent.click(within(solarCard).getByRole('button', { name: /rename biller/i }));
    const renameInput = within(solarCard).getByLabelText(/new biller name/i);
    fireEvent.change(renameInput, { target: { value: 'SolarPower Co' } });
    fireEvent.click(within(solarCard).getByRole('button', { name: /save name/i }));

    expect(await within(solarCard).findByText('SolarPower Co')).toBeInTheDocument();

    // Reactivate OldGas Co
    const oldGasCard = screen.getByTestId('admin-biller-2');
    fireEvent.click(within(oldGasCard).getByRole('button', { name: /^activate biller$/i }));

    await waitFor(() => {
      expect(within(oldGasCard).getByRole('button', { name: /^deactivate biller$/i })).toBeInTheDocument();
    });

    // Deactivate ElectroCo and verify confirmation prompt + active catalog update
    const electroCard = screen.getByTestId('admin-biller-1');
    fireEvent.click(within(electroCard).getByRole('button', { name: /^deactivate biller$/i }));
    const billerDialog = screen.getByRole('dialog');
    fireEvent.click(within(billerDialog).getByRole('button', { name: /^cancel$/i }));
    expect(within(electroCard).getByRole('button', { name: /^deactivate biller$/i })).toBeInTheDocument();

    fireEvent.click(within(electroCard).getByRole('button', { name: /^deactivate biller$/i }));
    fireEvent.click(within(screen.getByRole('dialog')).getByRole('button', { name: /^deactivate biller$/i }));
    await waitFor(() => {
      expect(within(electroCard).getByRole('button', { name: /^activate biller$/i })).toBeInTheDocument();
    });

    // Verify active catalog immediately reflects changes when rendering Bill Inquiry
    rerender(
      <QueryClientProvider client={queryClient}>
        <MemoryRouter>
          <AuthProvider>
            <BillerCatalogInquirySection />
          </AuthProvider>
        </MemoryRouter>
      </QueryClientProvider>,
    );

    expect(await screen.findByText(/no active billers are currently available/i)).toBeInTheDocument();
    expect(fetchMock).toHaveBeenCalled();
  });

  it('allows adding, editing, and toggling Biller Services with Required Input Field schema builder and reflects in Bill Inquiry', async () => {
    const store = makeInitialBillers();
    let nextServiceId = 30;

    vi.spyOn(globalThis, 'fetch').mockImplementation(async (input, init) => {
      const url = typeof input === 'string' ? input : input.toString();
      const method = init?.method ?? 'GET';

      if (url.endsWith('/accounts/me')) {
        return jsonResponse(ADMIN_ACCOUNT);
      }
      if (url.endsWith('/admin/billers') && method === 'GET') {
        return jsonResponse(structuredClone(store));
      }
      if (url.endsWith('/billers') && method === 'GET') {
        return jsonResponse(
          structuredClone(
            store
              .filter((b) => b.isActive)
              .map((b) => ({
                ...b,
                services: b.services.filter((s) => s.isActive),
              })),
          ),
        );
      }
      if (url.match(/\/admin\/billers\/\d+\/services$/) && method === 'POST') {
        const parts = url.split('/');
        const billerId = Number(parts[parts.length - 2]);
        const biller = store.find((b) => b.id === billerId)!;
        const body = JSON.parse(String(init?.body)) as {
          code: string;
          name: string;
          feeCategory: string;
          integrationMode: string;
          minAmount: number;
          maxAmount: number;
          requiredInputFields: Array<{
            fieldName: string;
            displayName: string;
            dataType: string;
            isRequired: boolean;
          }>;
          isActive?: boolean;
        };
        const created = {
          serviceId: nextServiceId++,
          billerId: biller.id,
          billerCode: biller.code,
          billerName: biller.name,
          billerIsActive: biller.isActive,
          code: body.code.trim().toUpperCase(),
          name: body.name.trim(),
          feeCategory: body.feeCategory,
          integrationMode: body.integrationMode,
          minAmount: body.minAmount,
          maxAmount: body.maxAmount,
          isActive: body.isActive ?? true,
          requiredInputFields: body.requiredInputFields,
        };
        biller.services.push(created);
        return jsonResponse(structuredClone(created), 201);
      }
      if (url.match(/\/admin\/services\/\d+$/) && method === 'PUT') {
        const serviceId = Number(url.split('/').pop());
        const body = JSON.parse(String(init?.body)) as {
          name: string;
          feeCategory: string;
          integrationMode: string;
          minAmount: number;
          maxAmount: number;
          requiredInputFields: Array<{
            fieldName: string;
            displayName: string;
            dataType: string;
            isRequired: boolean;
          }>;
        };
        for (const b of store) {
          const svc = b.services.find((s) => s.serviceId === serviceId);
          if (svc) {
            svc.name = body.name.trim();
            svc.feeCategory = body.feeCategory;
            svc.integrationMode = body.integrationMode;
            svc.minAmount = body.minAmount;
            svc.maxAmount = body.maxAmount;
            svc.requiredInputFields = body.requiredInputFields;
            return jsonResponse(structuredClone(svc));
          }
        }
      }
      if (url.match(/\/admin\/services\/\d+\/status$/) && method === 'PATCH') {
        const parts = url.split('/');
        const serviceId = Number(parts[parts.length - 2]);
        const body = JSON.parse(String(init?.body)) as { isActive: boolean };
        for (const b of store) {
          const svc = b.services.find((s) => s.serviceId === serviceId);
          if (svc) {
            svc.isActive = body.isActive;
            return jsonResponse(structuredClone(svc));
          }
        }
      }

      return jsonResponse({ detail: `Unhandled ${method} ${url}` }, 404);
    });

    const queryClient = new QueryClient({
      defaultOptions: { queries: { retry: false } },
    });

    const { rerender } = render(
      <QueryClientProvider client={queryClient}>
        <MemoryRouter initialEntries={['/admin']}>
          <App />
        </MemoryRouter>
      </QueryClientProvider>,
    );

    const electroCard = await screen.findByTestId('admin-biller-1');

    // Add a new Biller Service to ElectroCo with a Required Input Field
    fireEvent.click(within(electroCard).getByRole('button', { name: /add biller service/i }));
    const serviceForm = within(electroCard).getByTestId('service-editor-form');

    fireEvent.change(within(serviceForm).getByLabelText(/biller service code/i), {
      target: { value: 'elec_prepaid' },
    });
    fireEvent.change(within(serviceForm).getByLabelText(/biller service name/i), {
      target: { value: 'Prepaid Card' },
    });
    fireEvent.change(within(serviceForm).getByLabelText(/fee category/i), {
      target: { value: 'Electricity' },
    });
    fireEvent.change(within(serviceForm).getByLabelText(/integration mode/i), {
      target: { value: 'LiveAsync' },
    });
    fireEvent.change(within(serviceForm).getByLabelText(/min amount/i), {
      target: { value: '' },
    });
    fireEvent.click(within(serviceForm).getByRole('button', { name: /save biller service/i }));
    expect(within(serviceForm).getByRole('alert')).toHaveTextContent(/min and max amounts are required/i);

    fireEvent.change(within(serviceForm).getByLabelText(/min amount/i), {
      target: { value: '25' },
    });
    fireEvent.change(within(serviceForm).getByLabelText(/max amount/i), {
      target: { value: '3000' },
    });

    // Add two Required Input Fields and remove the second one
    fireEvent.click(within(serviceForm).getByRole('button', { name: /add input field/i }));
    fireEvent.click(within(serviceForm).getByRole('button', { name: /add input field/i }));
    const removeButtons = within(serviceForm).getAllByRole('button', { name: /remove/i });
    expect(removeButtons).toHaveLength(2);
    fireEvent.click(removeButtons[1]);
    expect(within(serviceForm).getAllByRole('button', { name: /remove/i })).toHaveLength(1);

    fireEvent.change(within(serviceForm).getByLabelText(/field key/i), {
      target: { value: 'CardSerial' },
    });
    fireEvent.change(within(serviceForm).getByLabelText(/display label/i), {
      target: { value: 'Card Serial' },
    });
    fireEvent.change(within(serviceForm).getByLabelText(/data type/i), {
      target: { value: 'number' },
    });

    fireEvent.click(within(serviceForm).getByRole('button', { name: /save biller service/i }));

    expect(await within(electroCard).findByText('Prepaid Card')).toBeInTheDocument();
    expect(within(electroCard).getByText('ELEC_PREPAID')).toBeInTheDocument();

    // Edit the newly created service
    const newSvcRow = within(electroCard).getByTestId('admin-service-30');
    fireEvent.click(within(newSvcRow).getByRole('button', { name: /edit biller service/i }));
    const editForm = within(electroCard).getByTestId('service-editor-form');
    fireEvent.change(within(editForm).getByLabelText(/biller service name/i), {
      target: { value: 'Prepaid Card V2' },
    });
    fireEvent.click(within(editForm).getByRole('button', { name: /save biller service/i }));

    expect(await within(electroCard).findByText('Prepaid Card V2')).toBeInTheDocument();

    // Deactivate the original Electricity Bill service (10) after confirmation
    const oldSvcRow = within(electroCard).getByTestId('admin-service-10');
    fireEvent.click(within(oldSvcRow).getByRole('button', { name: /deactivate biller service/i }));
    fireEvent.click(within(screen.getByRole('dialog')).getByRole('button', { name: /deactivate biller service/i }));
    await waitFor(() => {
      expect(within(oldSvcRow).getByRole('button', { name: /activate biller service/i })).toBeInTheDocument();
    });

    // Verify Bill Inquiry immediately reflects Prepaid Card V2 and its Card Serial input field
    rerender(
      <QueryClientProvider client={queryClient}>
        <MemoryRouter>
          <AuthProvider>
            <BillerCatalogInquirySection />
          </AuthProvider>
        </MemoryRouter>
      </QueryClientProvider>,
    );

    expect(await screen.findByRole('option', { name: /prepaid card v2/i })).toBeInTheDocument();
    expect(screen.queryByRole('option', { name: /electricity bill/i })).not.toBeInTheDocument();
    expect(await screen.findByLabelText(/card serial/i)).toBeInTheDocument();
  });
});
