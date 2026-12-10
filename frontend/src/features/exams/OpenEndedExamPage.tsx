/* Açık uçlu sınavın sınıf listesi adımını sunar ve ayar ile not yükleme adımlarına yönlendirir. */
import { FileSpreadsheet, Info, Upload } from 'lucide-react';
import { useRef, useState } from 'react';
import { useNavigate, useParams, useSearchParams } from 'react-router-dom';
import { Button } from '../../components/ui/Button';
import { Card } from '../../components/ui/Card';
import { ConfirmDialog } from '../../components/ui/ConfirmDialog';
import { LoadingState } from '../../components/ui/State';
import { StepIndicator } from '../../components/ui/StepIndicator';
import { useImportPreview, useUploadOpenEndedClassList } from '../../hooks/useExams';
import { useTermLock } from '../../hooks/useTermLock';
import { readGradeRemovalCount } from '../../services/apiError';
import { OpenEndedGradeStep } from './OpenEndedGradeStep';
import { OpenEndedSettingsStep } from './OpenEndedSettingsStep';
import { QuestionPaperSection } from './QuestionPaperSection';
import { RemovalNotice } from './RemovalNotice';
import { openEndedSteps } from './wizardSteps';

export function OpenEndedExamPage() {
  const [params] = useSearchParams();
  const navigate = useNavigate();
  const { courseId = '', examType = '' } = useParams();
  const examId = params.get('examId') ?? '';
  const step = Number(params.get('step') ?? '1');
  const go = (next: number) => navigate(`/course/${courseId}/exam/${examType}/new?examId=${examId}&mode=open-ended&step=${next}`);

  if (step === 2) return <OpenEndedSettingsStep examId={examId} onBack={() => go(1)} onNext={() => go(3)} />;
  if (step === 3) {
    return <OpenEndedGradeStep examId={examId} onBack={() => go(2)} onNext={() => navigate(`/course/${courseId}/exam/${examType}/grades?examId=${examId}&mode=open-ended`)} />;
  }
  return <OpenEndedClassListStep examId={examId} onNext={() => go(2)} />;
}

function OpenEndedClassListStep({ examId, onNext }: { examId: string; onNext: () => void }) {
  const input = useRef<HTMLInputElement>(null);
  const [files, setFiles] = useState<File[]>([]);
  const preview = useImportPreview(examId);
  const upload = useUploadOpenEndedClassList(examId);
  const { courseId = '' } = useParams();
  const { isLocked } = useTermLock(courseId);
  const visible = upload.data ?? preview.data;
  const removalCount = readGradeRemovalCount(upload.error);
  const hasSavedList = Boolean(visible?.classListFileNames.length);

  const submit = (confirmGradeRemoval: boolean) => {
    if (files.length === 0) return;
    upload.mutate({ files, confirmGradeRemoval }, { onSuccess: () => setFiles([]) });
  };

  if (preview.isLoading) return <LoadingState label="Yüklenen dosyalar kontrol ediliyor..." />;

  return (
    <div className="grid min-w-0 grid-cols-1 gap-7">
      <StepIndicator steps={openEndedSteps} currentStep={1} />
      <Card className="p-5 sm:p-8">
        <h1 className="text-xl font-semibold text-ink">Açık Uçlu - Sınıf Listesi</h1>
        <div className="mt-5 flex items-start gap-2 rounded-xl border border-amber-100 bg-amber-50 p-4 text-sm text-amber-800">
          <Info size={17} className="mt-0.5 shrink-0" />
          {hasSavedList
            ? 'Yeni bir XLSX sınıf listesi seçip kaydedebilirsiniz; listede kalan öğrencilerin notları korunur.'
            : 'Öğrencileri sınava eklemek için XLSX sınıf listesini yükleyin.'}
        </div>
        <div className="mt-6 rounded-xl border-2 border-dashed border-amber-300 bg-amber-50/30 p-6 text-center">
          <FileSpreadsheet className="mx-auto text-brand-600" size={28} />
          <p className="mt-3 font-semibold text-ink">Sınıf Listesi (.xlsx)</p>
          <input
            ref={input}
            type="file"
            accept=".xlsx"
            multiple
            aria-label="Sınıf listesi dosyası"
            className="hidden"
            onChange={event => {
              setFiles(Array.from(event.target.files ?? []).slice(0, 2));
              upload.reset();
              event.currentTarget.value = '';
            }}
          />
          <Button className="mt-4" disabled={isLocked} onClick={() => input.current?.click()}><Upload size={16} /> Dosya Seç</Button>
          {files.length > 0 && <p className="mt-3 break-all text-sm text-emerald-700">{files.map(file => file.name).join(', ')}</p>}
          {hasSavedList && <p className="mt-4 break-all text-sm text-slate-600">Kayıtlı dosya: {visible?.classListFileNames.join(', ')}</p>}
          {visible && <p className="mt-1 text-sm text-slate-600">Kayıtlı öğrenci sayısı: <strong>{visible.studentCount}</strong></p>}
        </div>
        {upload.isError && removalCount === null && <p className="mt-4 rounded-lg bg-red-50 p-3 text-sm text-red-700">{upload.error instanceof Error ? upload.error.message : 'Sınıf listesi yüklenemedi.'}</p>}
        <RemovalNotice preview={upload.data} />
        <QuestionPaperSection examId={examId} bordered={false} />
        <div className="mt-6 flex flex-wrap justify-end gap-3">
          <Button variant="secondary" onClick={() => submit(false)} disabled={isLocked || !files.length || upload.isPending}>{upload.isPending ? 'Yükleniyor...' : 'Dosyaları Kaydet'}</Button>
          <Button onClick={onNext} disabled={!hasSavedList}>İleri</Button>
        </div>
      </Card>
      <ConfirmDialog
        open={removalCount !== null}
        title="Notlu öğrenciler silinecek"
        message={`${removalCount} öğrencinin notu var, silinsin mi? Bu öğrenciler yeni listede yok.`}
        confirmLabel="Notları Sil ve Yükle"
        pending={upload.isPending}
        onConfirm={() => submit(true)}
        onClose={() => upload.reset()}
      />
    </div>
  );
}
