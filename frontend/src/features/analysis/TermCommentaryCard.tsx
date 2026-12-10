// Dönem Değerlendirme sayfasında "Dönem Değerlendirmesi ve İyileştirme Önerileri" kartını dönem verisiyle ortak karta bağlar.
import { useCreateTermCommentaryDraft, useSaveTermCommentary, useTermCommentary } from '../../hooks/useTermCommentary';
import { CommentaryCard } from './CommentaryCard';

export const TERM_COMMENTARY_AI_NOTE = 'Dönemin toplu istatistikleri (ÖÇ başarıları, bileşen ortalamaları, harf dağılımı, önceki dönem karşılaştırması) Google Gemini\'ye gönderilir. Öğrenci ve öğretim elemanı bilgisi gönderilmez. Ücretsiz katmanda Google verileri model geliştirmede kullanabilir.';

export function TermCommentaryCard({ courseId }: { courseId: string }) {
  const query = useTermCommentary(courseId);
  const draft = useCreateTermCommentaryDraft(courseId);
  const save = useSaveTermCommentary(courseId);
  const state = query.data;
  const commentary = {
    isLoading: query.isLoading,
    isError: query.isError,
    error: query.error,
    refetch: query.refetch,
    data: state
      ? { canEdit: state.canEdit, available: true, locked: state.isFrozen, aiConfigured: state.aiConfigured, aiMessage: state.aiMessage, saved: state.saved }
      : undefined,
  };
  return (
    <CommentaryCard
      title="Dönem Değerlendirmesi ve İyileştirme Önerileri"
      intro="Onayladığınız metin Dönem Değerlendirme Raporu'na eklenir (bölüm başkanının indirdiği PDF dahil). Onaylanmamış taslak rapora girmez."
      aiNote={TERM_COMMENTARY_AI_NOTE}
      unavailableNote=""
      lockedNote="Dönem kapalı ya da arşivlendiği için değerlendirme değiştirilemez."
      commentary={commentary}
      draft={draft}
      save={save}
    />
  );
}
