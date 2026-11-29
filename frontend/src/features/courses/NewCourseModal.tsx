/* Yönetim rollerinin kod, ad, izinli bölüm ve isteğe bağlı öğretim elemanı ile yeni ders oluşturmasını sağlar. */
import { useQuery } from '@tanstack/react-query';
import { useState, type FormEvent } from 'react';
import { Button } from '../../components/ui/Button';
import { Input } from '../../components/ui/Input';
import { Modal } from '../../components/ui/Modal';
import { useCreateCourseWithInstructor } from '../../hooks/useCourses';
import { getManagedUsers } from '../../services/adminApi';

interface NewCourseModalProps {
  open: boolean;
  academicYearId: string;
  academicYearName: string;
  departments: Array<{ id: string; name: string }>;
  onClose: () => void;
}

export function NewCourseModal({ open, academicYearId, academicYearName, departments, onClose }: NewCourseModalProps) {
  const [code, setCode] = useState('');
  const [name, setName] = useState('');
  const [instructorId, setInstructorId] = useState('');
  const [chosenDepartmentId, setChosenDepartmentId] = useState('');
  const [error, setError] = useState('');
  const createMutation = useCreateCourseWithInstructor();
  const users = useQuery({ queryKey: ['admin-users', ''], queryFn: () => getManagedUsers(''), enabled: open, retry: false });
  const instructors = (users.data ?? []).filter(user => user.isActive && user.role !== 'Admin');
  const departmentId = chosenDepartmentId || departments[0]?.id || '';

  const submit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    setError('');
    try {
      await createMutation.mutateAsync({ code: code.trim(), name: name.trim(), academicYearId, departmentId, instructorId });
      setCode('');
      setName('');
      setInstructorId('');
      onClose();
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Ders oluşturulamadı.');
    }
  };

  return (
    <Modal open={open} title="Yeni Ders Ekle" onClose={onClose}>
      <form className="grid gap-4" onSubmit={submit}>
        <p className="text-sm text-slate-500">Ders {academicYearName} akademik yılına eklenecek.</p>
        <label className="grid gap-1.5 text-sm font-medium text-slate-700">
          Bölüm
          <select className="h-11 rounded-md border border-slate-300 bg-white px-3" value={departmentId} onChange={event => setChosenDepartmentId(event.target.value)} required>
            {departments.map(department => <option key={department.id} value={department.id}>{department.name}</option>)}
          </select>
        </label>
        <Input label="Ders Kodu" value={code} onChange={event => setCode(event.target.value)} required />
        <Input label="Ders Adı" value={name} onChange={event => setName(event.target.value)} required />
        <label className="grid gap-1.5 text-sm font-medium text-slate-700">
          Öğretim Elemanı (isteğe bağlı)
          <select className="h-11 rounded-md border border-slate-300 bg-white px-3" value={instructorId} onChange={event => setInstructorId(event.target.value)}>
            <option value="">Atama yapma</option>
            {instructors.map(user => <option key={user.id} value={user.id}>{user.displayName}</option>)}
          </select>
        </label>
        {users.isError && <p className="text-xs text-amber-700">Kullanıcı listesi yüklenemedi; ders atama yapılmadan oluşturulabilir.</p>}
        {error && <p className="rounded-lg border border-red-100 bg-red-50 p-3 text-sm text-red-700">{error}</p>}
        <div className="flex justify-end gap-2">
          <Button type="button" variant="secondary" onClick={onClose}>Vazgeç</Button>
          <Button type="submit" disabled={createMutation.isPending || !academicYearId || !departmentId}>{createMutation.isPending ? 'Kaydediliyor...' : 'Dersi Oluştur'}</Button>
        </div>
      </form>
    </Modal>
  );
}
