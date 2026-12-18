import { useState, type FormEvent } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  addAdminBillerService,
  billerCatalogKeys,
  createAdminBiller,
  fetchAdminBillers,
  setAdminBillerServiceStatus,
  setAdminBillerStatus,
  updateAdminBiller,
  updateAdminBillerService,
  type BillerServiceDetails,
  type BillerSummary,
} from '../api/billers';
import { AdminServiceEditorForm, type ServiceEditorSubmitValues } from './AdminServiceEditorForm';
import { ConfirmDialog } from './ui/ConfirmDialog';
import { formatError } from '../utils/format';
import { getActiveStatusBadgeClasses } from '../utils/statusStyles';

/**
 * Admin Role Workspace section for managing Billers, Biller Services,
 * and Required Input Field schemas.
 */
export function AdminBillerCatalogSection() {
  const queryClient = useQueryClient();

  const [newBillerCode, setNewBillerCode] = useState('');
  const [newBillerName, setNewBillerName] = useState('');
  const [newBillerActive, setNewBillerActive] = useState(true);
  const [billerFormError, setBillerFormError] = useState<string | null>(null);

  const [renamingBillerId, setRenamingBillerId] = useState<number | null>(null);
  const [renameValue, setRenameValue] = useState('');
  const [actionError, setActionError] = useState<string | null>(null);

  const [serviceEditorState, setServiceEditorState] = useState<
    | { mode: 'add'; billerId: number }
    | { mode: 'edit'; billerId: number; service: BillerServiceDetails }
    | null
  >(null);
  const [serviceFormError, setServiceFormError] = useState<string | null>(null);
  const [pendingConfirm, setPendingConfirm] = useState<
    | { kind: 'biller'; biller: BillerSummary }
    | { kind: 'service'; service: BillerServiceDetails }
    | null
  >(null);

  const billersQuery = useQuery({
    queryKey: billerCatalogKeys.adminBillers,
    queryFn: ({ signal }) => fetchAdminBillers(signal),
  });

  const billers: BillerSummary[] = Array.isArray(billersQuery.data) ? billersQuery.data : [];

  const invalidateCatalog = async () => {
    await Promise.all([
      queryClient.invalidateQueries({ queryKey: billerCatalogKeys.adminBillers }),
      queryClient.invalidateQueries({ queryKey: billerCatalogKeys.activeBillers }),
    ]);
  };

  const createBillerMutation = useMutation({
    mutationFn: createAdminBiller,
    onSuccess: async () => {
      setNewBillerCode('');
      setNewBillerName('');
      setNewBillerActive(true);
      setBillerFormError(null);
      await invalidateCatalog();
    },
    onError: (err) => setBillerFormError(formatError(err)),
  });

  const renameBillerMutation = useMutation({
    mutationFn: ({ billerId, name }: { billerId: number; name: string }) =>
      updateAdminBiller(billerId, { name }),
    onSuccess: async () => {
      setRenamingBillerId(null);
      setRenameValue('');
      setActionError(null);
      await invalidateCatalog();
    },
    onError: (err) => setActionError(formatError(err)),
  });

  const toggleBillerStatusMutation = useMutation({
    mutationFn: ({ billerId, isActive }: { billerId: number; isActive: boolean }) =>
      setAdminBillerStatus(billerId, isActive),
    onSuccess: async () => {
      setActionError(null);
      await invalidateCatalog();
    },
    onError: (err) => setActionError(formatError(err)),
  });

  const addServiceMutation = useMutation({
    mutationFn: ({ billerId, values }: { billerId: number; values: ServiceEditorSubmitValues }) =>
      addAdminBillerService(billerId, {
        code: values.code,
        name: values.name,
        feeCategory: values.feeCategory,
        integrationMode: values.integrationMode,
        minAmount: values.minAmount,
        maxAmount: values.maxAmount,
        requiredInputFields: values.requiredInputFields,
        isActive: values.isActive,
      }),
    onSuccess: async () => {
      setServiceEditorState(null);
      setServiceFormError(null);
      await invalidateCatalog();
    },
    onError: (err) => setServiceFormError(formatError(err)),
  });

  const updateServiceMutation = useMutation({
    mutationFn: ({ serviceId, values }: { serviceId: number; values: ServiceEditorSubmitValues }) =>
      updateAdminBillerService(serviceId, {
        name: values.name,
        feeCategory: values.feeCategory,
        integrationMode: values.integrationMode,
        minAmount: values.minAmount,
        maxAmount: values.maxAmount,
        requiredInputFields: values.requiredInputFields,
      }),
    onSuccess: async () => {
      setServiceEditorState(null);
      setServiceFormError(null);
      await invalidateCatalog();
    },
    onError: (err) => setServiceFormError(formatError(err)),
  });

  const toggleServiceStatusMutation = useMutation({
    mutationFn: ({ serviceId, isActive }: { serviceId: number; isActive: boolean }) =>
      setAdminBillerServiceStatus(serviceId, isActive),
    onSuccess: async () => {
      setActionError(null);
      await invalidateCatalog();
    },
    onError: (err) => setActionError(formatError(err)),
  });

  const handleCreateBiller = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    const code = newBillerCode.trim();
    const name = newBillerName.trim();
    if (!code || !name) {
      setBillerFormError('Biller code and biller name are required.');
      return;
    }
    setBillerFormError(null);
    createBillerMutation.mutate({ code, name, isActive: newBillerActive });
  };

  const startRename = (biller: BillerSummary) => {
    setRenamingBillerId(biller.id);
    setRenameValue(biller.name);
    setActionError(null);
  };

  const submitRename = (billerId: number) => {
    const trimmed = renameValue.trim();
    if (!trimmed) {
      setActionError('Biller name is required.');
      return;
    }
    renameBillerMutation.mutate({ billerId, name: trimmed });
  };

  return (
    <section
      aria-labelledby="admin-catalog-heading"
      className="space-y-6 rounded-xl border border-slate-200 bg-white p-6 shadow-sm"
    >
      <div>
        <h2 id="admin-catalog-heading" className="text-lg font-semibold text-slate-900">
          Biller &amp; Biller Service Catalog
        </h2>
        <p className="mt-1 text-sm text-slate-600">
          Create, edit, and activate or deactivate Billers and their Biller Services. Inactive items
          remain visible here for inspection and reactivation.
        </p>
      </div>

      {/* Create Biller form */}
      <form
        onSubmit={handleCreateBiller}
        className="rounded-lg border border-slate-200 bg-slate-50 p-4"
      >
        <h3 className="text-sm font-semibold text-slate-900">Add Biller</h3>
        <div className="mt-3 grid gap-3 sm:grid-cols-3">
          <div>
            <label htmlFor="create-biller-code" className="block text-xs font-medium text-slate-700">
              Biller Code
            </label>
            <input
              id="create-biller-code"
              type="text"
              value={newBillerCode}
              onChange={(e) => setNewBillerCode(e.target.value)}
              placeholder="e.g. SOLARCO"
              className="mt-1 w-full rounded-md border border-slate-300 bg-white px-3 py-1.5 text-sm text-slate-900 focus:border-indigo-500 focus:outline-none focus-visible:ring-2 focus-visible:ring-indigo-500 focus-visible:ring-offset-1"
            />
          </div>
          <div>
            <label htmlFor="create-biller-name" className="block text-xs font-medium text-slate-700">
              Biller Name
            </label>
            <input
              id="create-biller-name"
              type="text"
              value={newBillerName}
              onChange={(e) => setNewBillerName(e.target.value)}
              placeholder="e.g. SolarCo"
              className="mt-1 w-full rounded-md border border-slate-300 bg-white px-3 py-1.5 text-sm text-slate-900 focus:border-indigo-500 focus:outline-none focus-visible:ring-2 focus-visible:ring-indigo-500 focus-visible:ring-offset-1"
            />
          </div>
          <div className="flex items-end justify-between gap-3">
            <label className="inline-flex items-center gap-2 text-xs font-medium text-slate-700">
              <input
                type="checkbox"
                checked={newBillerActive}
                onChange={(e) => setNewBillerActive(e.target.checked)}
                className="h-4 w-4 rounded border-slate-300 text-indigo-600"
              />
              Active
            </label>
            <button
              type="submit"
              disabled={createBillerMutation.isPending}
              className="rounded-md bg-indigo-600 px-4 py-1.5 text-sm font-medium text-white hover:bg-indigo-700 disabled:opacity-50"
            >
              {createBillerMutation.isPending ? 'Creating...' : 'Create Biller'}
            </button>
          </div>
        </div>
        {billerFormError && (
          <p role="alert" className="mt-2 text-xs font-medium text-rose-600">
            {billerFormError}
          </p>
        )}
      </form>

      {actionError && (
        <p role="alert" className="rounded-md bg-rose-50 px-3 py-2 text-xs font-medium text-rose-700">
          {actionError}
        </p>
      )}

      {billersQuery.isLoading && (
        <p className="text-sm text-slate-500">Loading biller catalog...</p>
      )}

      {billersQuery.isError && (
        <p role="alert" className="text-sm text-rose-600">
          {formatError(billersQuery.error)}
        </p>
      )}

      {!billersQuery.isLoading && billers.length === 0 && (
        <p className="text-sm text-slate-500">No billers configured yet.</p>
      )}

      <div className="space-y-4">
        {billers.map((biller) => (
          <div
            key={biller.id}
            data-testid={`admin-biller-${biller.id}`}
            className="rounded-lg border border-slate-200 p-4"
          >
            <div className="flex flex-wrap items-center justify-between gap-3">
              <div className="flex flex-wrap items-center gap-2">
                <h3 className="text-base font-semibold text-slate-900">{biller.name}</h3>
                <span className="rounded bg-slate-100 px-2 py-0.5 font-mono text-xs text-slate-700">
                  {biller.code}
                </span>
                <span
                  className={`rounded-full border px-2.5 py-0.5 text-xs font-semibold ${getActiveStatusBadgeClasses(biller.isActive)}`}
                >
                  {biller.isActive ? 'Active' : 'Inactive'}
                </span>
              </div>

              <div className="flex flex-wrap items-center gap-2">
                <button
                  type="button"
                  onClick={() => {
                    setServiceFormError(null);
                    setServiceEditorState({ mode: 'add', billerId: biller.id });
                  }}
                  className="rounded-md border border-indigo-200 bg-indigo-50 px-3 py-1 text-xs font-medium text-indigo-700 hover:bg-indigo-100"
                >
                  Add Biller Service
                </button>
                <button
                  type="button"
                  onClick={() => startRename(biller)}
                  className="rounded-md border border-slate-300 bg-white px-3 py-1 text-xs font-medium text-slate-700 hover:bg-slate-50"
                >
                  Rename Biller
                </button>
                <button
                  type="button"
                  disabled={toggleBillerStatusMutation.isPending}
                  onClick={() => {
                    if (biller.isActive) {
                      setPendingConfirm({ kind: 'biller', biller });
                    } else {
                      toggleBillerStatusMutation.mutate({ billerId: biller.id, isActive: true });
                    }
                  }}
                  className="rounded-md border border-slate-300 bg-white px-3 py-1 text-xs font-medium text-slate-700 hover:bg-slate-50 disabled:opacity-50"
                >
                  {biller.isActive ? 'Deactivate Biller' : 'Activate Biller'}
                </button>
              </div>
            </div>

            {renamingBillerId === biller.id && (
              <div className="mt-3 flex flex-wrap items-center gap-2 rounded-md bg-slate-50 p-3">
                <label className="sr-only" htmlFor={`rename-biller-${biller.id}`}>
                  New biller name
                </label>
                <input
                  id={`rename-biller-${biller.id}`}
                  aria-label="New biller name"
                  type="text"
                  value={renameValue}
                  onChange={(e) => setRenameValue(e.target.value)}
                  className="rounded-md border border-slate-300 bg-white px-3 py-1 text-sm text-slate-900"
                />
                <button
                  type="button"
                  onClick={() => submitRename(biller.id)}
                  disabled={renameBillerMutation.isPending}
                  className="rounded-md bg-indigo-600 px-3 py-1 text-xs font-medium text-white hover:bg-indigo-700"
                >
                  Save Name
                </button>
                <button
                  type="button"
                  onClick={() => setRenamingBillerId(null)}
                  className="rounded-md border border-slate-300 bg-white px-3 py-1 text-xs font-medium text-slate-700"
                >
                  Cancel
                </button>
              </div>
            )}

            <div className="mt-4 space-y-2 border-t border-slate-100 pt-3">
              {biller.services.length === 0 ? (
                <p className="text-xs text-slate-500">No Biller Services configured.</p>
              ) : (
                biller.services.map((service) => (
                  <div
                    key={service.serviceId}
                    data-testid={`admin-service-${service.serviceId}`}
                    className="flex flex-wrap items-center justify-between gap-2 rounded-md border border-slate-100 bg-slate-50 px-3 py-2"
                  >
                    <div>
                      <div className="flex flex-wrap items-center gap-2">
                        <span className="text-sm font-medium text-slate-900">{service.name}</span>
                        <span className="font-mono text-xs text-slate-600">{service.code}</span>
                        <span
                          className={`rounded-full border px-2 py-0.5 text-xs font-medium ${getActiveStatusBadgeClasses(service.isActive)}`}
                        >
                          {service.isActive ? 'Active' : 'Inactive'}
                        </span>
                      </div>
                      <p className="mt-0.5 text-xs text-slate-600">
                        {service.feeCategory} · {service.integrationMode} · EGP {service.minAmount}–
                        {service.maxAmount} · {service.requiredInputFields.length} required input
                        field(s)
                      </p>
                    </div>
                    <div className="flex flex-wrap items-center gap-2">
                      <button
                        type="button"
                        onClick={() => {
                          setServiceFormError(null);
                          setServiceEditorState({ mode: 'edit', billerId: biller.id, service });
                        }}
                        className="rounded-md border border-slate-300 bg-white px-2.5 py-1 text-xs font-medium text-slate-700 hover:bg-slate-50"
                      >
                        Edit Biller Service
                      </button>
                      <button
                        type="button"
                        disabled={toggleServiceStatusMutation.isPending}
                        onClick={() => {
                          if (service.isActive) {
                            setPendingConfirm({ kind: 'service', service });
                          } else {
                            toggleServiceStatusMutation.mutate({
                              serviceId: service.serviceId,
                              isActive: true,
                            });
                          }
                        }}
                        className="rounded-md border border-slate-300 bg-white px-2.5 py-1 text-xs font-medium text-slate-700 hover:bg-slate-50 disabled:opacity-50"
                      >
                        {service.isActive ? 'Deactivate Biller Service' : 'Activate Biller Service'}
                      </button>
                    </div>
                  </div>
                ))
              )}

              {serviceEditorState?.billerId === biller.id && (
                <AdminServiceEditorForm
                  key={
                    serviceEditorState.mode === 'add'
                      ? `add-${biller.id}`
                      : `edit-${serviceEditorState.service.serviceId}`
                  }
                  mode={serviceEditorState.mode}
                  initialService={
                    serviceEditorState.mode === 'edit' ? serviceEditorState.service : undefined
                  }
                  isPending={addServiceMutation.isPending || updateServiceMutation.isPending}
                  serverError={serviceFormError}
                  onCancel={() => {
                    setServiceEditorState(null);
                    setServiceFormError(null);
                  }}
                  onSubmit={(values) => {
                    if (serviceEditorState.mode === 'add') {
                      addServiceMutation.mutate({ billerId: biller.id, values });
                    } else {
                      updateServiceMutation.mutate({
                        serviceId: serviceEditorState.service.serviceId,
                        values,
                      });
                    }
                  }}
                />
              )}
            </div>
          </div>
        ))}
      </div>

      <ConfirmDialog
        open={pendingConfirm !== null}
        title={
          pendingConfirm?.kind === 'biller' ? 'Deactivate Biller' : 'Deactivate Biller Service'
        }
        description={
          pendingConfirm?.kind === 'biller'
            ? `Deactivate "${pendingConfirm.biller.name}"? Customers and agents will no longer see it in active catalogs.`
            : pendingConfirm?.kind === 'service'
              ? `Deactivate "${pendingConfirm.service.name}"? Customers and agents will no longer be able to inquire or pay this service.`
              : ''
        }
        confirmLabel={
          pendingConfirm?.kind === 'biller' ? 'Deactivate Biller' : 'Deactivate Biller Service'
        }
        isPending={toggleBillerStatusMutation.isPending || toggleServiceStatusMutation.isPending}
        onCancel={() => setPendingConfirm(null)}
        onConfirm={() => {
          if (!pendingConfirm) return;
          if (pendingConfirm.kind === 'biller') {
            toggleBillerStatusMutation.mutate({
              billerId: pendingConfirm.biller.id,
              isActive: false,
            });
          } else {
            toggleServiceStatusMutation.mutate({
              serviceId: pendingConfirm.service.serviceId,
              isActive: false,
            });
          }
          setPendingConfirm(null);
        }}
      />
    </section>
  );
}
