import { useMemo, useState, type FormEvent } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { billerCatalogKeys, fetchAdminBillers, type BillerServiceDetails } from '../api/billers';
import {
  FEE_SERVICE_CATEGORIES,
  createServicePromotion,
  disableServicePromotion,
  feeKeys,
  fetchFeeQuote,
  fetchServicePromotions,
  type FeeQuote,
  type FeeServiceCategory,
  type PromotionView,
} from '../api/fees';
import { formatEgp, formatError, formatUtcTimestamp } from '../utils/format';
import { getPromotionStatusBadgeClasses, type PromotionStatus } from '../utils/statusStyles';
import { ConfirmDialog } from './ui/ConfirmDialog';

function getPromotionStatus(promotion: PromotionView, nowMs = Date.now()): PromotionStatus {
  if (!promotion.isEnabled) return 'Disabled';
  const startMs = Date.parse(promotion.startsAt);
  const endMs = Date.parse(promotion.endsAt);
  if (Number.isFinite(startMs) && nowMs < startMs) return 'Scheduled';
  if (Number.isFinite(endMs) && nowMs >= endMs) return 'Ended';
  return 'Active';
}

function resolveDefaultCategory(service: BillerServiceDetails | undefined): FeeServiceCategory {
  const cat = service?.feeCategory;
  if (cat && (FEE_SERVICE_CATEGORIES as readonly string[]).includes(cat)) {
    return cat as FeeServiceCategory;
  }
  return 'Electricity';
}

/**
 * Admin Role Workspace section for managing Service Fee promotional periods
 * per Biller Service and previewing live Service Fee quotes.
 */
export function AdminPromotionsAndFeeQuoteSection() {
  const queryClient = useQueryClient();

  const billersQuery = useQuery({
    queryKey: billerCatalogKeys.adminBillers,
    queryFn: ({ signal }) => fetchAdminBillers(signal),
  });

  const services: BillerServiceDetails[] = useMemo(() => {
    const billers = Array.isArray(billersQuery.data) ? billersQuery.data : [];
    return billers.flatMap((biller) => biller.services ?? []);
  }, [billersQuery.data]);

  const [selectedServiceId, setSelectedServiceId] = useState<number | null>(null);
  const activeServiceId =
    selectedServiceId !== null && services.some((s) => s.serviceId === selectedServiceId)
      ? selectedServiceId
      : (services[0]?.serviceId ?? null);

  const [promoName, setPromoName] = useState('');
  const [startsAt, setStartsAt] = useState('');
  const [endsAt, setEndsAt] = useState('');
  const [promoFormError, setPromoFormError] = useState<string | null>(null);
  const [promoActionError, setPromoActionError] = useState<string | null>(null);
  const [confirmDeletePromo, setConfirmDeletePromo] = useState<PromotionView | null>(null);

  const selectedService = services.find((s) => s.serviceId === activeServiceId);
  const [quoteCategoryOverride, setQuoteCategoryOverride] = useState<FeeServiceCategory | null>(
    null,
  );
  const quoteCategory = quoteCategoryOverride ?? resolveDefaultCategory(selectedService);
  const [billAmountInput, setBillAmountInput] = useState('100');
  const [quoteError, setQuoteError] = useState<string | null>(null);
  const [quoteResult, setQuoteResult] = useState<FeeQuote | null>(null);

  const promotionsQuery = useQuery({
    queryKey: feeKeys.promotions(activeServiceId ?? 0),
    queryFn: ({ signal }) => fetchServicePromotions(activeServiceId!, signal),
    enabled: activeServiceId !== null,
  });

  const promotions: PromotionView[] = Array.isArray(promotionsQuery.data)
    ? promotionsQuery.data
    : [];

  const createPromotionMutation = useMutation({
    mutationFn: createServicePromotion,
    onSuccess: async (_created, variables) => {
      setPromoName('');
      setStartsAt('');
      setEndsAt('');
      setPromoFormError(null);
      await queryClient.invalidateQueries({
        queryKey: feeKeys.promotions(variables.billerServiceId),
      });
    },
    onError: (err) => setPromoFormError(formatError(err)),
  });

  const disablePromotionMutation = useMutation({
    mutationFn: disableServicePromotion,
    onSuccess: async () => {
      setPromoActionError(null);
      if (activeServiceId !== null) {
        await queryClient.invalidateQueries({
          queryKey: feeKeys.promotions(activeServiceId),
        });
      }
    },
    onError: (err) => setPromoActionError(formatError(err)),
  });

  const quoteMutation = useMutation({
    mutationFn: (request: Parameters<typeof fetchFeeQuote>[0]) => fetchFeeQuote(request),
    onSuccess: (quote) => {
      setQuoteError(null);
      setQuoteResult(quote);
    },
    onError: (err) => {
      setQuoteResult(null);
      setQuoteError(formatError(err));
    },
  });

  const handlePreviewQuote = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    if (activeServiceId === null) return;

    const parsedAmount = Number(billAmountInput);
    if (!Number.isFinite(parsedAmount) || parsedAmount <= 0) {
      setQuoteError('Bill amount must be greater than 0.');
      return;
    }

    setQuoteError(null);
    quoteMutation.mutate({
      billerServiceId: activeServiceId,
      category: quoteCategory,
      billAmount: parsedAmount,
    });
  };

  const handleCreatePromotion = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    if (activeServiceId === null) return;

    const trimmedName = promoName.trim();
    if (!trimmedName) {
      setPromoFormError('Promotion name is required.');
      return;
    }

    const startMs = Date.parse(startsAt);
    const endMs = Date.parse(endsAt);
    if (!Number.isFinite(startMs) || !Number.isFinite(endMs)) {
      setPromoFormError('Valid start and end dates are required.');
      return;
    }

    if (endMs <= startMs) {
      setPromoFormError('Promotion end must be after its start.');
      return;
    }

    setPromoFormError(null);
    createPromotionMutation.mutate({
      billerServiceId: activeServiceId,
      name: trimmedName,
      startsAt: new Date(startMs).toISOString(),
      endsAt: new Date(endMs).toISOString(),
    });
  };

  return (
    <section
      aria-labelledby="admin-promotions-heading"
      className="space-y-6 rounded-xl border border-slate-200 bg-white p-6 shadow-sm"
    >
      <div>
        <h2 id="admin-promotions-heading" className="text-lg font-semibold text-slate-900">
          Service Fee Promotions &amp; Quote Preview
        </h2>
        <p className="mt-1 text-sm text-slate-600">
          Manage zero-fee promotional periods per Biller Service and preview live Service Fee quotes.
        </p>
      </div>

      {billersQuery.isLoading ? (
        <p className="text-sm text-slate-500">Loading Biller Services...</p>
      ) : services.length === 0 ? (
        <p className="text-sm text-slate-500">
          No Biller Services available yet. Add a Biller Service above to configure promotions.
        </p>
      ) : (
        <div className="space-y-4">
          <div className="max-w-md">
            <label
              htmlFor="promo-biller-service-select"
              className="block text-xs font-medium text-slate-700"
            >
              Biller Service
            </label>
            <select
              id="promo-biller-service-select"
              value={activeServiceId ?? ''}
              onChange={(e) => {
                setSelectedServiceId(Number(e.target.value));
                setQuoteCategoryOverride(null);
                setQuoteResult(null);
              }}
              className="mt-1 w-full rounded-md border border-slate-300 bg-white px-3 py-1.5 text-sm text-slate-900 focus:border-indigo-500 focus:outline-none focus-visible:ring-2 focus-visible:ring-indigo-500 focus-visible:ring-offset-1"
            >
              {services.map((service) => (
                <option key={service.serviceId} value={service.serviceId}>
                  {service.billerName} — {service.name} ({service.feeCategory})
                </option>
              ))}
            </select>
          </div>

          <form
            onSubmit={handleCreatePromotion}
            className="space-y-3 rounded-lg border border-slate-200 bg-slate-50 p-4"
          >
            <h3 className="text-sm font-semibold text-slate-900">Create Zero-Fee Promotion</h3>
            <div className="grid gap-3 sm:grid-cols-4">
              <div>
                <label
                  htmlFor="promo-name"
                  className="block text-xs font-medium text-slate-700"
                >
                  Promotion Name
                </label>
                <input
                  id="promo-name"
                  type="text"
                  value={promoName}
                  onChange={(e) => setPromoName(e.target.value)}
                  placeholder="e.g. Summer Zero Fee"
                  className="mt-1 w-full rounded-md border border-slate-300 bg-white px-3 py-1.5 text-sm text-slate-900 focus:border-indigo-500 focus:outline-none focus-visible:ring-2 focus-visible:ring-indigo-500 focus-visible:ring-offset-1"
                />
              </div>
              <div>
                <label
                  htmlFor="promo-starts-at"
                  className="block text-xs font-medium text-slate-700"
                >
                  Starts At
                </label>
                <input
                  id="promo-starts-at"
                  type="datetime-local"
                  value={startsAt}
                  onChange={(e) => setStartsAt(e.target.value)}
                  className="mt-1 w-full rounded-md border border-slate-300 bg-white px-3 py-1.5 text-sm text-slate-900 focus:border-indigo-500 focus:outline-none focus-visible:ring-2 focus-visible:ring-indigo-500 focus-visible:ring-offset-1"
                />
              </div>
              <div>
                <label
                  htmlFor="promo-ends-at"
                  className="block text-xs font-medium text-slate-700"
                >
                  Ends At
                </label>
                <input
                  id="promo-ends-at"
                  type="datetime-local"
                  value={endsAt}
                  onChange={(e) => setEndsAt(e.target.value)}
                  className="mt-1 w-full rounded-md border border-slate-300 bg-white px-3 py-1.5 text-sm text-slate-900 focus:border-indigo-500 focus:outline-none focus-visible:ring-2 focus-visible:ring-indigo-500 focus-visible:ring-offset-1"
                />
              </div>
              <div className="flex items-end">
                <button
                  type="submit"
                  disabled={createPromotionMutation.isPending}
                  className="w-full rounded-md bg-indigo-600 px-4 py-1.5 text-sm font-medium text-white hover:bg-indigo-700 disabled:opacity-50"
                >
                  {createPromotionMutation.isPending ? 'Creating...' : 'Create Promotion'}
                </button>
              </div>
            </div>
            {promoFormError && (
              <p className="text-sm text-rose-600" role="alert">
                {promoFormError}
              </p>
            )}
          </form>

          {promoActionError && (
            <p className="text-sm text-rose-600" role="alert">
              {promoActionError}
            </p>
          )}

          <div className="space-y-2">
            <h3 className="text-sm font-semibold text-slate-900">Configured Promotions</h3>
            {promotionsQuery.isLoading ? (
              <p className="text-sm text-slate-500">Loading promotions...</p>
            ) : promotionsQuery.isError ? (
              <p className="text-sm text-rose-600" role="alert">
                {formatError(promotionsQuery.error)}
              </p>
            ) : promotions.length === 0 ? (
              <p className="text-sm text-slate-500">
                No promotions configured for this Biller Service.
              </p>
            ) : (
              <ul className="space-y-2">
                {promotions.map((promo) => {
                  const status = getPromotionStatus(promo);
                  return (
                    <li
                      key={promo.id}
                      className="flex flex-wrap items-center justify-between gap-2 rounded-md border border-slate-200 bg-slate-50 px-3 py-2"
                    >
                      <div>
                        <div className="flex flex-wrap items-center gap-2">
                          <span className="text-sm font-medium text-slate-900">{promo.name}</span>
                          <span
                            className={`rounded-full border px-2 py-0.5 text-xs font-medium ${getPromotionStatusBadgeClasses(status)}`}
                          >
                            {status}
                          </span>
                        </div>
                        <p className="mt-0.5 text-xs text-slate-600">
                          {formatUtcTimestamp(promo.startsAt)} – {formatUtcTimestamp(promo.endsAt)}
                        </p>
                      </div>
                      {promo.isEnabled && (
                        <button
                          type="button"
                          disabled={disablePromotionMutation.isPending}
                          onClick={() => setConfirmDeletePromo(promo)}
                          className="rounded-md border border-rose-200 bg-white px-2.5 py-1 text-xs font-medium text-rose-700 hover:bg-rose-50 disabled:opacity-50"
                        >
                          Delete Promotion
                        </button>
                      )}
                    </li>
                  );
                })}
              </ul>
            )}
          </div>

          <form
            onSubmit={handlePreviewQuote}
            className="space-y-3 rounded-lg border border-slate-200 bg-slate-50 p-4"
          >
            <h3 className="text-sm font-semibold text-slate-900">Service Fee Quote Preview</h3>
            <div className="grid gap-3 sm:grid-cols-3">
              <div>
                <label
                  htmlFor="quote-fee-category"
                  className="block text-xs font-medium text-slate-700"
                >
                  Fee Category
                </label>
                <select
                  id="quote-fee-category"
                  value={quoteCategory}
                  onChange={(e) => setQuoteCategoryOverride(e.target.value as FeeServiceCategory)}
                  className="mt-1 w-full rounded-md border border-slate-300 bg-white px-3 py-1.5 text-sm text-slate-900 focus:border-indigo-500 focus:outline-none focus-visible:ring-2 focus-visible:ring-indigo-500 focus-visible:ring-offset-1"
                >
                  {FEE_SERVICE_CATEGORIES.map((category) => (
                    <option key={category} value={category}>
                      {category}
                    </option>
                  ))}
                </select>
              </div>
              <div>
                <label
                  htmlFor="quote-bill-amount"
                  className="block text-xs font-medium text-slate-700"
                >
                  Bill Amount (EGP)
                </label>
                <input
                  id="quote-bill-amount"
                  type="number"
                  step="0.01"
                  value={billAmountInput}
                  onChange={(e) => setBillAmountInput(e.target.value)}
                  className="mt-1 w-full rounded-md border border-slate-300 bg-white px-3 py-1.5 text-sm text-slate-900 focus:border-indigo-500 focus:outline-none focus-visible:ring-2 focus-visible:ring-indigo-500 focus-visible:ring-offset-1"
                />
              </div>
              <div className="flex items-end">
                <button
                  type="submit"
                  disabled={quoteMutation.isPending}
                  className="w-full rounded-md bg-indigo-600 px-4 py-1.5 text-sm font-medium text-white hover:bg-indigo-700 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-indigo-500 focus-visible:ring-offset-2 disabled:opacity-50"
                >
                  {quoteMutation.isPending ? 'Calculating...' : 'Preview Fee Quote'}
                </button>
              </div>
            </div>

            {quoteError && (
              <p className="text-sm text-rose-600" role="alert">
                {quoteError}
              </p>
            )}

            {quoteResult && (
              <div
                data-testid="fee-quote-result"
                className="rounded-md border border-slate-200 bg-white p-3 text-sm"
              >
                <div className="grid gap-2 sm:grid-cols-3">
                  <div>
                    <span className="block text-xs text-slate-500">Bill Amount</span>
                    <span className="font-medium text-slate-900">
                      {formatEgp(quoteResult.billAmount)}
                    </span>
                  </div>
                  <div>
                    <span className="block text-xs text-slate-500">Service Fee</span>
                    <span className="font-medium text-slate-900">
                      {formatEgp(quoteResult.serviceFee)}
                    </span>
                  </div>
                  <div>
                    <span className="block text-xs text-slate-500">Total Amount</span>
                    <span className="font-semibold text-slate-900">
                      {formatEgp(quoteResult.totalAmount)}
                    </span>
                  </div>
                </div>
                <p className="mt-2 text-xs text-slate-600">
                  {quoteResult.promotionApplied
                    ? `Promotion applied: ${quoteResult.promotionName ?? 'Active promotion'}`
                    : 'Standard Service Fee (no active promotion)'}
                </p>
              </div>
            )}
          </form>
        </div>
      )}
      <ConfirmDialog
        open={confirmDeletePromo !== null}
        title="Delete Promotion"
        description={
          confirmDeletePromo
            ? `Delete promotion "${confirmDeletePromo.name}"? Standard Service Fee rules will apply immediately.`
            : ''
        }
        confirmLabel="Delete Promotion"
        isPending={disablePromotionMutation.isPending}
        onCancel={() => setConfirmDeletePromo(null)}
        onConfirm={() => {
          if (!confirmDeletePromo) return;
          disablePromotionMutation.mutate(confirmDeletePromo.id);
          setConfirmDeletePromo(null);
        }}
      />
    </section>
  );
}
