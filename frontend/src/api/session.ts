export const TOKEN_STORAGE_KEY = 'paylink.accessToken';

/** Reads the Bearer access token from sessionStorage (cleared when the tab closes). */
export function getStoredToken(): string | null {
  return sessionStorage.getItem(TOKEN_STORAGE_KEY);
}

/** Persists the Bearer access token in sessionStorage for tab-reload survival. */
export function setStoredToken(token: string): void {
  sessionStorage.setItem(TOKEN_STORAGE_KEY, token);
}

/** Removes the Bearer access token from sessionStorage. */
export function clearStoredToken(): void {
  sessionStorage.removeItem(TOKEN_STORAGE_KEY);
}
