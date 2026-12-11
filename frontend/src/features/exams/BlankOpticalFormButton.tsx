// Dosya Yükleme adımında soru sayısı ve kitapçık seçimiyle boş optik form PDF'i indirir.
import { useEffect, useState } from 'react';
import { Button } from '../../components/ui/Button';
import { Modal } from '../../components/ui/Modal';
import { useAnswerKey } from '../../hooks/useExams';
import { useDownloadOpticalForm } from '../../hooks/useOpticalForm';
import { DEFAULT_OPTICAL_QUESTIONS, MAX_OPTICAL_QUESTIONS, MIN_OPTICAL_QUESTIONS } from '../../services/opticalFormApi';
import { downloadBlob } from './downloadBlob';

const FIELD_CLASS = 'h-11 w-28 rounded-md border border-slate-300 bg-white px-3 text-sm outline-none focus:border-brand-500 focus:ring-2 focus:ring-brand-100';
const RANGE_MESSAGE = `Soru sayısı ${MIN_OPTICAL_QUESTIONS} ile ${MAX_OPTICAL_QUESTIONS} arasında tam sayı olmalıdır.`;

export function BlankOpticalFormButton({ examId }: { examId: string }) {
  const [open, setOpen] = useState(false);
  return (
    <>
      <Button variant="secondary" data-tour="upload-blank-form" onClick={() => setOpen(true)}>Boş Optik Form İndir</Button>
      {open ? <BlankOpticalFormDialog examId={examId} onClose={() => setOpen(false)} /> : null}
    </>
  );
}

function BlankOpticalFormDialog({ examId, onClose }: { examId: string; onClose: () => void }) {
  const answerKey = useAnswerKey(examId);
  const download = useDownloadOpticalForm();
  const [count, setCount] = useState(String(DEFAULT_OPTICAL_QUESTIONS));
  const [booklet, setBooklet] = useState(false);
  const [touched, setTouched] = useState(false);
  const keyCount = answerKey.data?.questionCount;
  useEffect(() => {
    if (!touched && keyCount && keyCount >= MIN_OPTICAL_QUESTIONS && keyCount <= MAX_OPTICAL_QUESTIONS) setCount(String(keyCount));
  }, [keyCount, touched]);
  const parsed = Number(count);
  const valid = Number.isInteger(parsed) && parsed >= MIN_OPTICAL_QUESTIONS && parsed <= MAX_OPTICAL_QUESTIONS;

  function submit() {
    if (!valid) return;
    download.mutate({ examId, questionCount: parsed, booklet }, {
      onSuccess: file => {
        downloadBlob(file.blob, file.fileName);
        onClose();
      },
    });
  }

  return (
    <Modal open title="Boş Optik Form İndir" onClose={onClose}>
      <div className="grid gap-4">
        <label className="grid gap-1.5 text-sm font-medium text-slate-700">Soru sayısı
          <input type="number" min={MIN_OPTICAL_QUESTIONS} max={MAX_OPTICAL_QUESTIONS} value={count} onChange={event => { setTouched(true); setCount(event.target.value); }} className={FIELD_CLASS} />
        </label>
        {!valid ? <p className="text-sm text-red-700" role="alert">{RANGE_MESSAGE}</p> : null}
        <label className="flex items-center gap-2 text-sm text-slate-700">
          <input type="checkbox" checked={booklet} onChange={event => setBooklet(event.target.checked)} />
          Kitapçık türü alanını göster
        </label>
        {download.isError ? <p className="text-sm text-red-700" role="alert">{download.error.message}</p> : null}
        <div className="flex justify-end gap-2">
          <Button variant="secondary" onClick={onClose}>Vazgeç</Button>
          <Button disabled={!valid || download.isPending} onClick={submit}>{download.isPending ? 'Hazırlanıyor...' : 'PDF İndir'}</Button>
        </div>
      </div>
    </Modal>
  );
}
