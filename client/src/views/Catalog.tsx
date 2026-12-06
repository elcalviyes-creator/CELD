import { useCallback, useEffect, useState } from 'react';
import { api, ApiError, NetworkError } from '../api';
import { AvailChip, Empty, Failure } from '../components/States';
import { CategoryIcon } from '../components/Icons';
import { Pager } from '../components/Pager';
import { Dialog } from '../components/Dialog';
import { handleError, useUi } from '../ui';
import { isBorrower } from '../labels';
import type { Item, ItemDetail, Me, Page } from '../types';

/** UC-001 (buscar, filtrar, ver detalles) y UC-002 (reservar). Público para visitantes (AC-01). */
export function Catalog({ me, onLoginRequest }: { me: Me | null; onLoginRequest: () => void }) {
  const ui = useUi();
  const [search, setSearch] = useState(''), [query, setQuery] = useState('');
  const [category, setCategory] = useState(''), [categories, setCategories] = useState<string[]>([]);
  const [page, setPage] = useState(1), [size, setSize] = useState(12);
  const [data, setData] = useState<Page<Item> | null>(null);
  const [loading, setLoading] = useState(true), [error, setError] = useState('');
  const [detailId, setDetailId] = useState<number | null>(null);

  useEffect(() => { const t = setTimeout(() => { setQuery(search.trim()); setPage(1); }, 250); return () => clearTimeout(t); }, [search]);
  useEffect(() => { api.categories().then(setCategories).catch(() => setCategories([])); }, []);

  const load = useCallback(async () => {
    setLoading(true); setError('');
    try {
      const d = await api.items({ search: query, category, page, pageSize: size });
      if (d.totalPages > 0 && d.page > d.totalPages) { setPage(d.totalPages); return; }
      setData(d);
    } catch (e) { setError(handleError(ui, e)); setData(null); }
    finally { setLoading(false); }
  }, [query, category, page, size, ui]);
  useEffect(() => { load(); }, [load]);

  async function reserve(item: Item) {
    try {
      await api.reserve(item.id);
      ui.notify(`Solicitud registrada: ${item.name} (${item.assetCode}).`);
      setDetailId(null);
    } catch (e) { ui.notify(handleError(ui, e), true); }
    finally { load(); }   // siempre se vuelve a consultar el estado autoritativo (BR-RES-007, E7.1)
  }

  const borrower = isBorrower(me?.role);
  return (
    <section className="view">
      <div className="card">
        <div className="card-head">
          <div><h2>Catálogo de equipos</h2><p>Consulta la disponibilidad{borrower ? ' y solicita el equipo que necesitas' : ''}.</p></div>
          <div className="tools filters">
            <label className="sr-only" htmlFor="search">Buscar por nombre</label>
            <input id="search" type="search" placeholder="Buscar por nombre…" value={search} onChange={e => setSearch(e.target.value)} />
            <label className="sr-only" htmlFor="category">Categoría</label>
            <select id="category" value={category} onChange={e => { setCategory(e.target.value); setPage(1); }}>
              <option value="">Todas las categorías</option>
              {categories.map(c => <option key={c} value={c}>{c}</option>)}
            </select>
          </div>
        </div>

        {error ? <Failure message={error} onRetry={load} /> :
          <div className="cards" aria-busy={loading}>
            {loading && !data
              ? Array.from({ length: 6 }, (_, i) => <div key={i} className="eq sk" aria-hidden="true"><div className="eq-top" /><div className="eq-body"><i /><i /><i /></div></div>)
              : data && data.items.length === 0
                ? <div style={{ gridColumn: '1/-1' }}><Empty>No hay equipos que coincidan con la búsqueda o la categoría.</Empty></div>
                : data?.items.map((i, n) => (
                  <article key={i.id} className={'eq' + (i.available ? '' : ' off')} style={{ ['--i' as string]: n }}>
                    <div className="eq-top"><span className="eq-code">{i.assetCode}</span><span className="eq-orb"><CategoryIcon category={i.category} /></span></div>
                    <div className="eq-body">
                      <h3 className="eq-name">{i.name}</h3>
                      <div className="eq-cat">{i.category}</div>
                      <div className="eq-foot">
                        <AvailChip available={i.available} />
                        <span className="eq-actions">
                          <button className="secondary sm" onClick={() => setDetailId(i.id)} aria-label={`Ver detalles de ${i.name} ${i.assetCode}`}>Detalles</button>
                          {borrower && i.available && <button className="go sm" onClick={() => reserve(i)} aria-label={`Solicitar ${i.name} ${i.assetCode}`}>Solicitar</button>}
                        </span>
                      </div>
                    </div>
                  </article>))}
          </div>}
        {data && !error && <Pager data={data} sizes={[6, 12, 24, 48]} label="catálogo" onPage={setPage} onSize={s => { setSize(s); setPage(1); }} />}
      </div>

      {detailId !== null && <ItemDetailDialog id={detailId} me={me} onClose={() => setDetailId(null)} onReserve={reserve} onLoginRequest={onLoginRequest} />}
    </section>
  );
}

function ItemDetailDialog({ id, me, onClose, onReserve, onLoginRequest }:
  { id: number; me: Me | null; onClose: () => void; onReserve: (i: Item) => void; onLoginRequest: () => void }) {
  const [item, setItem] = useState<ItemDetail | null>(null), [error, setError] = useState(''), [missing, setMissing] = useState(false);
  const load = useCallback(() => {
    setError(''); setMissing(false); setItem(null);
    api.item(id).then(setItem).catch(e => {
      if (e instanceof ApiError && e.status === 404) setMissing(true);    // E6.1: el equipo ya no existe
      else setError(e instanceof NetworkError || e instanceof ApiError ? e.message : 'No se pudieron cargar los detalles.');
    });
  }, [id]);
  useEffect(load, [load]);

  return (
    <Dialog title={item ? item.name : 'Detalles del equipo'} onClose={onClose}>
      {missing ? <Failure message="Este equipo ya no existe en el catálogo." /> :
        error ? <Failure message={error} onRetry={load} /> :
          !item ? <div className="state" role="status"><span className="spinner" aria-hidden="true" />Cargando detalles…</div> :
            <div className="detail">
              <div className="detail-head">
                <span className="eq-orb big"><CategoryIcon category={item.category} size={30} /></span>
                <dl>
                  <dt>Código de activo</dt><dd>{item.assetCode}</dd>
                  <dt>Categoría</dt><dd>{item.category}</dd>
                  <dt>Estado</dt><dd><AvailChip available={item.available} /></dd>
                </dl>
              </div>
              <p className="detail-desc">{item.description || 'Sin descripción.'}</p>
              <div className="row">
                {me === null
                  ? <button className="go" onClick={() => { onClose(); onLoginRequest(); }}>Inicia sesión para solicitarlo</button>
                  : isBorrower(me.role) && (item.available
                    ? <button className="go" onClick={() => onReserve(item)}>Solicitar este equipo</button>
                    : <p className="hint">Este equipo no está disponible en este momento.</p>)}
                <button className="secondary" onClick={load}>Actualizar</button>
              </div>
            </div>}
    </Dialog>
  );
}
