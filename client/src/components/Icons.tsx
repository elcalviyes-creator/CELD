import type { ReactNode } from 'react';

const Svg = ({ children, size = 20 }: { children: ReactNode; size?: number }) => (
  <svg className="ic" width={size} height={size} viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth={2}
    strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">{children}</svg>
);

export const IconGrid = () => <Svg><rect x="3" y="3" width="7" height="7" rx="1" /><rect x="14" y="3" width="7" height="7" rx="1" /><rect x="3" y="14" width="7" height="7" rx="1" /><rect x="14" y="14" width="7" height="7" rx="1" /></Svg>;
export const IconCube = () => <Svg><path d="M21 8l-9-5-9 5v8l9 5 9-5z" /><path d="M3 8l9 5 9-5" /><path d="M12 13v8" /></Svg>;
export const IconClip = () => <Svg><path d="M9 3h6v3H9z" /><path d="M7 5H5v16h14V5h-2" /><path d="M9 12h6M9 16h6" /></Svg>;
export const IconBox = () => <Svg><path d="M3 4h18v5H3z" /><path d="M5 9v11h14V9" /><path d="M10 13h4" /></Svg>;

const CAT: Record<string, ReactNode> = {
  'Computadora': <><rect x="4" y="5" width="16" height="11" rx="1.5" /><path d="M2 19h20" /></>,
  'Tablet': <><rect x="6" y="2.5" width="12" height="19" rx="2" /><path d="M11 18.5h2" /></>,
  'Cámara': <><path d="M4 8h3l1.5-2h7L17 8h3v11H4z" /><circle cx="12" cy="13" r="3.5" /></>,
  'Proyector': <><rect x="3" y="8" width="18" height="9" rx="2" /><circle cx="9" cy="12.5" r="2.5" /><path d="M15 11h3M15 14h3" /></>,
  'Audio': <><path d="M4 14v-2a8 8 0 0116 0v2" /><rect x="3" y="14" width="4" height="6" rx="1.5" /><rect x="17" y="14" width="4" height="6" rx="1.5" /></>,
  'Calculadora': <><rect x="5" y="2.5" width="14" height="19" rx="2" /><path d="M8 7h8M8 12h.01M12 12h.01M16 12h.01M8 16h.01M12 16h.01M16 16h.01" /></>,
  'Electrónica': <><rect x="7" y="7" width="10" height="10" rx="1.5" /><path d="M9 3v4M15 3v4M9 17v4M15 17v4M3 9h4M3 15h4M17 9h4M17 15h4" /></>,
  'Accesorio': <><path d="M9 3v5M15 3v5M6 8h12v4a6 6 0 01-12 0z" /><path d="M12 18v3" /></>,
};
export const CategoryIcon = ({ category, size }: { category: string; size?: number }) =>
  <Svg size={size}>{CAT[category] ?? <><path d="M21 8l-9-5-9 5v8l9 5 9-5z" /><path d="M3 8l9 5 9-5" /><path d="M12 13v8" /></>}</Svg>;
