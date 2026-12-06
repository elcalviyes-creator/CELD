import { useCallback, useEffect, useState, type FormEvent } from 'react';
import { api } from '../api';
import { Pager } from '../components/Pager';
import { AvailChip, Empty, Failure, Loading } from '../components/States';
import { handleError, useUi } from '../ui';
import { CATEGORIES, CONDITION } from '../labels';
import type { InventoryItem, ItemWrite, Page } from '../types';

const EMPTY: ItemWrite = { assetCode: '', name: '', category: 'Computadora', description: '', brand: '', model: '', serialNumber: '',
  location: 'Mostrador de Préstamos del Campus', condition: 'Good', inMaintenance: false };

/** Extra fuera del SRS (ver docs/adr/ADR-005): administración de equipos para el personal. */
export function Inventory() {
  const ui = useUi();
  const [page, setPage] = useState(1), [size, setSize] = useState(10);
  const [data, setData] = useState<Page<InventoryItem> | null>(null);
  const [loading, setLoading] = useState(true), [error, setError] = useState('');
  const [form, setForm] = useState<ItemWrite | null>(null), [editId, setEditId] = useState<number | null>(null);

  const load = useCallback(async () => {
    setLoading(true); setError('');
    try {
      const d = await api.inventory({ page, pageSize: size });
      if (d.totalPages > 0 && d.page > d.totalPages) { setPage(d.totalPages); return; }
      setData(d);
    } catch (e) { setError(handleError(ui, e)); }
    finally { setLoading(false); }
  }, [page, size, ui]);
  useEffect(() => { load(); }, [load]);

  const set = <K extends keyof ItemWrite>(k: K, v: ItemWrite[K]) => setForm(f => f && { ...f, [k]: v });

  async function save(e: FormEvent) {
    e.preventDefault();
    if (!form) return;
    try {
      if (editId) await api.updateItem(editId, form); else await api.createItem(form);
      ui.notify(editId ? 'Equipo actualizado.' : 'Equipo añadido al inventario.');
      setForm(null); setEditId(null);
    } catch (err) { ui.notify(handleError(ui, err), true); }
    finally { load(); }
  }

  async function remove(i: InventoryItem) {
    if (!confirm(`¿Eliminar ${i.name} (${i.assetCode})? Los equipos con historial de préstamos no se pueden eliminar.`)) return;
    try { await api.deleteItem(i.id); ui.notify('Equipo eliminado.'); }
    catch (err) { ui.notify(handleError(ui, err), true); }
    finally { load(); }
  }

  return (
    <section className="view">
      <div className="card">
        <div className="card-head">
          <div><h2>Administración del inventario</h2><p>Cada unidad se registra individualmente mediante su código de activo.</p></div>
          <button className="go" onClick={() => { setForm({ ...EMPTY }); setEditId(null); }}>+ Añadir equipo</button>
        </div>

        {form && (
          <form id="itemForm" onSubmit={save} aria-label={editId ? 'Editar equipo' : 'Nuevo equipo'}>
            <div className="formgrid">
              <div><label htmlFor="assetCode">Código de activo *</label><input id="assetCode" required maxLength={40} value={form.assetCode} onChange={e => set('assetCode', e.target.value)} placeholder="LAP-003" autoFocus /></div>
              <div><label htmlFor="itemName">Nombre *</label><input id="itemName" required maxLength={120} value={form.name} onChange={e => set('name', e.target.value)} placeholder="Laptop Dell 14" /></div>
              <div><label htmlFor="cat">Categoría *</label><select id="cat" value={form.category} onChange={e => set('category', e.target.value)}>{CATEGORIES.map(c => <option key={c}>{c}</option>)}</select></div>
              <div><label htmlFor="cond">Condición</label><select id="cond" value={form.condition} onChange={e => set('condition', e.target.value)}>{Object.entries(CONDITION).map(([v, l]) => <option key={v} value={v}>{l}</option>)}</select></div>
              <div><label htmlFor="brand">Marca</label><input id="brand" value={form.brand} onChange={e => set('brand', e.target.value)} /></div>
              <div><label htmlFor="model">Modelo</label><input id="model" value={form.model} onChange={e => set('model', e.target.value)} /></div>
              <div><label htmlFor="serial">Número de serie</label><input id="serial" maxLength={100} value={form.serialNumber} onChange={e => set('serialNumber', e.target.value)} /></div>
              <div><label htmlFor="loc">Ubicación</label><input id="loc" value={form.location} onChange={e => set('location', e.target.value)} /></div>
              <div className="wide"><label htmlFor="desc">Descripción</label><input id="desc" value={form.description} onChange={e => set('description', e.target.value)} /></div>
              <div className="wide"><label className="check"><input type="checkbox" checked={form.inMaintenance} onChange={e => set('inMaintenance', e.target.checked)} /> En mantenimiento / no disponible</label></div>
            </div>
            <div className="row"><button type="submit" className="go">Guardar equipo</button><button type="button" className="secondary" onClick={() => setForm(null)}>Cancelar</button></div>
          </form>
        )}

        {error ? <Failure message={error} onRetry={load} /> : loading && !data ? <Loading /> :
          data && data.items.length === 0 ? <Empty>El inventario está vacío.</Empty> :
            <div className="scroll" aria-busy={loading}>
              <table>
                <caption className="sr-only">Inventario</caption>
                <thead><tr><th scope="col">Activo</th><th scope="col">Equipo</th><th scope="col">Marca / modelo</th><th scope="col">Serie</th><th scope="col">Condición</th><th scope="col">Ubicación</th><th scope="col">Estado</th><th scope="col"><span className="sr-only">Acciones</span></th></tr></thead>
                <tbody>
                  {data?.items.map((i, n) => (
                    <tr key={i.id} style={{ ['--i' as string]: n }}>
                      <td>{i.assetCode}</td><td>{i.name}<div className="hint">{i.category}</div></td><td>{i.brand} {i.model}</td><td>{i.serialNumber}</td>
                      <td>{CONDITION[i.condition] ?? i.condition}</td><td>{i.location}</td>
                      <td><AvailChip available={i.available} maintenance={i.inMaintenance} /></td>
                      <td className="actions">
                        <button className="secondary sm" onClick={() => { const { id: _id, available: _a, ...rest } = i; setForm(rest); setEditId(i.id); }} aria-label={`Editar ${i.assetCode}`}>Editar</button>
                        <button className="danger sm" onClick={() => remove(i)} aria-label={`Eliminar ${i.assetCode}`}>Eliminar</button>
                      </td>
                    </tr>))}
                </tbody>
              </table>
            </div>}
        {data && !error && <Pager data={data} sizes={[10, 25, 50]} label="inventario" onPage={setPage} onSize={s => { setSize(s); setPage(1); }} />}
      </div>
    </section>
  );
}
