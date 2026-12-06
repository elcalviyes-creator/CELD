import type { Dashboard, InventoryItem, Item, ItemDetail, ItemWrite, Me, Page, Reservation, ReservationDetail, Status, Version } from './types';

/** Error controlado de la API (FR-ERR-001): status HTTP + código + mensaje en español. */
export class ApiError extends Error {
  constructor(public status: number, public code: string, message: string) { super(message); }
}

/** No llegó respuesta (red caída, servidor dormido): el resultado de la operación es incierto (E7.1 / E8.1). */
export class NetworkError extends Error {
  constructor() { super('No se pudo contactar al servidor. Comprobando el estado actual…'); }
}

async function request<T>(path: string, init: RequestInit = {}): Promise<T> {
  let res: Response;
  try {
    res = await fetch('/api' + path, {
      credentials: 'same-origin',
      ...init,
      headers: init.body ? { 'Content-Type': 'application/json', ...init.headers } : init.headers,
    });
  } catch {
    throw new NetworkError();
  }
  if (res.status === 204) return undefined as T;
  const data = await res.json().catch(() => null);
  if (!res.ok) {
    const e = data?.error;
    throw new ApiError(res.status, e?.code ?? 'error', e?.message ?? `Ocurrió un error (${res.status}).`);
  }
  return data as T;
}

const qs = (o: Record<string, string | number | undefined>) =>
  new URLSearchParams(Object.entries(o).filter(([, v]) => v !== undefined && v !== '').map(([k, v]) => [k, String(v)])).toString();
const post = <T,>(path: string, body?: unknown) => request<T>(path, { method: 'POST', body: body === undefined ? undefined : JSON.stringify(body) });

export const api = {
  login: (username: string, password: string) => post<Me>('/auth/login', { username, password }),
  logout: () => post<void>('/auth/logout'),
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
