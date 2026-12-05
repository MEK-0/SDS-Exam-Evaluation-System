// Yeniden yüklemede listeden çıktığı için silinen öğrenci sayılarını bildirir.
import type { ImportPreview } from '../../types/api';

export function RemovalNotice({ preview }: { preview: ImportPreview | undefined }) {
  const ungraded = preview?.removedUngradedStudentCount ?? 0;
  const graded = preview?.removedGradedStudentCount ?? 0;
  if (ungraded === 0 && graded === 0) return null;
  return (
    <div role="status" className="mt-5 rounded-lg border border-amber-200 bg-amber-50 p-3 text-sm text-amber-800">
      {ungraded > 0 && <p>Yeni listede olmayan, notu bulunmayan {ungraded} öğrenci silindi.</p>}
      {graded > 0 && <p>Notu bulunan {graded} öğrenci onayınızla silindi.</p>}
    </div>
  );
}
