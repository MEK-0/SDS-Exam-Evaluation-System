// Not değişikliğini kaydetmeden önce zorunlu gerekçeyi toplayan pencereyi sunar.
import { useState } from 'react';
import { Button } from '../../components/ui/Button';
import { Modal } from '../../components/ui/Modal';
import { ReasonField, validateReason } from '../../components/ui/ReasonField';
import { FinalizedCorrectionWarning } from './FinalizedNotice';

interface GradeReasonDialogProps {
  open: boolean;
  changeCount: number;
  pending: boolean;
  serverError: string | null;
  finalized?: boolean;
  onConfirm: (reason: string) => void;
  onClose: () => void;
}

export function GradeReasonDialog({ open, changeCount, pending, serverError, finalized = false, onConfirm, onClose }: GradeReasonDialogProps) {
  const [reason, setReason] = useState('');
  const [error, setError] = useState<string | null>(null);

  function submit() {
    const validation = validateReason(reason);
    setError(validation);
    if (validation === null) onConfirm(reason.trim());
  }

  function close() {
    setReason('');
    setError(null);
    onClose();
  }

  return (
    <Modal open={open} title="Not Değişikliği Gerekçesi" onClose={close}>
      <p className="text-sm text-slate-500">{changeCount} not değişikliği kaydedilecek. Gerekçe denetim kaydına yazılır.</p>
      {finalized ? <FinalizedCorrectionWarning /> : null}
      <ReasonField value={reason} onChange={value => { setReason(value); setError(null); }} error={error} />
      {serverError ? <p role="alert" className="mt-3 rounded-lg border border-red-100 bg-red-50 p-3 text-sm text-red-700">{serverError}</p> : null}
      <div className="mt-5 flex justify-end gap-3">
        <Button variant="ghost" onClick={close}>Vazgeç</Button>
        <Button onClick={submit} disabled={pending}>Kaydet</Button>
      </div>
    </Modal>
  );
}
