import type { ReactNode } from 'react';
import type { Status } from '../types';
import { STATUS } from '../labels';

/** Estados de carga, vacío y error (FR-ERR-002): siempre con texto, no solo color (NFR-USAB-001). */
export const Loading = ({ text = 'Cargando…' }: { text?: string }) =>
  <div className="state" role="status"><span className="spinner" aria-hidden="true" />{text}</div>;

export const Empty = ({ children }: { children: ReactNode }) => <div className="empty" role="status">{children}</div>;

export const Failure = ({ message, onRetry }: { message: string; onRetry?: () => void }) => (
  <div className="state failure" role="alert">
    <span>⚠ {message}</span>
    {onRetry && <button className="secondary sm" onClick={onRetry}>Reintentar</button>}
  </div>
);

export const StatusChip = ({ status }: { status: Status }) =>
  <span className={`status st-${status}`}>{STATUS[status] ?? status}</span>;

export const AvailChip = ({ available, maintenance }: { available: boolean; maintenance?: boolean }) =>
  <span className={'status ' + (available ? 'available' : 'unavailable')}>{maintenance ? 'Mantenimiento' : available ? 'Disponible' : 'No disponible'}</span>;
