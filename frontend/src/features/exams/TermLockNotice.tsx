// Kapalı ya da arşivlenmiş dönemde hangi işlemlerin yapılabileceğini kısaca açıklar.
import { Lock } from 'lucide-react';
import { useTermLock, type TermLock } from '../../hooks/useTermLock';

const MESSAGES: Record<Exclude<TermLock, 'open'>, string> = {
  closed: 'Dönem kapalı: yalnız tamamlanmış sınavda gerekçeli not düzeltmesi, bonus, soru puanı düzeltmesi ve geri alma yapılabilir.',
  archived: 'Dönem arşivlenmiş: sınav ve not bilgileri değiştirilemez.',
  locked: 'Dönem kapalı ya da arşivlenmiş: kapalı dönemde yalnız tamamlanmış sınavda gerekçeli not düzeltmesi yapılabilir, arşivde değişiklik yapılamaz.',
};

export function TermLockNotice({ courseId }: { courseId: string }) {
  const { lock } = useTermLock(courseId);
  if (lock === 'open') return null;
  return (
    <p role="status" className="mb-6 flex items-start gap-2 rounded-lg border border-amber-200 bg-amber-50 p-3 text-sm text-amber-800">
      <Lock size={16} className="mt-0.5 shrink-0" />
      <span>{MESSAGES[lock]}</span>
    </p>
  );
}
