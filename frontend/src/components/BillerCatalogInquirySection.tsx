import { useEffect, useMemo, useRef, useState, type FormEvent } from 'react';
import { useMutation, useQuery } from '@tanstack/react-query';
import {
  billerCatalogKeys,
  fetchActiveBillers,
  submitBillInquiry,
  type BillInquiryResult,
  type BillerServiceDetails,
  type BillerSummary,
  type CustomerInputMap,
  type RequiredInputField,
} from '../api/billers';

function resolveInputType(dataType: string): 'text' | 'number' | 'tel' | 'email' | 'date' {
  switch (dataType.trim().toLowerCase()) {
    case 'number':
    case 'integer':
    case 'int':
    case 'decimal':
      return 'number';
    case 'phone':
    case 'tel':
    case 'mobile':
      return 'tel';
    case 'email':
      return 'email';
    case 'date':
      return 'date';
    default:
      return 'text';
  }
}

function validateCustomerInputs(
  fields: RequiredInputField[],
  values: CustomerInputMap,
): Record<string, string> {
  const errors: Record<string, string> = {};

  for (const field of fields) {
    const raw = (values[field.fieldName] ?? '').trim();
    if (field.isRequired && !raw) {
      errors[field.fieldName] = `${field.displayName} is required.`;
      continue;
    }

    if (!raw) {
      continue;
    }

    const normalizedType = field.dataType.trim().toLowerCase();
    const inputType = resolveInputType(field.dataType);
    if (inputType === 'number') {
      const parsed = Number(raw);
      const isIntegerType = normalizedType === 'int' || normalizedType === 'integer';
      if (!Number.isFinite(parsed) || (isIntegerType && !Number.isInteger(parsed))) {
        errors[field.fieldName] = isIntegerType
          ? `${field.displayName} must be a whole number.`
          : `${field.displayName} must be a valid number.`;
      }
    } else if (inputType === 'tel' && !/^[+\d][\d\s-]{5,}$/.test(raw)) {
      errors[field.fieldName] = `${field.displayName} must be a valid phone number.`;
    } else if (inputType === 'email' && !/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(raw)) {
      errors[field.fieldName] = `${field.displayName} must be a valid email address.`;
    }
  }

  return errors;
}

function formatEgp(amount: number): string {
  return `EGP ${amount.toFixed(2)}`;
}

/** Biller Catalog browser, dynamic Customer Input form, and live Bill Inquiry panel. */
export function BillerCatalogInquirySection() {
  const [selectedBillerCode, setSelectedBillerCode] = useState<string>('');
  const [selectedServiceId, setSelectedServiceId] = useState<number | null>(null);
  const [customerInput, setCustomerInput] = useState<CustomerInputMap>({});
  const [fieldErrors, setFieldErrors] = useState<Record<string, string>>({});
  const [inquiryError, setInquiryError] = useState<string | null>(null);
  const [inquiryResult, setInquiryResult] = useState<BillInquiryResult | null>(null);

  const billersQuery = useQuery({
    queryKey: billerCatalogKeys.activeBillers,
    queryFn: ({ signal }) => fetchActiveBillers(signal),
  });

  const activeBillers: BillerSummary[] = useMemo(() => {
    return (billersQuery.data ?? [])
      .filter((biller) => biller.isActive)
      .map((biller) => ({
        ...biller,
        services: biller.services.filter((service) => service.isActive),
      }))
      .filter((biller) => biller.services.length > 0);
  }, [billersQuery.data]);

  const effectiveBiller = useMemo(() => {
    if (activeBillers.length === 0) return null;
    return activeBillers.find((b) => b.code === selectedBillerCode) ?? activeBillers[0];
  }, [activeBillers, selectedBillerCode]);

  const activeServices: BillerServiceDetails[] = useMemo(
    () => effectiveBiller?.services ?? [],
    [effectiveBiller],
  );

  const effectiveService = useMemo(() => {
    if (activeServices.length === 0) return null;
    return activeServices.find((s) => s.serviceId === selectedServiceId) ?? activeServices[0];
  }, [activeServices, selectedServiceId]);

  const effectiveServiceIdRef = useRef<number | null>(null);
  useEffect(() => {
    effectiveServiceIdRef.current = effectiveService?.serviceId ?? null;
  }, [effectiveService]);

  const inquiryMutation = useMutation({
    mutationFn: submitBillInquiry,
    onSuccess: (result, variables) => {
      if (variables.billerServiceId !== effectiveServiceIdRef.current) return;
      setInquiryResult(result);
      setInquiryError(null);
    },
    onError: (error, variables) => {
      if (variables.billerServiceId !== effectiveServiceIdRef.current) return;
      setInquiryResult(null);
      setInquiryError(error instanceof Error ? error.message : 'Unable to complete Bill Inquiry.');
    },
  });

  function resetFormState() {
    setCustomerInput({});
    setFieldErrors({});
    setInquiryError(null);
    setInquiryResult(null);
    inquiryMutation.reset();
  }

  function handleBillerChange(billerCode: string) {
    setSelectedBillerCode(billerCode);
    const nextBiller = activeBillers.find((b) => b.code === billerCode);
    setSelectedServiceId(nextBiller?.services[0]?.serviceId ?? null);
    resetFormState();
  }

  function handleServiceChange(serviceId: number) {
    setSelectedServiceId(serviceId);
    resetFormState();
  }

  function handleFieldChange(fieldName: string, value: string) {
    setCustomerInput((prev) => ({ ...prev, [fieldName]: value }));
    if (fieldErrors[fieldName]) {
      setFieldErrors((prev) => {
        const next = { ...prev };
        delete next[fieldName];
        return next;
      });
    }
  }

  function handleInquirySubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (!effectiveService) return;

    setInquiryError(null);
    setInquiryResult(null);

    const errors = validateCustomerInputs(effectiveService.requiredInputFields, customerInput);
    if (Object.keys(errors).length > 0) {
      setFieldErrors(errors);
      return;
    }

    const sanitizedInput: CustomerInputMap = {};
    for (const field of effectiveService.requiredInputFields) {
      const value = (customerInput[field.fieldName] ?? '').trim();
      if (value) {
        sanitizedInput[field.fieldName] = value;
      }
    }

    inquiryMutation.mutate({
      billerServiceId: effectiveService.serviceId,
      customerInput: sanitizedInput,
    });
  }

  return (
    <section
      aria-labelledby="biller-catalog-heading"
      className="rounded-xl border border-slate-200 bg-white p-6 shadow-sm"
    >
      <div>
        <h2 id="biller-catalog-heading" className="text-lg font-semibold text-slate-900">
          Biller Catalog &amp; Bill Inquiry
        </h2>
        <p className="mt-1 text-sm text-slate-600">
          Select an active Biller and Biller Service, enter the required Customer Input, and run a live Bill Inquiry.
        </p>
      </div>

      {billersQuery.isLoading && (
        <p className="mt-4 text-sm text-slate-500">Loading active Billers...</p>
      )}

      {billersQuery.isError && (
        <div
          role="alert"
          className="mt-4 rounded-lg border border-rose-200 bg-rose-50 px-3 py-2 text-sm font-medium text-rose-800"
        >
          {billersQuery.error instanceof Error
            ? billersQuery.error.message
            : 'Unable to load Biller Catalog.'}
        </div>
      )}

      {!billersQuery.isLoading && !billersQuery.isError && activeBillers.length === 0 && (
        <p className="mt-4 text-sm text-slate-500">No active Billers are currently available.</p>
      )}

      {effectiveBiller && effectiveService && (
        <form onSubmit={handleInquirySubmit} noValidate className="mt-5 space-y-5">
          <div className="grid gap-4 sm:grid-cols-2">
            <div>
              <label htmlFor="biller-select" className="block text-sm font-medium text-slate-700">
                Biller
              </label>
              <select
                id="biller-select"
                value={effectiveBiller.code}
                onChange={(e) => handleBillerChange(e.target.value)}
                className="mt-1 block w-full rounded-lg border border-slate-300 bg-white px-3 py-2 text-sm text-slate-900 shadow-sm focus:border-slate-500 focus:outline-none"
              >
                {activeBillers.map((biller) => (
                  <option key={biller.id} value={biller.code}>
                    {biller.name} ({biller.code})
                  </option>
                ))}
              </select>
            </div>

            <div>
              <label htmlFor="biller-service-select" className="block text-sm font-medium text-slate-700">
                Biller Service
              </label>
              <select
                id="biller-service-select"
                value={String(effectiveService.serviceId)}
                onChange={(e) => handleServiceChange(Number(e.target.value))}
                className="mt-1 block w-full rounded-lg border border-slate-300 bg-white px-3 py-2 text-sm text-slate-900 shadow-sm focus:border-slate-500 focus:outline-none"
              >
                {activeServices.map((service) => (
                  <option key={service.serviceId} value={String(service.serviceId)}>
                    {service.name} ({service.integrationMode})
                  </option>
                ))}
              </select>
            </div>
          </div>

          <div className="rounded-lg border border-slate-200 bg-slate-50 p-4">
            <div className="flex flex-wrap items-center justify-between gap-2">
              <h3 className="text-sm font-semibold text-slate-800">Customer Input</h3>
              <span className="text-xs text-slate-500">
                Amount range: {formatEgp(effectiveService.minAmount)} – {formatEgp(effectiveService.maxAmount)}
              </span>
            </div>

            {effectiveService.requiredInputFields.length === 0 ? (
              <p className="mt-2 text-sm text-slate-600">
                No Customer Input fields required for this Biller Service.
              </p>
            ) : (
              <div className="mt-3 grid gap-4 sm:grid-cols-2">
                {effectiveService.requiredInputFields.map((field) => {
                  const inputId = `customer-input-${effectiveService.serviceId}-${field.fieldName}`;
                  const errorId = `${inputId}-error`;
                  const errorMessage = fieldErrors[field.fieldName];
                  const inputType = resolveInputType(field.dataType);

                  return (
                    <div key={field.fieldName}>
                      <label htmlFor={inputId} className="block text-sm font-medium text-slate-700">
                        {field.displayName}
                        {field.isRequired && (
                          <span className="ml-1 text-rose-600" aria-hidden="true">
                            *
                          </span>
                        )}
                      </label>
                      <input
                        id={inputId}
                        name={field.fieldName}
                        type={inputType}
                        required={field.isRequired}
                        value={customerInput[field.fieldName] ?? ''}
                        onChange={(e) => handleFieldChange(field.fieldName, e.target.value)}
                        aria-invalid={Boolean(errorMessage)}
                        aria-describedby={errorMessage ? errorId : undefined}
                        className="mt-1 block w-full rounded-lg border border-slate-300 bg-white px-3 py-2 text-sm text-slate-900 shadow-sm focus:border-slate-500 focus:outline-none"
                      />
                      {errorMessage && (
                        <p id={errorId} role="alert" className="mt-1 text-xs font-medium text-rose-700">
                          {errorMessage}
                        </p>
                      )}
                    </div>
                  );
                })}
              </div>
            )}
          </div>

          <div className="flex items-center gap-3">
            <button
              type="submit"
              disabled={inquiryMutation.isPending}
              className="rounded-lg bg-slate-900 px-4 py-2 text-sm font-medium text-white shadow-sm hover:bg-slate-800 disabled:cursor-not-allowed disabled:opacity-60"
            >
              {inquiryMutation.isPending ? 'Running Bill Inquiry...' : 'Run Bill Inquiry'}
            </button>
          </div>

          {inquiryError && (
            <div
              role="alert"
              className="rounded-lg border border-rose-200 bg-rose-50 px-3 py-2 text-sm font-medium text-rose-800"
            >
              {inquiryError}
            </div>
          )}

          {inquiryResult && (
            <div
              aria-label="Bill Inquiry Result"
              className="rounded-lg border border-emerald-200 bg-emerald-50 p-4"
            >
              <h3 className="text-sm font-semibold text-emerald-900">Bill Inquiry Summary</h3>
              <dl className="mt-3 grid gap-3 sm:grid-cols-2 lg:grid-cols-4">
                <div>
                  <dt className="text-xs font-medium text-emerald-700">Bill Amount Due</dt>
                  <dd className="mt-0.5 text-base font-semibold text-emerald-950">
                    {formatEgp(inquiryResult.billAmount)}
                  </dd>
                </div>
                <div>
                  <dt className="text-xs font-medium text-emerald-700">Service Fee</dt>
                  <dd className="mt-0.5 text-base font-semibold text-emerald-950">
                    {formatEgp(inquiryResult.feeAmount)}
                  </dd>
                </div>
                <div>
                  <dt className="text-xs font-medium text-emerald-700">Total Amount</dt>
                  <dd className="mt-0.5 text-base font-semibold text-emerald-950">
                    {formatEgp(inquiryResult.totalAmount)}
                  </dd>
                </div>
                <div>
                  <dt className="text-xs font-medium text-emerald-700">External Reference</dt>
                  <dd className="mt-0.5 font-mono text-sm font-medium text-emerald-950">
                    {inquiryResult.externalReference ?? 'N/A'}
                  </dd>
                </div>
              </dl>
            </div>
          )}
        </form>
      )}
    </section>
  );
}
