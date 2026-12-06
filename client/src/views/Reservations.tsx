import { useCallback, useEffect, useState } from 'react';
import { api, ApiError } from '../api';
import { Dialog } from '../components/Dialog';
import { Pager } from '../components/Pager';
import { Empty, Failure, Loading, StatusChip } from '../components/States';
import { handleError, useUi } from '../ui';
import { STATUS, fecha, isActive, isBorrower, isStaff } from '../labels';
import type { Me, Page, Reservation, ReservationDetail, Status } from '../types';

type Action = 'cancel' | 'pickup' | 'return';
const ACTION: Record<Action, { label: string; done: string; cls: string }> = {
  cancel: { label: 'Cancelar', done: 'Solicitud cancelada.', cls: 'danger' },
  pickup: { label: 'Registrar entrega', done: 'Entrega registrada.', cls: 'go' },
  return: { label: 'Registrar devolución', done: 'Devolución registrada.', cls: '' },
};

/** Qué acción permite el SRS (BR-RES-003) para este rol y estado. El servidor vuelve a validarlo siempre. */
function allowed(me: Me, s: Status): Action | null {
  if (isBorrower(me.role) && s === 'Reserved') return 'cancel';
  if (isStaff(me.role) && s === 'Reserved') return 'pickup';
  if (isStaff(me.role) && s === 'CheckedOut') return 'return';
  return null;
}

/** UC-003 (mis reservas, historial, cancelar), UC-004 (entrega) y UC-005 (devolución). */
export function Reservations({ me }: { me: Me }) {
  const ui = useUi();
  const [status, setStatus] = useState<Status | ''>('');
  const [page, setPage] = useState(1), [size, setSize] = useState(10);
  const [data, setData] = useState<Page<Reservation> | null>(null);
  const [loading, setLoading] = useState(true), [error, setError] = useState('');
  const [detailId, setDetailId] = useState<number | null>(null);
  const [busy, setBusy] = useState<number | null>(null);
  const staff = isStaff(me.role);

  const load = useCallback(async () => {
    setLoading(true); setError('');
    try {
      const d = await api.reservations({ status: status || undefined, page, pageSize: size });
      if (d.totalPages > 0 && d.page > d.totalPages) { setPage(d.totalPages); return; }
      setData(d);
    } catch (e) { setError(handleError(ui, e)); }
    finally { setLoading(false); }
  }, [status, page, size, ui]);
  useEffect(() => { load(); }, [load]);

  async function act(id: number, a: Action) {
    setBusy(id);
    try { await api[a](id); ui.notify(ACTION[a].done); }
    catch (e) {
      // 409: el estado cambió desde que se mostró la pantalla (acción obsoleta, E6.2)
      ui.notify(e instanceof ApiError && e.status === 409 ? `${e.message} Se actualizó la lista con el estado actual.` : handleError(ui, e), true);
    }
    finally { setBusy(null); await load(); }   // revalidar siempre con el servidor (BR-RES-007, E8.1)
  }

  return (
    <section className="view">
      <div className="card">
        <div className="card-head">
          <div>
            <h2>{staff ? 'Cola de préstamos' : 'Mis solicitudes y préstamos'}</h2>
            <p>{staff ? 'Registra entregas y devoluciones. Filtra por estado.' : 'Tus reservas activas y anteriores, con su historial.'}</p>
          </div>
          <div className="tools">
            <label htmlFor="status-filter" className="inline-label">Estado</label>
            <select id="status-filter" value={status} onChange={e => { setStatus(e.target.value as Status | ''); setPage(1); }}>
              <option value="">Todos</option>
              {(Object.keys(STATUS) as Status[]).map(s => <option key={s} value={s}>{STATUS[s]}</option>)}
            </select>
          </div>
        </div>

        {error ? <Failure message={error} onRetry={load} /> : loading && !data ? <Loading text="Cargando préstamos…" /> :
          data && data.items.length === 0 ? <Empty>{status ? `No hay préstamos con estado "${STATUS[status]}".` : staff ? 'No hay préstamos registrados.' : 'Todavía no tienes solicitudes. Busca un equipo en el catálogo.'}</Empty> :
            <div className="scroll" aria-busy={loading}>
              <table>
                <caption className="sr-only">{staff ? 'Cola de préstamos' : 'Mis préstamos'}</caption>
                <thead><tr><th scope="col">#</th><th scope="col">Equipo</th><th scope="col">Solicitante</th><th scope="col">Estado</th><th scope="col">Creada</th><th scope="col"><span className="sr-only">Acciones</span></th></tr></thead>
                <tbody>
                  {data?.items.map((r, n) => {
                    const a = allowed(me, r.status);
                    return (
                      <tr key={r.id} style={{ ['--i' as string]: n }} className={isActive(r.status) ? '' : 'done'}>
                        <td>{r.id}</td>
                        <td>{r.item}<div className="hint">{r.assetCode}</div></td>
                        <td>{r.student}</td>
                        <td><StatusChip status={r.status} />{!isActive(r.status) && <span className="sr-only"> (finalizada)</span>}</td>
                        <td className="nowrap">{fecha(r.createdAtUtc)}</td>
                        <td className="actions">
                          <button className="secondary sm" onClick={() => setDetailId(r.id)} aria-label={`Ver historial de la reserva ${r.id}`}>Historial</button>
                          {a && <button className={`sm ${ACTION[a].cls}`} disabled={busy === r.id} onClick={() => act(r.id, a)}
                            aria-label={`${ACTION[a].label}: reserva ${r.id}, ${r.item}`}>{busy === r.id ? 'Procesando…' : ACTION[a].label}</button>}
                        </td>
                      </tr>);
                  })}
                </tbody>
              </table>
            </div>}
        {data && !error && <Pager data={data} sizes={[10, 25, 50]} label="préstamos" onPage={setPage} onSize={s => { setSize(s); setPage(1); }} />}
      </div>
      {detailId !== null && <ReservationDialog id={detailId} me={me} onClose={() => setDetailId(null)} onAct={act} />}
    </section>
  );
}

/** FR-RES-007: historial cronológico (evento, fecha y quién lo hizo). */
function ReservationDialog({ id, me, onClose, onAct }: { id: number; me: Me; onClose: () => void; onAct: (id: number, a: Action) => Promise<void> }) {
  const ui = useUi();
  const [r, setR] = useState<ReservationDetail | null>(null), [error, setError] = useState(''), [busy, setBusy] = useState(false);
  const load = useCallback(() => {
    setError('');
    api.reservation(id).then(setR).catch(e => setError(e instanceof ApiError && e.status === 404 ? 'Esta reserva no existe o no tienes acceso a ella.' : handleError(ui, e)));
  }, [id, ui]);
  useEffect(load, [load]);
  const a = r && allowed(me, r.status);

  return (
    <Dialog title={`Reserva #${id}`} onClose={onClose}>
      {error ? <Failure message={error} onRetry={load} /> : !r ? <Loading text="Cargando historial…" /> :
        <div className="detail">
          <dl className="detail-grid">
            <dt>Equipo</dt><dd>{r.item} <span className="hint">({r.assetCode})</span></dd>
            <dt>Solicitante</dt><dd>{r.student}</dd>
            <dt>Estado actual</dt><dd><StatusChip status={r.status} /></dd>
            <dt>Creada</dt><dd>{fecha(r.createdAtUtc)}</dd>
          </dl>
          <h3 className="timeline-title">Historial</h3>
          <ol className="timeline">
            {r.history.map((h, i) => (
              <li key={i}><StatusChip status={h.status} /><span><b>{STATUS[h.status]}</b> por {h.actor}</span><time dateTime={h.atUtc}>{fecha(h.atUtc)}</time></li>
            ))}
          </ol>
          {a && <div className="row">
            <button className={ACTION[a].cls} disabled={busy} onClick={async () => { setBusy(true); await onAct(r.id, a); setBusy(false); load(); }}>
              {busy ? 'Procesando…' : ACTION[a].label}
            </button>
          </div>}
        </div>}
    </Dialog>
  );
}
