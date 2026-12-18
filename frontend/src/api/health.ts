/** Fetches the backend health status via the /api reverse proxy. */
export async function fetchApiHealth(signal?: AbortSignal): Promise<string> {
  const response = await fetch('/api/health', { signal });
  if (!response.ok) {
    throw new Error(`Health check failed with status ${response.status}`);
  }
  const body: unknown = await response.json();
  if (typeof body !== 'string') {
    throw new Error('Unexpected health response format');
  }
  return body;
}
