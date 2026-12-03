// Optik şablonu yönetilen fakülteye kopyalama penceresini sunar.
import { useState } from 'react';
import { Button } from '../../components/ui/Button';
import { Input } from '../../components/ui/Input';
import { Modal } from '../../components/ui/Modal';
import { Select } from '../../components/ui/Select';
import { useCopyOpticalTemplate } from '../../hooks/useOpticalTemplates';
import type { OpticalTemplate } from '../../types/api';
import { ErrorText } from './ErrorText';
import type { FacultyOption } from './useManagedFaculties';

interface CopyTemplateDialogProps {
  template: OpticalTemplate;
  faculties: FacultyOption[];
  onCopied: (id: string) => void;
  onClose: () => void;
}

export function CopyTemplateDialog({ template, faculties, onCopied, onClose }: CopyTemplateDialogProps) {
  const copy = useCopyOpticalTemplate(template.id);
  const [name, setName] = useState('');
  const [facultyId, setFacultyId] = useState(faculties[0]?.id ?? '');

  function submit() {
    const input = { name: name.trim() || undefined, facultyId: faculties.length > 1 ? facultyId : undefined };
    copy.mutate(input, { onSuccess: saved => onCopied(saved.id) });
  }

  return (
    <Modal open title="Şablonu Kopyala" onClose={onClose}>
      <p className="text-sm text-slate-500">&quot;{template.name}&quot; düzeni fakülteniz için yeni bir şablon olarak kopyalanır.</p>
      <div className="mt-4 grid gap-4">
        <Input label="Kopya adı (isteğe bağlı)" value={name} maxLength={160} onChange={event => setName(event.target.value)} />
        {faculties.length > 1 ? (
          <Select label="Fakülte" value={facultyId} onChange={event => setFacultyId(event.target.value)}>
            {faculties.map(item => <option key={item.id} value={item.id}>{item.name}</option>)}
          </Select>
        ) : null}
      </div>
      {copy.isError ? <ErrorText error={copy.error} /> : null}
      <div className="mt-5 flex justify-end gap-3">
        <Button variant="ghost" onClick={onClose}>Vazgeç</Button>
        <Button onClick={submit} disabled={copy.isPending}>{copy.isPending ? 'Kopyalanıyor...' : 'Kopyayı Oluştur'}</Button>
      </div>
    </Modal>
  );
}
