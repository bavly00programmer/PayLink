import { useCallback, useEffect, useMemo, useRef, useState, type FormEvent } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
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
import { ApiError } from '../api/client';
import {
  FEE_SERVICE_CATEGORIES,
  fetchFeeQuote,
  type FeeServiceCategory,
} from '../api/fees';
import { formatEgp } from '../utils/format';
import {
  fetchPaymentByReference,
  initiatePayment,
  isPendingPaymentStatus,
  paymentKeys,
  type PaymentResponse,
} from '../api/payments';
import { agentKeys, type AgentCustomerLookupResult } from '../api/agents';
import { walletKeys } from '../api/wallet';
import { useAuth } from '../auth/useAuth';
import { formatMoney } from '../utils/format';
import { PaymentReceiptCard } from './PaymentReceiptCard';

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

function generateIdempotencyKey(): string {
  if (typeof crypto !== 'undefined' && typeof crypto.randomUUID === 'function') {
    return crypto.randomUUID();
  }
  return 'xxxxxxxx-xxxx-4xxx-yxxx-xxxxxxxxxxxx'.replace(/[xy]/g, (c) => {
    const r = (Math.random() * 16) | 0;
    const v = c === 'x' ? r : (r & 0x3) | 0x8;
    return v.toString(16);
  });
}

interface BillerCatalogInquirySectionProps {
  selectedCustomer?: AgentCustomerLookupResult | null;
  onCustomerBalanceRefresh?: () => void;
}

/** Biller Catalog browser, dynamic Customer Input form, live Bill Inquiry, and idempotent payment panel. */
export function BillerCatalogInquirySection({
  selectedCustomer = null,
  onCustomerBalanceRefresh,
}: BillerCatalogInquirySectionProps = {}) {
  const { account } = useAuth();
  const queryClient = useQueryClient();
  const isAgent = account?.accountType === 'Agent';

  const [selectedBillerCode, setSelectedBillerCode] = useState<string>('');
  const [selectedServiceId, setSelectedServiceId] = useState<number | null>(null);
  const [customerInput, setCustomerInput] = useState<CustomerInputMap>({});
  const [fieldErrors, setFieldErrors] = useState<Record<string, string>>({});
  const [inquiryError, setInquiryError] = useState<string | null>(null);
  const [inquiryResult, setInquiryResult] = useState<BillInquiryResult | null>(null);

  const [directBillAmount, setDirectBillAmount] = useState<string>('');
  const [paymentError, setPaymentError] = useState<{ message: string; retryable: boolean } | null>(
    null,
  );
  const [activePayment, setActivePayment] = useState<PaymentResponse | null>(null);
  const idempotencyKeyRef = useRef<string | null>(null);
  const refreshedPaymentRefs = useRef<Set<string>>(new Set());

  useEffect(() => {
    if (!isAgent) return;
    clearPaymentErrorState();
  }, [isAgent, selectedCustomer?.userId]);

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

  const isBatchService = effectiveService?.integrationMode === 'Batch';

  const effectiveServiceIdRef = useRef<number | null>(null);
  useEffect(() => {
    effectiveServiceIdRef.current = effectiveService?.serviceId ?? null;
  }, [effectiveService]);

  const parsedDirectAmount = directBillAmount.trim() ? Number(directBillAmount) : null;
  const isValidDirectAmount =
    parsedDirectAmount !== null &&
    Number.isFinite(parsedDirectAmount) &&
    parsedDirectAmount > 0 &&
    effectiveService !== null &&
    parsedDirectAmount >= effectiveService.minAmount &&
    parsedDirectAmount <= effectiveService.maxAmount;
  const isSupportedFeeCategory =
    effectiveService !== null &&
    (FEE_SERVICE_CATEGORIES as readonly string[]).includes(effectiveService.feeCategory);
  const canFetchFeeQuote =
    effectiveService !== null &&
    !isBatchService &&
    inquiryResult === null &&
    isValidDirectAmount &&
    isSupportedFeeCategory;

  const feeQuoteQuery = useQuery({
    queryKey: [
      'fees',
      'quote',
      effectiveService?.serviceId ?? 0,
      effectiveService?.feeCategory ?? '',
      parsedDirectAmount ?? 0,
    ] as const,
    queryFn: ({ signal }) =>
      fetchFeeQuote(
        {
          billerServiceId: effectiveService!.serviceId,
          category: effectiveService!.feeCategory as FeeServiceCategory,
          billAmount: parsedDirectAmount!,
        },
        signal,
      ),
    enabled: canFetchFeeQuote,
    retry: false,
  });

  const inquiryMutation = useMutation({
    mutationFn: submitBillInquiry,
    onSuccess: (result, variables) => {
      if (variables.billerServiceId !== effectiveServiceIdRef.current) return;
      setInquiryResult(result);
      setInquiryError(null);
      setDirectBillAmount('');
      idempotencyKeyRef.current = null;
    },
    onError: (error, variables) => {
      if (variables.billerServiceId !== effectiveServiceIdRef.current) return;
      setInquiryResult(null);
      setInquiryError(error instanceof Error ? error.message : 'Unable to complete Bill Inquiry.');
    },
  });

  const invalidateWalletForPayment = useCallback(
    (reference: string) => {
      if (refreshedPaymentRefs.current.has(reference)) return;
      refreshedPaymentRefs.current.add(reference);
      void queryClient.invalidateQueries({ queryKey: walletKeys.balance });
      void queryClient.invalidateQueries({ queryKey: walletKeys.ledger });
      void queryClient.invalidateQueries({ queryKey: paymentKeys.list });
      void queryClient.invalidateQueries({ queryKey: agentKeys.commissions });
      onCustomerBalanceRefresh?.();
    },
    [queryClient, onCustomerBalanceRefresh],
  );

  function isRetryablePaymentError(error: unknown): boolean {
    if (!(error instanceof ApiError)) return true;
    return error.status === 408 || error.status === 504 || error.status >= 500;
  }

  const paymentMutation = useMutation({
    mutationFn: ({
      request,
      idempotencyKey,
    }: {
      request: Parameters<typeof initiatePayment>[0];
      idempotencyKey: string;
    }) => initiatePayment(request, idempotencyKey),
    onSuccess: (payment) => {
      idempotencyKeyRef.current = null;
      setActivePayment(payment);
      setPaymentError(null);
      if (!isPendingPaymentStatus(payment.status)) {
        invalidateWalletForPayment(payment.reference);
      }
    },
    onError: (error) => {
      const retryable = isRetryablePaymentError(error);
      if (!retryable) {
        idempotencyKeyRef.current = null;
      }
      setPaymentError({
        message: error instanceof Error ? error.message : 'Unable to initiate payment.',
        retryable,
      });
    },
  });

  const pollingEnabled = Boolean(activePayment && isPendingPaymentStatus(activePayment.status));
  const pollingQuery = useQuery({
    queryKey: paymentKeys.byReference(activePayment?.reference ?? ''),
    queryFn: ({ signal }) => fetchPaymentByReference(activePayment!.reference, signal),
    enabled: pollingEnabled,
    refetchInterval: (query) => {
      const status = query.state.data?.status ?? activePayment?.status;
      return status && isPendingPaymentStatus(status) ? 1500 : false;
    },
  });

  const displayedPayment = pollingQuery.data ?? activePayment;
  const isPolling = Boolean(displayedPayment && isPendingPaymentStatus(displayedPayment.status));

  useEffect(() => {
    if (!pollingQuery.data) return;
    if (!isPendingPaymentStatus(pollingQuery.data.status)) {
      setActivePayment(pollingQuery.data);
      invalidateWalletForPayment(pollingQuery.data.reference);
    }
  }, [pollingQuery.data, invalidateWalletForPayment]);

  function clearPaymentErrorState() {
    idempotencyKeyRef.current = null;
    setPaymentError(null);
  }

  function clearInquiryState() {
    setInquiryResult(null);
    setInquiryError(null);
    inquiryMutation.reset();
  }

  function resetPaymentState() {
    clearPaymentErrorState();
    setActivePayment(null);
    paymentMutation.reset();
  }

  function resetFormState() {
    setCustomerInput({});
    setFieldErrors({});
    clearInquiryState();
    setDirectBillAmount('');
    resetPaymentState();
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
    clearInquiryState();
    clearPaymentErrorState();
    if (fieldErrors[fieldName]) {
      setFieldErrors((prev) => {
        const next = { ...prev };
        delete next[fieldName];
        return next;
      });
    }
  }

  function buildSanitizedInput(fields: RequiredInputField[]): CustomerInputMap {
    const sanitized: CustomerInputMap = {};
    for (const field of fields) {
      const value = (customerInput[field.fieldName] ?? '').trim();
      if (value) {
        sanitized[field.fieldName] = value;
      }
    }
    return sanitized;
  }

  function handlePayBill() {
    if (!effectiveService || isBatchService) return;
    setPaymentError(null);

    if (isAgent && !selectedCustomer) {
      setPaymentError({
        message: 'Select a customer in Customer & Cash Top-Up before paying on their behalf.',
        retryable: false,
      });
      return;
    }

    if (isAgent && selectedCustomer?.isBlocked) {
      setPaymentError({
        message: 'Customer account is blocked. Pay-on-behalf is disabled.',
        retryable: false,
      });
      return;
    }

    const targetCustomerId = isAgent
      ? (selectedCustomer?.userId ?? '').trim()
      : (account?.userId ?? '').trim();
    if (!targetCustomerId) {
      setPaymentError({
        message: 'Customer account is required to submit a payment.',
        retryable: false,
      });
      return;
    }

    const errors = validateCustomerInputs(effectiveService.requiredInputFields, customerInput);
    if (Object.keys(errors).length > 0) {
      setFieldErrors(errors);
      return;
    }

    const parsedDirectAmount = directBillAmount.trim() ? Number(directBillAmount) : null;
    const billAmount = parsedDirectAmount ?? inquiryResult?.billAmount ?? null;
    if (
      billAmount === null ||
      !Number.isFinite(billAmount) ||
      billAmount <= 0 ||
      billAmount < effectiveService.minAmount ||
      billAmount > effectiveService.maxAmount
    ) {
      setPaymentError({
        message: `Bill amount must be between ${formatEgp(effectiveService.minAmount)} and ${formatEgp(effectiveService.maxAmount)}.`,
        retryable: false,
      });
      return;
    }

    if (!idempotencyKeyRef.current) {
      idempotencyKeyRef.current = generateIdempotencyKey();
    }

    paymentMutation.mutate({
      idempotencyKey: idempotencyKeyRef.current,
      request: {
        customerId: targetCustomerId,
        billerServiceId: effectiveService.serviceId,
        billAmount,
        customerInput: buildSanitizedInput(effectiveService.requiredInputFields),
      },
    });
  }

  function handleInquirySubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (!effectiveService || isBatchService) return;

    setInquiryError(null);
    setInquiryResult(null);

    const errors = validateCustomerInputs(effectiveService.requiredInputFields, customerInput);
    if (Object.keys(errors).length > 0) {
      setFieldErrors(errors);
      return;
    }

    inquiryMutation.mutate({
      billerServiceId: effectiveService.serviceId,
      customerInput: buildSanitizedInput(effectiveService.requiredInputFields),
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

          {isBatchService && (
            <div
              role="status"
              aria-label="Batch Service Notice"
              className="rounded-lg border border-amber-200 bg-amber-50 px-4 py-3 text-sm text-amber-900"
            >
              <strong className="font-semibold">Batch-only service:</strong> {effectiveService.name}{' '}
              uses Batch integration and does not support live Bill Inquiry or instant payments.
            </div>
          )}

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

          <div className="grid gap-4 sm:grid-cols-2">
            {isAgent && (
              <div className="sm:col-span-2 rounded-lg border border-slate-200 bg-slate-50 p-3.5">
                {selectedCustomer ? (
                  <div className="flex flex-wrap items-center justify-between gap-2">
                    <div>
                      <p className="text-xs font-semibold uppercase tracking-wide text-slate-500">
                        Paying On Behalf Of
                      </p>
                      <p className="mt-0.5 text-sm font-semibold text-slate-900">
                        {selectedCustomer.fullName}
                      </p>
                      <p className="text-xs text-slate-600">{selectedCustomer.email}</p>
                    </div>
                    <div className="text-right">
                      <p className="text-xs text-slate-500">Available Balance</p>
                      <p className="text-sm font-semibold text-slate-900">
                        {formatMoney(selectedCustomer.availableBalance, selectedCustomer.currency)}
                      </p>
                      {selectedCustomer.isBlocked && (
                        <p role="alert" className="mt-1 text-xs font-semibold text-rose-700">
                          Customer account is blocked — actions disabled
                        </p>
                      )}
                    </div>
                  </div>
                ) : (
                  <p className="text-sm text-slate-600">
                    No customer selected. Use <span className="font-semibold">Customer &amp; Cash Top-Up</span> to look up a walk-in customer before paying on their behalf.
                  </p>
                )}
              </div>
            )}

            <div>
              <label htmlFor="direct-bill-amount" className="block text-sm font-medium text-slate-700">
                Direct Bill Amount (EGP, optional for variable services)
              </label>
              <input
                id="direct-bill-amount"
                type="number"
                step="0.01"
                min={effectiveService.minAmount}
                max={effectiveService.maxAmount}
                disabled={isBatchService}
                value={directBillAmount}
                onChange={(e) => {
                  setDirectBillAmount(e.target.value);
                  clearInquiryState();
                  clearPaymentErrorState();
                }}
                placeholder={
                  inquiryResult
                    ? `Inquiry due: ${inquiryResult.billAmount.toFixed(2)}`
                    : `${effectiveService.minAmount.toFixed(2)} – ${effectiveService.maxAmount.toFixed(2)}`
                }
                className="mt-1 block w-full rounded-lg border border-slate-300 bg-white px-3 py-2 text-sm text-slate-900 shadow-sm focus:border-slate-500 focus:outline-none"
              />
            </div>
          </div>

          <div className="flex flex-wrap items-center gap-3">
            <button
              type="submit"
              disabled={isBatchService || inquiryMutation.isPending}
              className="rounded-lg bg-slate-900 px-4 py-2 text-sm font-medium text-white shadow-sm hover:bg-slate-800 disabled:cursor-not-allowed disabled:opacity-60"
            >
              {inquiryMutation.isPending ? 'Running Bill Inquiry...' : 'Run Bill Inquiry'}
            </button>

            {!isBatchService && (inquiryResult !== null || directBillAmount.trim() !== '') && (
              <button
                type="button"
                onClick={handlePayBill}
                disabled={
                  paymentMutation.isPending ||
                  isPolling ||
                  (isAgent && (!selectedCustomer || selectedCustomer.isBlocked))
                }
                className="rounded-lg bg-emerald-700 px-4 py-2 text-sm font-medium text-white shadow-sm hover:bg-emerald-800 disabled:cursor-not-allowed disabled:opacity-60"
              >
                {paymentMutation.isPending
                  ? 'Submitting Payment...'
                  : paymentError?.retryable
                    ? 'Retry Payment'
                    : 'Pay Bill'}
              </button>
            )}
          </div>

          {paymentError && (
            <div
              role="alert"
              className="rounded-lg border border-rose-200 bg-rose-50 px-3 py-2 text-sm font-medium text-rose-800"
            >
              {paymentError.message}
            </div>
          )}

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

          {canFetchFeeQuote && feeQuoteQuery.isLoading && (
            <p className="text-sm text-slate-500">Fetching Service Fee quote...</p>
          )}

          {canFetchFeeQuote && feeQuoteQuery.data && (
            <div
              aria-label="Service Fee Quote Preview"
              className="rounded-lg border border-sky-200 bg-sky-50 p-4"
            >
              <h3 className="text-sm font-semibold text-sky-900">Service Fee Quote Preview</h3>
              <dl className="mt-3 grid gap-3 sm:grid-cols-2 lg:grid-cols-4">
                <div>
                  <dt className="text-xs font-medium text-sky-700">Bill Amount</dt>
                  <dd className="mt-0.5 text-base font-semibold text-sky-950">
                    {formatEgp(feeQuoteQuery.data.billAmount)}
                  </dd>
                </div>
                <div>
                  <dt className="text-xs font-medium text-sky-700">Service Fee</dt>
                  <dd className="mt-0.5 text-base font-semibold text-sky-950">
                    {formatEgp(feeQuoteQuery.data.serviceFee)}
                  </dd>
                </div>
                <div>
                  <dt className="text-xs font-medium text-sky-700">Total Amount</dt>
                  <dd className="mt-0.5 text-base font-semibold text-sky-950">
                    {formatEgp(feeQuoteQuery.data.totalAmount)}
                  </dd>
                </div>
                <div>
                  <dt className="text-xs font-medium text-sky-700">Promotion</dt>
                  <dd className="mt-0.5 text-sm font-medium text-sky-950">
                    {feeQuoteQuery.data.promotionApplied
                      ? (feeQuoteQuery.data.promotionName ?? 'Active promotion applied')
                      : 'No active promotion'}
                  </dd>
                </div>
              </dl>
            </div>
          )}
          {displayedPayment && (
            <PaymentReceiptCard
              payment={displayedPayment}
              isPolling={isPolling}
              onStartNewPayment={resetPaymentState}
              onRefreshStatus={async () => {
                const latest = await queryClient.fetchQuery({
                  queryKey: paymentKeys.byReference(displayedPayment.reference),
                  queryFn: ({ signal }) =>
                    fetchPaymentByReference(displayedPayment.reference, signal),
                });
                setActivePayment(latest);
                if (!isPendingPaymentStatus(latest.status)) {
                  invalidateWalletForPayment(latest.reference);
                }
              }}
            />
          )}
        </form>
      )}
    </section>
  );
}
