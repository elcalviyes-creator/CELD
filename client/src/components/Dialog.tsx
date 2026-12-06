import { useEffect, useRef, type ReactNode } from 'react';

/** Panel modal accesible: usa <dialog> nativo (foco atrapado, Esc cierra). */
export function Dialog({ title, onClose, children }: { title: string; onClose: () => void; children: ReactNode }) {
  const ref = useRef<HTMLDialogElement>(null);
  useEffect(() => {
    const d = ref.current;
    if (d && !d.open) d.showModal();
    return () => d?.close();
  }, []);
  return (
    <dialog ref={ref} className="dialog" aria-labelledby="dialog-title" onCancel={e => { e.preventDefault(); onClose(); }}
      onClick={e => { if (e.target === ref.current) onClose(); }}>
      <div className="dialog-card">
        <header className="dialog-head">
          <h2 id="dialog-title">{title}</h2>
          <button className="secondary sm" onClick={onClose} aria-label="Cerrar">✕</button>
        </header>
        <div className="dialog-body">{children}</div>
      </div>
    </dialog>
  );
}
