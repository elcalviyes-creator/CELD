import type { Dashboard, InventoryItem, Item, ItemDetail, ItemWrite, Me, Page, Reservation, ReservationDetail, Status, Version } from './types';

/** Error controlado de la API (FR-ERR-001): status HTTP + código + mensaje en español. */
export class ApiError extends Error {
  constructor(public status: number, public code: string, message: string) { super(message); }
}

/** No llegó respuesta (red caída, servidor dormido): el resultado de la operación es incierto (E7.1 / E8.1). */
export class NetworkError extends Error {
  constructor() { super('No se pudo contactar al servidor. Comprobando el estado actual…'); }
}

/**
 * Token antiforgery (ver docs/adr/ADR-007-antiforgery.md). El servidor lo emite en GET /api/auth/csrf y exige que
 * toda petición que cambia datos lo envíe en el encabezado X-CSRF-TOKEN. El token va ligado al usuario, así que se
 * descarta al iniciar o cerrar sesión y se pide uno nuevo en la siguiente operación.
 */
let csrfToken: string | null = null;
const UNSAFE = new Set(['POST', 'PUT', 'PATCH', 'DELETE']);

async function getCsrfToken(): Promise<string> {
  if (csrfToken) return csrfToken;
  let res: Response;
  try {
    res = await fetch('/api/auth/csrf', { credentials: 'same-origin' });
  } catch {
    throw new NetworkError();
  }
  if (!res.ok) throw new ApiError(res.status, 'csrf', 'No se pudo preparar la operación. Recarga la página e inténtalo de nuevo.');
  csrfToken = ((await res.json()) as { token: string }).token;
  return csrfToken;
}

export function resetCsrfToken() { csrfToken = null; }

async function request<T>(path: string, init: RequestInit = {}, retried = false): Promise<T> {
  const method = (init.method ?? 'GET').toUpperCase();
  const headers: Record<string, string> = { ...(init.headers as Record<string, string> | undefined) };
  if (init.body) headers['Content-Type'] = 'application/json';
  if (UNSAFE.has(method)) headers['X-CSRF-TOKEN'] = await getCsrfToken();
  let res: Response;
  try {
    res = await fetch('/api' + path, { credentials: 'same-origin', ...init, method, headers });
  } catch {
    throw new NetworkError();
  }
  if (res.status === 204) return undefined as T;
  const data = await res.json().catch(() => null);
  if (!res.ok) {
    const e = data?.error;
    // Token vencido o de otra sesión (por ejemplo, tras un reinicio del servidor): se pide uno nuevo y se reintenta una vez.
    if (res.status === 403 && e?.code === 'csrf' && !retried) {
      resetCsrfToken();
      return request<T>(path, init, true);
    }
    throw new ApiError(res.status, e?.code ?? 'error', e?.message ?? `Ocurrió un error (${res.status}).`);
  }
  return data as T;
}

const qs = (o: Record<string, string | number | undefined>) =>
  new URLSearchParams(Object.entries(o).filter(([, v]) => v !== undefined && v !== '').map(([k, v]) => [k, String(v)])).toString();
const post = <T,>(path: string, body?: unknown) => request<T>(path, { method: 'POST', body: body === undefined ? undefined : JSON.stringify(body) });

export const api = {
  login: async (username: string, password: string) => {
    const me = await post<Me>('/auth/login', { username, password });
    resetCsrfToken();   // el token anterior era del visitante anónimo
    return me;
  },
  logout: () => post<void>('/auth/logout').finally(resetCsrfToken),
  me: () => request<Me>('/me'),
  version: () => request<Version>('/version'),

  items: (p: { search?: string; category?: string; page: number; pageSize: number }) => request<Page<Item>>('/items?' + qs(p)),
  item: (id: number) => request<ItemDetail>(`/items/${id}`),
  categories: () => request<string[]>('/categories'),

  reservations: (p: { status?: Status; page: number; pageSize: number }) => request<Page<Reservation>>('/reservations?' + qs(p)),
  reservation: (id: number) => request<ReservationDetail>(`/reservations/${id}`),
  reserve: (itemId: number) => post<{ id: number; status: Status }>('/reservations', { itemId }),
  cancel: (id: number) => post<unknown>(`/reservations/${id}/cancel`),
  pickup: (id: number) => post<unknown>(`/reservations/${id}/pickup`),
  return: (id: number) => post<unknown>(`/reservations/${id}/return`),

  inventory: (p: { page: number; pageSize: number }) => request<Page<InventoryItem>>('/inventory?' + qs(p)),
  createItem: (b: ItemWrite) => post<InventoryItem>('/inventory', b),
  updateItem: (id: number, b: ItemWrite) => request<InventoryItem>(`/inventory/${id}`, { method: 'PUT', body: JSON.stringify(b) }),
  deleteItem: (id: number) => request<void>(`/inventory/${id}`, { method: 'DELETE' }),
  dashboard: () => request<Dashboard>('/dashboard'),
};
