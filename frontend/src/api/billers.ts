import { apiFetch } from './client';

export type ServiceFeeCategory =
  | 'Electricity'
  | 'Water'
  | 'Gas'
  | 'MobileTopUp'
  | 'Internet'
  | 'Government'
  | (string & {});

export type BillerIntegrationMode = 'LiveSync' | 'LiveAsync' | 'Batch' | (string & {});

/** Metadata descriptor on a Biller Service defining a Customer Input field. */
export interface RequiredInputField {
  fieldName: string;
  displayName: string;
  dataType: string;
  isRequired: boolean;
}

export interface BillerServiceDetails {
  serviceId: number;
  billerId: number;
  billerCode: string;
  billerName: string;
  billerIsActive: boolean;
  code: string;
  name: string;
  feeCategory: ServiceFeeCategory;
  integrationMode: BillerIntegrationMode;
  minAmount: number;
  maxAmount: number;
  isActive: boolean;
  requiredInputFields: RequiredInputField[];
}

export interface BillerSummary {
  id: number;
  code: string;
  name: string;
  isActive: boolean;
  services: BillerServiceDetails[];
}

export type CustomerInputMap = Record<string, string>;

export interface BillInquiryRequest {
  billerServiceId: number;
  customerInput: CustomerInputMap;
}

export interface BillInquiryResult {
  billerServiceId: number;
  billerCode: string;
  serviceCode: string;
  billAmount: number;
  feeAmount: number;
  totalAmount: number;
  externalReference: string | null;
}

/** TanStack Query keys for Biller Catalog queries. */
export const billerCatalogKeys = {
  activeBillers: ['billers', 'active'] as const,
};

/** Fetches active Billers and their Biller Services from `/billers`. */
export function fetchActiveBillers(signal?: AbortSignal): Promise<BillerSummary[]> {
  return apiFetch<BillerSummary[]>('/billers', { signal });
}

/** Submits a live Bill Inquiry to `/bill-inquiries`. */
export function submitBillInquiry(request: BillInquiryRequest): Promise<BillInquiryResult> {
  return apiFetch<BillInquiryResult>('/bill-inquiries', {
    method: 'POST',
    body: JSON.stringify(request),
  });
}
