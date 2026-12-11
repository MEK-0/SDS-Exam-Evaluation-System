// Ders sayfasında bir sınav bileşeninin kartını ve sınav işlemleri menüsünü sunar.
import { ChevronDown, type LucideIcon } from 'lucide-react';
import { Card } from '../../components/ui/Card';
import type { Exam } from '../../types/api';

interface ExamTypeCardProps {
  label: string;
  icon: LucideIcon;
  tone: string;
  exams: Exam[];
  isMenuOpen: boolean;
  newDisabled?: boolean;
  canEdit?: boolean;
  groupNote?: string | null;
  tourId?: string;
  onToggleMenu: () => void;
  onNew: () => void;
  onEdit: () => void;
  onAnalysis: () => void;
}

const MENU_ITEM = 'px-3 py-2 text-left text-sm hover:bg-slate-50 disabled:cursor-not-allowed disabled:text-slate-300';

export function ExamTypeCard({ label, icon: Icon, tone, exams, isMenuOpen, newDisabled = false, canEdit = true, groupNote = null, tourId, onToggleMenu, onNew, onEdit, onAnalysis }: ExamTypeCardProps) {
  const hasCompleted = exams.some(item => item.status === 'Completed');
  return (
    <Card tourId={tourId} className={`min-h-[185px] border-t-4 p-6 ${exams.length ? 'border-t-brand-500' : 'border-t-transparent'}`}>
      <div className="flex h-full flex-col items-center justify-between text-center">
        <span className={`grid h-14 w-14 place-items-center rounded-xl ${tone}`}><Icon size={29} strokeWidth={1.8} /></span>
        <div>
          <h2 className="mt-4 text-base font-semibold text-ink">{label}</h2>
          <p className="mt-1 text-xs text-slate-400">{exams.length ? `${exams.length} sınav kaydı` : 'Henüz sınav oluşturulmadı'}</p>
          {groupNote ? <p className="mt-1 text-xs font-medium text-brand-700">{groupNote}</p> : null}
        </div>
        <div className="relative mt-3">
          <button className="inline-flex items-center gap-1 text-sm font-medium text-ink hover:text-brand-700" aria-haspopup="menu" aria-expanded={isMenuOpen} onClick={onToggleMenu}>
            Sınav işlemleri<ChevronDown size={16} />
          </button>
          {isMenuOpen && (
            <div role="menu" className="absolute left-1/2 top-full z-10 mt-1 grid w-48 -translate-x-1/2 rounded-lg border border-slate-200 bg-white py-1 text-left shadow-lg">
              {canEdit && <button role="menuitem" disabled={newDisabled} className={MENU_ITEM} onClick={onNew}>Yeni Sınav Girişi</button>}
              {canEdit && <button role="menuitem" disabled={!exams.length} className={MENU_ITEM} onClick={onEdit}>Sınavı Düzenle</button>}
              <button role="menuitem" disabled={!hasCompleted} className={MENU_ITEM} onClick={onAnalysis}>Analiz</button>
            </div>
          )}
        </div>
      </div>
    </Card>
  );
}
