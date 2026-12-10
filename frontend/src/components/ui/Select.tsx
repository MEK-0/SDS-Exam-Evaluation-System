/* Form seçim alanını ve etiketini sunar. */
import type { SelectHTMLAttributes } from 'react';
export function Select({ label, children, ...props }: SelectHTMLAttributes<HTMLSelectElement> & { label: string }) { return <label className="grid min-w-0 gap-1.5 text-sm font-medium text-slate-700"><span className="truncate whitespace-nowrap">{label}</span><select className="h-11 w-full min-w-0 truncate rounded-md border border-slate-300 bg-white px-3 outline-none focus:border-brand-500 focus:ring-2 focus:ring-brand-100" {...props}>{children}</select></label>; }
