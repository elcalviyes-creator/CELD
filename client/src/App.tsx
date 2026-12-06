import { useCallback, useEffect, useMemo, useRef, useState, type ReactNode } from 'react';
import { api } from './api';
import { Backdrop } from './components/Backdrop';
import { IconBox, IconClip, IconCube, IconGrid } from './components/Icons';
import { Loading } from './components/States';
import { ROLE, isStaff } from './labels';
import { UiContext, type Ui } from './ui';
import { Catalog } from './views/Catalog';
import { Inventory } from './views/Inventory';
import { Login } from './views/Login';
import { Reservations } from './views/Reservations';
import { Summary } from './views/Summary';
import type { Me } from './types';

type View = 'summary' | 'catalog' | 'loans' | 'inventory';

/** Navegación según el rol (FR-AUT-003). La interfaz no es la frontera de seguridad: el servidor valida todo. */
function viewsFor(me: Me | null): [View, string, ReactNode][] {
  if (!me) return [['catalog', 'Catálogo', <IconCube />]];
  if (isStaff(me.role)) return [['summary', 'Resumen', <IconGrid />], ['catalog', 'Catálogo', <IconCube />], ['loans', 'Préstamos', <IconClip />], ['inventory', 'Inventario', <IconBox />]];
  return [['catalog', 'Catálogo', <IconCube />], ['loans', 'Mis préstamos', <IconClip />]];
}

export default function App() {
  const [me, setMe] = useState<Me | null | undefined>(undefined);
  const [view, setView] = useState<View>('catalog');
  const [showLogin, setShowLogin] = useState(false);
  const [loginNotice, setLoginNotice] = useState<string>();
  const [toast, setToast] = useState<{ text: string; error: boolean; key: number } | null>(null);
  const [version, setVersion] = useState('…');
  const timer = useRef<number>();

  const notify = useCallback((text: string, error = false) => {
    setToast({ text, error, key: Date.now() });
    clearTimeout(timer.current);
    timer.current = window.setTimeout(() => setToast(null), error ? 6000 : 3500);
  }, []);
  const authLost = useCallback(() => { setMe(null); setLoginNotice('Tu sesión terminó. Vuelve a iniciar sesión.'); setShowLogin(true); }, []);
  const ui = useMemo<Ui>(() => ({ notify, authLost }), [notify, authLost]);

  useEffect(() => {
    api.me().then(setMe).catch(() => setMe(null));
    api.version().then(v => setVersion(v.sha && v.sha !== 'desconocido' ? v.sha.slice(0, 7) : 'local')).catch(() => setVersion('local'));
  }, []);

  const views = viewsFor(me ?? null);
  useEffect(() => { if (!views.some(v => v[0] === view)) setView(views[0][0]); }, [me]);   // eslint-disable-line react-hooks/exhaustive-deps

  function onLogin(m: Me) {
    setMe(m); setShowLogin(false); setLoginNotice(undefined);
    setView(isStaff(m.role) ? 'summary' : 'catalog');
    notify(`Sesión iniciada como ${m.displayName}.`);
  }
  async function logout() {
    try { await api.logout(); } catch { /* aunque falle la red, se limpia la sesión local */ }
    setMe(null); setView('catalog'); notify('Sesión cerrada.');
  }

  const title = views.find(v => v[0] === view)?.[1] ?? 'Catálogo';

  return (
    <UiContext.Provider value={ui}>
      <Backdrop />
      {toast && <div id="msg" key={toast.key} role={toast.error ? 'alert' : 'status'} className={toast.error ? 'err' : ''} style={{ display: 'block' }}>{toast.text}</div>}

      {me === undefined ? <main className="login-screen"><Loading /></main> :
        showLogin && !me ? <Login onLogin={onLogin} onBrowse={() => setShowLogin(false)} notice={loginNotice} version={version} /> :
          <div className="shell">
            <a href="#contenido" className="skip">Saltar al contenido</a>
            <aside className="rail glass">
              <div className="brand"><div className="mark"><span>C</span></div><div><b>CELD</b><small>Préstamo de equipos</small></div></div>
              <nav aria-label="Navegación principal">
                {views.map(([id, label, ic]) => (
                  <button key={id} className={'nav-item' + (id === view ? ' active' : '')} aria-current={id === view ? 'page' : undefined} onClick={() => setView(id)}>
                    <span className="orb">{ic}</span><span className="lbl">{label}</span>
                  </button>))}
              </nav>
              <p className="hint ver rail-ver">Versión <span className="sha">{version}</span></p>
            </aside>
            <div className="main">
              <header className="topbar glass">
                <div><div className="crumb">CELD</div><h1>{title}</h1></div>
                <div className="user">
                  {me ? <>
                    <div className="avatar" aria-hidden="true">{me.displayName.trim().charAt(0).toUpperCase()}</div>
                    <div className="who"><b>{me.displayName}</b><span>{ROLE[me.role] ?? me.role}</span></div>
                    <span className="sr-only">Rol: {ROLE[me.role] ?? me.role}</span>
                    <button className="secondary sm" onClick={logout}>Salir</button>
                  </> : <>
                    <span className="who-anon">Visitante</span>
                    <button className="go sm" onClick={() => setShowLogin(true)}>Iniciar sesión</button>
                  </>}
                </div>
              </header>
              <main className="content" id="contenido" tabIndex={-1}>
                {view === 'catalog' && <Catalog me={me} onLoginRequest={() => setShowLogin(true)} />}
                {view === 'loans' && me && <Reservations key={me.role} me={me} />}
                {view === 'summary' && me && <Summary me={me} />}
                {view === 'inventory' && me && <Inventory />}
              </main>
            </div>
          </div>}
    </UiContext.Provider>
  );
}
