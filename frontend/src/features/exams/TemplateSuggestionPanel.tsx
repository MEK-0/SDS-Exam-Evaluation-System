// Uyan optik şablon önerisinin onay penceresini ve geçiş yarım kalırsa güncel durumu sunar.
import { useState } from 'react';
import { Button } from '../../components/ui/Button';
import { ConfirmDialog } from '../../components/ui/ConfirmDialog';
import type { TemplateSwitchError, TemplateSwitchInput, TemplateSwitchStage } from '../../hooks/useSwitchOpticalTemplate';
import { readGradeRemovalCount } from '../../services/apiError';

interface TemplateSuggestionPanelProps {
  suggested: TemplateSwitchInput | null;
  error: TemplateSwitchError | null;
  pending: boolean;
  onApprove: (confirmGradeRemoval: boolean) => void;
  onDismiss: () => void;
}

function describeState(stage: TemplateSwitchStage, templateName: string): string {
  if (stage === 'remove') return 'Şablon değiştirilmedi: optik dosyası kaldırılamadı. Yüklenen dosyalar ve seçili şablon olduğu gibi duruyor.';
  if (stage === 'bind') return 'Optik dosyası kaldırıldı ancak şablon değiştirilemedi. Sınav eski şablona bağlı, optik dosyası yüklü değil; sınıf listesi duruyor.';
  return `Şablon "${templateName}" olarak değiştirildi ve optik dosyası kaldırıldı ancak dosyalar yeniden yüklenemedi. Optik dosyası şu an yüklü değil; sınıf listesi duruyor.`;
}

export function TemplateSuggestionPanel({ suggested, error, pending, onApprove, onDismiss }: TemplateSuggestionPanelProps) {
  const [declinedError, setDeclinedError] = useState<TemplateSwitchError | null>(null);
  if (!suggested) return null;
  const removalCount = readGradeRemovalCount(error?.reason);
  const close = () => {
    if (!pending) onDismiss();
  };

  return (
    <>
      {error && (
        <div role="alert" className="rounded-lg border border-red-200 bg-red-50 p-4 text-sm text-red-700">
          <p className="font-semibold">{describeState(error.stage, suggested.suggestion.templateName)}</p>
          <p className="mt-1">{error.message}</p>
          <Button variant="secondary" className="mt-3" disabled={pending} onClick={() => onApprove(false)}>Tekrar Dene</Button>
        </div>
      )}
      <ConfirmDialog
        open={!error}
        title="Uyan optik şablonu bulundu"
        message={`${suggested.suggestion.message} Onaylarsanız yüklenen optik dosyası kaldırılır, şablon değiştirilir ve aynı dosyalar yeniden yüklenir.`}
        confirmLabel={pending ? 'Şablon değiştiriliyor...' : 'Şablonu Değiştir ve Yükle'}
        pending={pending}
        onConfirm={() => onApprove(false)}
        onClose={close}
      />
      <ConfirmDialog
        open={removalCount !== null && declinedError !== error}
        title="Notlu öğrenciler silinecek"
        message={`${removalCount} öğrencinin notu var, silinsin mi? Bu öğrenciler listeden çıkacak.`}
        confirmLabel="Notları Sil ve Yükle"
        pending={pending}
        onConfirm={() => onApprove(true)}
        onClose={() => setDeclinedError(error)}
      />
    </>
  );
}
