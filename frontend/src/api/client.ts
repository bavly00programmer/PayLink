import { clearStoredToken, getStoredToken } from './session';

/** Structured HTTP error returned by PayLink API calls. */
export class ApiError extends Error {
  readonly status: number;
  readonly detail?: string;

  constructor(status: number, message: string, detail?: string) {
    super(message);
    this.name = 'ApiError';
    this.status = status;
    this.detail = detail;
  }
}

type UnauthorizedHandler = () => void;

let unauthorizedHandler: UnauthorizedHandler | null = null;

/** Registers a callback invoked whenever an authenticated API call returns 401. */
export function setUnauthorizedHandler(handler: UnauthorizedHandler | null): void {
  unauthorizedHandler = handler;
}

export interface ApiFetchOptions extends RequestInit {
  /** Skip clearing session and invoking the unauthorized handler on 401 (e.g., login form). */
  skipAuthRedirect?: boolean;
}

function extractValidationErrors(errors: unknown): string | undefined {
  if (!errors || typeof errors !== 'object' || Array.isArray(errors)) {
    return undefined;
  }

  const messages: string[] = [];
  for (const [field, value] of Object.entries(errors as Record<string, unknown>)) {
    const items = Array.isArray(value) ? value : [value];
    for (const item of items) {
      if (typeof item === 'string' && item.trim()) {
        messages.push(field.trim() ? `${field}: ${item.trim()}` : item.trim());
      }
    }
  }

  return messages.length > 0 ? messages.join('; ') : undefined;
}

async function extractErrorDetail(response: Response): Promise<string | undefined> {
  const contentType = response.headers.get('Content-Type') ?? '';
  try {
    if (contentType.includes('json')) {
      const body = (await response.json()) as {
        detail?: unknown;
        title?: unknown;
        message?: unknown;
        errors?: unknown;
      };
      if (typeof body.detail === 'string' && body.detail.trim()) return body.detail;
      const validationErrors = extractValidationErrors(body.errors);
      if (validationErrors) return validationErrors;
      if (typeof body.message === 'string' && body.message.trim()) return body.message;
      if (typeof body.title === 'string' && body.title.trim()) return body.title;
      return undefined;
    }
    const text = (await response.text()).trim();
    return text || undefined;
  } catch {
    return undefined;
  }
}

/** Executes a fetch against `/api/*`, attaching the Bearer token and handling 401 session expiry. */
export async function apiFetch<T>(path: string, options: ApiFetchOptions = {}): Promise<T> {
  const { skipAuthRedirect = false, headers: rawHeaders, ...rest } = options;
  const url = path.startsWith('/api') ? path : `/api${path.startsWith('/') ? path : `/${path}`}`;

  const headers = new Headers(rawHeaders);
  const token = getStoredToken();
  if (token && !headers.has('Authorization')) {
    headers.set('Authorization', `Bearer ${token}`);
  }
  if (rest.body && !headers.has('Content-Type')) {
    headers.set('Content-Type', 'application/json');
  }

  const response = await fetch(url, { ...rest, headers });

  if (response.status === 401) {
    if (!skipAuthRedirect) {
      clearStoredToken();
      unauthorizedHandler?.();
    }
    const detail = await extractErrorDetail(response);
    throw new ApiError(401, detail ?? 'Session expired or invalid credentials.', detail);
  }

  if (!response.ok) {
    const detail = await extractErrorDetail(response);
    throw new ApiError(
      response.status,
      detail ?? `Request failed with status ${response.status}.`,
      detail,
    );
  }

  if (response.status === 204) {
    return undefined as T;
  }

  return (await response.json()) as T;
}
