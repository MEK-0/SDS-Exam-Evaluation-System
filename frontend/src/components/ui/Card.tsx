/* Beyaz içerik kartı yüzeyini sunar. */
import type { PropsWithChildren } from 'react';
export function Card({ children, className = '', tourId }: PropsWithChildren<{ className?: string; tourId?: string }>) { return <section data-tour={tourId} className={`rounded-xl border border-slate-200 bg-white shadow-card ${className}`}>{children}</section>; }
