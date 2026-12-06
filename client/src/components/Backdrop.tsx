import { useEffect, useRef } from 'react';

/** Escenario Frutiger Aero: burbujas que flotan y suben, colinas, parallax y ondas en los botones. */
export function Backdrop() {
  const ref = useRef<HTMLDivElement>(null);
  useEffect(() => {
    if (matchMedia('(prefers-reduced-motion: reduce)').matches) return;
    const cont = ref.current!;
    for (let i = 0; i < 9; i++) {
      const b = document.createElement('div'), s = 14 + Math.random() * 46;
      b.className = 'bubble rise';
      b.style.cssText = `width:${s}px;height:${s}px;left:${Math.random() * 100}%;--d:${14 + Math.random() * 14}s;--dl:${-Math.random() * 20}s`;
      cont.appendChild(b);
    }
    const move = (e: PointerEvent) => {
      const x = e.clientX / innerWidth - .5, y = e.clientY / innerHeight - .5;
      cont.style.transform = `translate(${(x * -26).toFixed(1)}px,${(y * -20).toFixed(1)}px)`;
    };
    const ripple = (e: PointerEvent) => {
      const b = (e.target as HTMLElement).closest('button');
      if (!b || b.disabled || b.classList.contains('nav-item')) return;
      const r = b.getBoundingClientRect(), d = Math.max(r.width, r.height), o = document.createElement('span');
      o.className = 'ripple';
      o.style.cssText = `width:${d}px;height:${d}px;left:${e.clientX - r.left - d / 2}px;top:${e.clientY - r.top - d / 2}px`;
      b.appendChild(o); setTimeout(() => o.remove(), 700);
    };
    addEventListener('pointermove', move);
    document.addEventListener('pointerdown', ripple);
    return () => { removeEventListener('pointermove', move); document.removeEventListener('pointerdown', ripple); cont.querySelectorAll('.rise').forEach(n => n.remove()); };
  }, []);
  return (
    <>
      <div className="bubbles" ref={ref} aria-hidden="true">{Array.from({ length: 7 }, (_, i) => <div key={i} className="bubble" />)}</div>
      <div className="hills" aria-hidden="true" />
    </>
  );
}
