import type { Page } from '../types';

/** Números de página con "…" (1 … 4 5 6 … 20). */
function pageList(p: number, t: number): (number | '…')[] {
  if (t <= 7) return Array.from({ length: t }, (_, i) => i + 1);
  const s = new Set([1, t, p - 1, p, p + 1]);
  if (p <= 3) [2, 3, 4].forEach(x => s.add(x));
  if (p >= t - 2) [t - 1, t - 2, t - 3].forEach(x => s.add(x));
  const a = [...s].filter(x => x >= 1 && x <= t).sort((x, y) => x - y);
  const out: (number | '…')[] = [];
  a.forEach((n, i) => { if (i && n - a[i - 1] > 1) out.push('…'); out.push(n); });
  return out;
}

interface Props { data: Page<unknown>; sizes: number[]; onPage: (p: number) => void; onSize: (s: number) => void; label: string }

export function Pager({ data, sizes, onPage, onSize, label }: Props) {
  const { page, pageSize, totalCount, totalPages } = data;
  if (!totalCount) return null;
  const from = (page - 1) * pageSize + 1, to = Math.min(page * pageSize, totalCount);
  return (
    <nav className="pager" aria-label={`Paginación de ${label}`}>
      <div aria-live="polite">Mostrando <b>{from}–{to}</b> de <b>{totalCount}</b></div>
      <div className="pager-nav">
        <button className="pg" disabled={page <= 1} aria-label="Página anterior" onClick={() => onPage(page - 1)}>‹</button>
        {pageList(page, totalPages).map((n, i) => n === '…'
          ? <span key={'g' + i} className="gap" aria-hidden="true">…</span>
          : <button key={n} className={'pg' + (n === page ? ' cur' : '')} aria-current={n === page ? 'page' : undefined}
              aria-label={`Página ${n}`} onClick={() => onPage(n)}>{n}</button>)}
        <button className="pg" disabled={page >= totalPages} aria-label="Página siguiente" onClick={() => onPage(page + 1)}>›</button>
      </div>
      <label className="pager-size">Por página
        <select value={pageSize} onChange={e => onSize(+e.target.value)}>
          {sizes.map(n => <option key={n} value={n}>{n}</option>)}
        </select>
      </label>
    </nav>
  );
}
