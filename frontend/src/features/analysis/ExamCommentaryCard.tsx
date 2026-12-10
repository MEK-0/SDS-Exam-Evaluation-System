// Analiz sayfasında "Değerlendirme ve İyileştirme Önerileri" kartını sunar: yapay zekâ taslağı ya da elle yazı, düzenleme ve onayla-kaydet akışı.
import { Pencil, RefreshCw, Sparkles } from 'lucide-react';
import { useState } from 'react';
import { Badge } from '../../components/ui/Badge';
import { Button } from '../../components/ui/Button';
import { Card } from '../../components/ui/Card';
import { Modal } from '../../components/ui/Modal';
import { LoadingState } from '../../components/ui/State';
import { useCreateCommentaryDraft, useExamCommentary, useSaveExamCommentary } from '../../hooks/useExamCommentary';
import { useTermLock } from '../../hooks/useTermLock';
import { authStore } from '../../services/authStore';
import type { CommentarySource, ExamCommentary } from '../../types/api';
import { hasAiConsent, saveAiConsent } from '../exams/aiSuggestions';

export const COMMENTARY_AI_NOTE = 'Sınavın toplu istatistikleri (ÖÇ başarıları, soru güçlük ve ayırt edicilik değerleri) ve varsa onaylı soru metinleri Google Gemini\'ye gönderilir. Öğrenci ve öğretim elemanı bilgisi gönderilmez. Ücretsiz katmanda Google verileri model geliştirmede kullanabilir.';
const MAXIMUM_LENGTH = 8000;

interface EditorState { text: string; draftId: string | null; fromDraft: boolean; }

export function ExamCommentaryCard({ examId, courseId }: { examId: string; courseId: string }) {
  const commentary = useExamCommentary(examId);
  const draft = useCreateCommentaryDraft(examId);
  const save = useSaveExamCommentary(examId);
  const { isLocked } = useTermLock(courseId);
  const [editor, setEditor] = useState<EditorState | null>(null);
  const [askConsent, setAskConsent] = useState(false);
  const userId = authStore.getUser()?.id;

  if (commentary.isLoading) return <Card className="p-5"><LoadingState label="Değerlendirme yükleniyor..." /></Card>;
  if (commentary.isError || !commentary.data) {
    return (
      <Card className="p-5">
        <h2 className="text-base font-bold text-ink">Değerlendirme ve İyileştirme Önerileri</h2>
        <p role="alert" className="mt-3 rounded-lg border border-red-100 bg-red-50 p-3 text-sm text-red-700">{commentary.error instanceof Error ? commentary.error.message : 'Değerlendirme alınamadı.'}</p>
        <Button className="mt-3" variant="secondary" onClick={() => void commentary.refetch()}><RefreshCw size={16} /> Tekrar Dene</Button>
      </Card>
    );
  }

  const state = commentary.data;
  const canWrite = state.canEdit && state.examCompleted && !isLocked;
  const pending = draft.isPending;
  const aiDisabled = !canWrite || !state.aiConfigured || pending;

  const startDraft = () => {
    save.reset();
    draft.mutate(undefined, { onSuccess: result => setEditor({ text: result.text, draftId: result.draftId, fromDraft: true }) });
  };

  const clickDraft = () => {
    if (aiDisabled) return;
    if (hasAiConsent(userId)) startDraft();
    else setAskConsent(true);
  };

  const confirmConsent = () => {
    saveAiConsent(userId);
    setAskConsent(false);
    startDraft();
  };

  const submit = () => {
    if (!editor) return;
    save.mutate({ text: editor.text, draftId: editor.draftId }, { onSuccess: () => setEditor(null) });
  };

  const startManual = (existing: ExamCommentary | null) => {
    draft.reset();
    save.reset();
    setEditor({ text: existing?.text ?? '', draftId: null, fromDraft: false });
  };

  const cancel = () => {
    draft.reset();
    save.reset();
    setEditor(null);
  };

  return (
    <Card className="p-5">
      <h2 className="text-base font-bold text-ink">Değerlendirme ve İyileştirme Önerileri</h2>
      <p className="mt-1 text-sm text-slate-500">Onayladığınız metin Sınav Başarı Analiz Raporu'na eklenir. Onaylanmamış taslak rapora girmez.</p>
      {!state.examCompleted ? <p role="status" className="mt-3 text-sm text-slate-600">Değerlendirme yalnızca tamamlanmış sınav için yazılabilir.</p> : null}
      {state.examCompleted && isLocked ? <p role="status" className="mt-3 rounded-lg border border-amber-200 bg-amber-50 p-3 text-sm text-amber-800">Dönem kilitli olduğu için değerlendirme değiştirilemez.</p> : null}
      {editor ? (
        <div className="mt-4 grid gap-3">
          {editor.fromDraft ? <p role="status" className="rounded-lg border border-amber-200 bg-amber-50 p-3 text-sm text-amber-900">Bu metin yapay zekâ taslağıdır. İnceleyip düzenleyin; "Onayla ve Kaydet" demeden rapora girmez. Sayıları analiz tablolarıyla karşılaştırın.</p> : null}
          <label className="grid gap-2 text-sm font-semibold text-ink">
            Değerlendirme metni
            <textarea
              rows={12}
              maxLength={MAXIMUM_LENGTH}
              value={editor.text}
              onChange={event => setEditor({ ...editor, text: event.target.value })}
              className="rounded-md border border-slate-300 bg-white p-3 font-normal outline-none focus:border-brand-500 focus:ring-2 focus:ring-brand-100"
            />
          </label>
          {save.isError ? <p role="alert" className="rounded-lg border border-red-100 bg-red-50 p-3 text-sm text-red-700">{save.error.message}</p> : null}
          <div className="flex flex-wrap justify-end gap-3">
            <Button type="button" variant="ghost" onClick={cancel} disabled={save.isPending}>Vazgeç</Button>
            <Button type="button" onClick={submit} disabled={save.isPending || editor.text.trim().length === 0}>{save.isPending ? 'Kaydediliyor...' : 'Onayla ve Kaydet'}</Button>
          </div>
        </div>
      ) : (
        <>
          {state.saved ? <SavedCommentary saved={state.saved} /> : null}
          {!state.saved && state.examCompleted ? <p className="mt-3 text-sm text-slate-500">Henüz onaylanmış bir değerlendirme yok; rapora eklenmez.</p> : null}
          {canWrite ? (
            <div className="mt-4 grid gap-2 print:hidden">
              <div className="flex flex-wrap items-center gap-3">
                <Button type="button" variant="secondary" onClick={clickDraft} disabled={aiDisabled}>
                  <Sparkles size={16} className="mr-2" />
                  {pending ? 'Taslak hazırlanıyor...' : 'Yapay Zekâ ile Taslak Oluştur'}
                </Button>
                <Button type="button" variant="secondary" onClick={() => startManual(state.saved)} disabled={pending}>
                  <Pencil size={16} className="mr-2" />
                  {state.saved ? 'Düzenle' : 'Kendim Yazacağım'}
                </Button>
                {!state.aiConfigured && state.aiMessage ? <span className="text-sm text-slate-600">{state.aiMessage} Değerlendirmeyi elle yazabilirsiniz.</span> : null}
              </div>
              <p className="text-xs text-slate-500">{COMMENTARY_AI_NOTE}</p>
              {draft.isError ? <p role="alert" className="rounded-lg border border-red-100 bg-red-50 p-3 text-sm text-red-700">{draft.error.message} Değerlendirmeyi elle yazabilirsiniz.</p> : null}
            </div>
          ) : null}
        </>
      )}
      <Modal open={askConsent} title="Yapay zekâ kullanımı" onClose={() => setAskConsent(false)}>
        <p className="text-sm text-slate-600">{COMMENTARY_AI_NOTE}</p>
        <p className="mt-2 text-sm text-slate-600">Taslak yalnızca bir öneridir; siz onaylamadan kaydedilmez ve rapora girmez.</p>
        <div className="mt-5 flex flex-wrap justify-end gap-3">
          <Button type="button" variant="ghost" onClick={() => setAskConsent(false)}>Vazgeç</Button>
          <Button type="button" onClick={confirmConsent}>Onayla ve Taslak Oluştur</Button>
        </div>
      </Modal>
    </Card>
  );
}

function SavedCommentary({ saved }: { saved: ExamCommentary }) {
  return (
    <div className="mt-4 grid gap-3">
      <div className="flex flex-wrap items-center gap-2 text-xs text-slate-500">
        <Badge tone={saved.source === 'Manual' ? 'neutral' : 'success'}>{sourceLabel(saved.source, saved.model)}</Badge>
        <span>Onaylayan: {saved.approvedByName} · {formatDate(saved.approvedAt)}</span>
      </div>
      <div className="whitespace-pre-wrap rounded-lg border border-slate-200 bg-slate-50 p-4 text-sm text-slate-700">{saved.text}</div>
    </div>
  );
}

function sourceLabel(source: CommentarySource, model: string | null): string {
  if (source === 'Manual') return 'Elle yazıldı';
  const name = model ?? 'bilinmiyor';
  return source === 'Ai' ? `Yapay zekâ taslağı onaylandı (model: ${name})` : `Yapay zekâ taslağı düzenlendi (model: ${name})`;
}

function formatDate(value: string): string {
  return new Date(value).toLocaleString('tr-TR', { dateStyle: 'short', timeStyle: 'short' });
}
