// Contratos de la API (coinciden con los DTO de Celd.Application/Contracts.cs)
export type Role = 'Student' | 'Faculty' | 'Staff' | 'Admin';
export type Status = 'Reserved' | 'CheckedOut' | 'Returned' | 'Cancelled';

export interface Me { displayName: string; role: Role }
export interface Page<T> { items: T[]; page: number; pageSize: number; totalCount: number; totalPages: number }
export interface Item { id: number; assetCode: string; name: string; category: string; available: boolean }
export interface ItemDetail extends Item { description: string }
export interface Reservation { id: number; item: string; assetCode: string; student: string; status: Status; createdAtUtc: string }
export interface HistoryEvent { status: Status; atUtc: string; actor: string }
export interface ReservationDetail extends Reservation { history: HistoryEvent[] }
export interface InventoryItem {
  id: number; assetCode: string; name: string; category: string; description: string; brand: string; model: string;
  serialNumber: string; location: string; condition: string; inMaintenance: boolean; available: boolean;
}
export type ItemWrite = Omit<InventoryItem, 'id' | 'available'>;
export interface Dashboard {
  totalItems: number; availableItems: number; checkedOutItems: number; reservedItems: number; maintenanceItems: number; totalUsers: number;
}
export interface Version { sha: string; entorno: string }
