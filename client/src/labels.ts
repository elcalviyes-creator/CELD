import type { Role, Status } from './types';

export const ROLE: Record<Role, string> = { Student: 'Estudiante', Faculty: 'Profesor', Staff: 'Personal', Admin: 'Administrador' };
export const STATUS: Record<Status, string> = { Reserved: 'Reservado', CheckedOut: 'Prestado', Returned: 'Devuelto', Cancelled: 'Cancelado' };
export const CONDITION: Record<string, string> = { New: 'Nuevo', Good: 'Bueno', Fair: 'Regular', Damaged: 'Dañado' };
export const CATEGORIES = ['Computadora', 'Tablet', 'Cámara', 'Proyector', 'Calculadora', 'Audio', 'Accesorio', 'Electrónica', 'Otro'];

export const isBorrower = (r?: Role) => r === 'Student' || r === 'Faculty';
export const isStaff = (r?: Role) => r === 'Staff' || r === 'Admin';
export const isActive = (s: Status) => s === 'Reserved' || s === 'CheckedOut';

const fmt = new Intl.DateTimeFormat('es', { dateStyle: 'medium', timeStyle: 'short' });
export const fecha = (utc: string) => fmt.format(new Date(utc.endsWith('Z') ? utc : utc + 'Z'));
