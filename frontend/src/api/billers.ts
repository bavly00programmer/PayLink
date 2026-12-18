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

export interface CreateBillerRequest {
  code: string;
  name: string;
  isActive?: boolean;
}

export interface UpdateBillerRequest {
  name: string;
}

export interface AddBillerServiceRequest {
  code: string;
  name: string;
  feeCategory: ServiceFeeCategory;
  integrationMode: BillerIntegrationMode;
  minAmount: number;
  maxAmount: number;
  requiredInputFields: RequiredInputField[];
  isActive?: boolean;
}

export interface UpdateBillerServiceRequest {
  name: string;
  feeCategory: ServiceFeeCategory;
  integrationMode: BillerIntegrationMode;
  minAmount: number;
  maxAmount: number;
  requiredInputFields: RequiredInputField[];
}

/** TanStack Query keys for Biller Catalog queries. */
export const billerCatalogKeys = {
  activeBillers: ['billers', 'active'] as const,
  adminBillers: ['billers', 'admin'] as const,
};

/** Fetches active Billers and their Biller Services from `/billers`. */
export function fetchActiveBillers(signal?: AbortSignal): Promise<BillerSummary[]> {
  return apiFetch<BillerSummary[]>('/billers', { signal });
}

/** Fetches all Billers (active and inactive) and their Biller Services from `/admin/billers`. */
export function fetchAdminBillers(signal?: AbortSignal): Promise<BillerSummary[]> {
  return apiFetch<BillerSummary[]>('/admin/billers', { signal });
}

/** Creates a new Biller via `POST /admin/billers`. */
export function createAdminBiller(request: CreateBillerRequest): Promise<BillerSummary> {
  return apiFetch<BillerSummary>('/admin/billers', {
    method: 'POST',
    body: JSON.stringify(request),
  });
}

/** Renames an existing Biller via `PUT /admin/billers/{billerId}`. */
export function updateAdminBiller(
  billerId: number,
  request: UpdateBillerRequest,
): Promise<BillerSummary> {
  return apiFetch<BillerSummary>(`/admin/billers/${billerId}`, {
    method: 'PUT',
    body: JSON.stringify(request),
  });
}

/** Toggles a Biller's active status via `PATCH /admin/billers/{billerId}/status`. */
export function setAdminBillerStatus(
  billerId: number,
  isActive: boolean,
): Promise<BillerSummary> {
  return apiFetch<BillerSummary>(`/admin/billers/${billerId}/status`, {
    method: 'PATCH',
    body: JSON.stringify({ isActive }),
  });
}

/** Adds a new Biller Service to a Biller via `POST /admin/billers/{billerId}/services`. */
export function addAdminBillerService(
  billerId: number,
  request: AddBillerServiceRequest,
): Promise<BillerServiceDetails> {
  return apiFetch<BillerServiceDetails>(`/admin/billers/${billerId}/services`, {
    method: 'POST',
    body: JSON.stringify(request),
  });
}

/** Updates an existing Biller Service via `PUT /admin/services/{serviceId}`. */
export function updateAdminBillerService(
  serviceId: number,
  request: UpdateBillerServiceRequest,
): Promise<BillerServiceDetails> {
  return apiFetch<BillerServiceDetails>(`/admin/services/${serviceId}`, {
    method: 'PUT',
    body: JSON.stringify(request),
  });
}

/** Toggles a Biller Service's active status via `PATCH /admin/services/{serviceId}/status`. */
export function setAdminBillerServiceStatus(
  serviceId: number,
  isActive: boolean,
): Promise<BillerServiceDetails> {
  return apiFetch<BillerServiceDetails>(`/admin/services/${serviceId}/status`, {
    method: 'PATCH',
    body: JSON.stringify({ isActive }),
  });
}

/** Submits a live Bill Inquiry to `/bill-inquiries`. */
export function submitBillInquiry(request: BillInquiryRequest): Promise<BillInquiryResult> {
  return apiFetch<BillInquiryResult>('/bill-inquiries', {
    method: 'POST',
    body: JSON.stringify(request),
  });
}
