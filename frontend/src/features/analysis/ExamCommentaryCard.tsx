// Analiz sayfasında "Değerlendirme ve İyileştirme Önerileri" kartını sınav verisiyle ortak karta bağlar.
import { useCreateCommentaryDraft, useExamCommentary, useSaveExamCommentary } from '../../hooks/useExamCommentary';
import { useTermLock } from '../../hooks/useTermLock';
import { CommentaryCard } from './CommentaryCard';

export const COMMENTARY_AI_NOTE = 'Sınavın toplu istatistikleri (ÖÇ başarıları, soru güçlük ve ayırt edicilik değerleri) ve varsa onaylı soru metinleri Google Gemini\'ye gönderilir. Öğrenci ve öğretim elemanı bilgisi gönderilmez. Ücretsiz katmanda Google verileri model geliştirmede kullanabilir.';

export function ExamCommentaryCard({ examId, courseId }: { examId: string; courseId: string }) {
  const query = useExamCommentary(examId);
  const draft = useCreateCommentaryDraft(examId);
  const save = useSaveExamCommentary(examId);
  const { isLocked } = useTermLock(courseId);
  const state = query.data;
  const commentary = {
    isLoading: query.isLoading,
    isError: query.isError,
    error: query.error,
    refetch: query.refetch,
    data: state
      ? { canEdit: state.canEdit, available: state.examCompleted, locked: isLocked, aiConfigured: state.aiConfigured, aiMessage: state.aiMessage, saved: state.saved }
      : undefined,
  };
  return (
    <CommentaryCard
      title="Değerlendirme ve İyileştirme Önerileri"
      intro="Onayladığınız metin Sınav Başarı Analiz Raporu'na eklenir. Onaylanmamış taslak rapora girmez."
      aiNote={COMMENTARY_AI_NOTE}
      unavailableNote="Değerlendirme yalnızca tamamlanmış sınav için yazılabilir."
      lockedNote="Dönem kilitli olduğu için değerlendirme değiştirilemez."
      commentary={commentary}
      draft={draft}
      save={save}
    />
  );
}
