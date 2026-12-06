import { useState, type FormEvent } from 'react';
import { api } from '../api';
import type { Me } from '../types';

export function Login({ onLogin, onBrowse, notice, version }: { onLogin: (m: Me) => void; onBrowse: () => void; notice?: string; version: string }) {
  const [user, setUser] = useState(''), [pass, setPass] = useState('');
  const [busy, setBusy] = useState(false), [error, setError] = useState(notice ?? '');

  async function submit(e: FormEvent) {
    e.preventDefault();
    setBusy(true); setError('');
    try { onLogin(await api.login(user, pass)); }
    catch (err) { setError(err instanceof Error ? err.message : 'No se pudo iniciar sesión.'); setPass(''); }
    finally { setBusy(false); }
  }

  return (
    <main className="login-screen">
      <div className="login-card glass">
        <div className="bar" />
        <form className="login-body" onSubmit={submit}>
          <div className="brand"><div className="mark"><span>C</span></div><div><b>CELD</b><small>Mostrador de Préstamo de Equipos del Campus</small></div></div>
          <h1>Bienvenido</h1>
          <p className="muted">Inicia sesión para solicitar equipos o administrar los préstamos.</p>
          {error && <p className="form-error" role="alert">⚠ {error}</p>}
          <label htmlFor="username">Usuario</label>
          <input id="username" autoComplete="username" placeholder="Tu usuario" value={user} onChange={e => setUser(e.target.value)} required />
          <label htmlFor="password">Contraseña</label>
          <input id="password" type="password" autoComplete="current-password" placeholder="Tu contraseña" value={pass} onChange={e => setPass(e.target.value)} required />
          <button type="submit" className="go" style={{ width: '100%', padding: 12 }} disabled={busy}>{busy ? 'Entrando…' : 'Iniciar sesión'}</button>
          <button type="button" className="secondary" style={{ width: '100%', marginTop: 10 }} onClick={onBrowse}>Ver el catálogo sin iniciar sesión</button>
          <p className="hint ver" style={{ margin: '14px 0 0' }}>Versión: <span className="sha">{version}</span></p>
        </form>
      </div>
    </main>
  );
}
