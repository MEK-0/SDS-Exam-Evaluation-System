// Yatay kaydırılabilir sekme çubuğunu sunar (ana ve alt sekme görünümü).
interface TabItem { value: string; label: string; }
interface TabsProps { items: TabItem[]; value: string; onChange: (value: string) => void; label: string; variant?: 'main' | 'sub'; }

export function Tabs({ items, value, onChange, label, variant = 'main' }: TabsProps) {
  const container = variant === 'main' ? 'rounded-xl border border-slate-200 bg-slate-100 p-1' : 'gap-2';
  return (
    <div className="overflow-x-auto">
      <div role="tablist" aria-label={label} className={`flex min-w-max ${container}`}>
        {items.map(item => {
          const selected = item.value === value;
          const base = variant === 'main' ? 'flex-1 rounded-lg px-5 py-2.5' : 'rounded-lg border px-4 py-2';
          const tone = selected
            ? variant === 'main' ? 'bg-white text-ink shadow-sm' : 'border-brand-500 bg-brand-500 text-slate-900'
            : variant === 'main' ? 'text-slate-600 hover:bg-white/60' : 'border-slate-200 bg-slate-50 text-slate-700 hover:border-brand-500';
          return (
            <button key={item.value} role="tab" data-tour={`tab-${item.value}`} aria-selected={selected} onClick={() => onChange(item.value)} className={`whitespace-nowrap text-sm font-semibold ${base} ${tone}`}>
              {item.label}
            </button>
          );
        })}
      </div>
    </div>
  );
}
