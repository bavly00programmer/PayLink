import { apiFetch } from './client';

/** Service categories supported by the Service Fee quote endpoint. */
export const FEE_SERVICE_CATEGORIES = [
  'Electricity',
  'Water',
  'MobileTopUp',
  'Internet',
] as const;

export type FeeServiceCategory = (typeof FEE_SERVICE_CATEGORIES)[number];

export interface PromotionView {
  id: string;
  billerServiceId: number;
  name: string;
  startsAt: string;
  endsAt: string;
  isEnabled: boolean;
}

export interface CreatePromotionRequest {
  billerServiceId: number;
  name: string;
  startsAt: string;
  endsAt: string;
}

export interface FeeQuoteRequest {
  billerServiceId: number;
  category: FeeServiceCategory;
  billAmount: number;
}

export interface FeeQuote {
  billAmount: number;
  serviceFee: number;
  totalAmount: number;
  promotionApplied: boolean;
  promotionName: string | null;
}

/** TanStack Query keys for promotions and fee quotes. */
export const feeKeys = {
  promotions: (billerServiceId: number) => ['fees', 'promotions', billerServiceId] as const,
};

/** Lists promotions configured for a Biller Service via `GET /admin/fees/promotions/{billerServiceId}`. */
export function fetchServicePromotions(
  billerServiceId: number,
  signal?: AbortSignal,
): Promise<PromotionView[]> {
  return apiFetch<PromotionView[]>(`/admin/fees/promotions/${billerServiceId}`, { signal });
}

/** Creates a new promotional period via `POST /admin/fees/promotions`. */
export function createServicePromotion(
  request: CreatePromotionRequest,
): Promise<PromotionView> {
  return apiFetch<PromotionView>('/admin/fees/promotions', {
    method: 'POST',
    body: JSON.stringify(request),
  });
}

/** Disables (deletes) a promotional period via `DELETE /admin/fees/promotions/{promotionId}`. */
export function disableServicePromotion(promotionId: string): Promise<void> {
  return apiFetch<void>(`/admin/fees/promotions/${promotionId}`, {
    method: 'DELETE',
  });
}

/** Requests a live Service Fee quote via `GET /fees/quote`. */
export function fetchFeeQuote(
  request: FeeQuoteRequest,
  signal?: AbortSignal,
): Promise<FeeQuote> {
  const params = new URLSearchParams({
    billerServiceId: String(request.billerServiceId),
    category: request.category,
    billAmount: String(request.billAmount),
  });
  return apiFetch<FeeQuote>(`/fees/quote?${params.toString()}`, { signal });
}
