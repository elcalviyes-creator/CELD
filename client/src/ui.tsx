import { createContext, useContext } from 'react';
import { ApiError, NetworkError } from './api';

export interface Ui {
  notify: (text: string, error?: boolean) => void;
  /** La sesión ya no es válida (401): vuelve al inicio de sesión. */
  authLost: () => void;
}
export const UiContext = createContext<Ui>({ notify: () => {}, authLost: () => {} });
export const useUi = () => useContext(UiContext);

/** Traduce cualquier fallo a un mensaje y avisa si la sesión terminó. */
export function handleError(ui: Ui, e: unknown): string {
  if (e instanceof ApiError && e.status === 401) { ui.authLost(); return 'Tu sesión terminó. Vuelve a iniciar sesión.'; }
  if (e instanceof ApiError || e instanceof NetworkError) return e.message;
  return 'Ocurrió un error inesperado.';
}
