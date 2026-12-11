/* Üst bardaki "?" menüsü: sayfa turunu, karşılama turunu başlatır ve turları yeniden etkinleştirir. */
import { CircleHelp } from 'lucide-react';
import { useEffect, useRef, useState } from 'react';
import { useTourControls } from './TourProvider';

const ITEM = 'block w-full px-3 py-2 text-left text-sm text-slate-700 hover:bg-slate-50';

export function TourHelpMenu() {
  const tour = useTourControls();
  const [open, setOpen] = useState(false);
  const containerRef = useRef<HTMLDivElement>(null);

  useEffect(() => {
    if (!open) return undefined;
    const close = (event: MouseEvent) => {
      if (!containerRef.current?.contains(event.target as Node)) setOpen(false);
    };
    document.addEventListener('mousedown', close);
    return () => document.removeEventListener('mousedown', close);
  }, [open]);

  if (!tour.available) return null;

  const run = (action: () => void) => () => {
    setOpen(false);
    action();
  };

  return (
    <div className="relative" ref={containerRef}>
      <button
        type="button"
        data-tour="help-button"
        className="rounded-lg p-2 text-slate-500 hover:bg-slate-100"
        aria-label="Yardım ve turlar"
        aria-haspopup="menu"
        aria-expanded={open}
        onClick={() => setOpen(current => !current)}
      >
        <CircleHelp size={20} />
      </button>
      {open ? (
        <div role="menu" className="absolute right-0 top-full z-30 mt-1 w-60 rounded-lg border border-slate-200 bg-white py-1 shadow-lg">
          {tour.hasPageTour ? <button role="menuitem" className={ITEM} onClick={run(tour.startPageTour)}>Bu sayfanın turunu başlat</button> : null}
          {tour.hasWelcomeTour ? <button role="menuitem" className={ITEM} onClick={run(tour.startWelcomeTour)}>Karşılama turunu başlat</button> : null}
          <button role="menuitem" className={ITEM} onClick={run(tour.reenableTours)}>Turları yeniden etkinleştir</button>
        </div>
      ) : null}
    </div>
  );
}
