import { useEffect, useRef, useState } from 'react';
import { api } from '../api';
import { Failure, Loading } from '../components/States';
import { handleError, useUi } from '../ui';
import type { Dashboard, Me } from '../types';

function CountUp({ value }: { value: number }) {
  const [n, setN] = useState(0), ref = useRef(0);
  useEffect(() => {
    if (matchMedia('(prefers-reduced-motion: reduce)').matches || value === 0) { setN(value); return; }
    const t0 = performance.now();
    const step = (t: number) => {
      const k = Math.min(Math.max((t - t0) / 900, 0), 1);
      setN(Math.round(value * (1 - Math.pow(1 - k, 3))));
      if (k < 1) ref.current = requestAnimationFrame(step);
    };
    ref.current = requestAnimationFrame(step);
    return () => cancelAnimationFrame(ref.current);
  }, [value]);
  return <>{n}</>;
}

export function Summary({ me }: { me: Me }) {
  const ui = useUi();
  const [d, setD] = useState<Dashboard | null>(null), [error, setError] = useState('');
  const load = () => { setError(''); api.dashboard().then(setD).catch(e => setError(handleError(ui, e))); };
  useEffect(load, []);   // eslint-disable-line react-hooks/exhaustive-deps
  const stats: [string, number][] = d ? [['Equipos', d.totalItems], ['Disponibles', d.availableItems], ['Prestados', d.checkedOutItems],
    ['Reservados', d.reservedItems], ['Mantenimiento', d.maintenanceItems], ['Usuarios', d.totalUsers]] : [];
  return (
    <section className="view">
      <p className="welcome">Hola, {me.displayName}. Control centralizado del inventario y los préstamos del campus.</p>
      {error ? <Failure message={error} onRetry={load} /> : !d ? <Loading /> :
        <div className="stats">
          {stats.map(([k, v], i) => <div key={k} className="stat" style={{ ['--i' as string]: i }}><span>{k}</span><strong aria-label={`${k}: ${v}`}><CountUp value={v} /></strong></div>)}
        </div>}
    </section>
  );
}
