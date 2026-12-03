/* Yönetim rollerinin bölüm kataloğundan dönem seçerek ders açmasını sağlar; kod ve ad elle girilmez. */
import { useQuery } from '@tanstack/react-query';
import { useState, type FormEvent } from 'react';
import { Button } from '../../components/ui/Button';
import { Input } from '../../components/ui/Input';
import { Modal } from '../../components/ui/Modal';
import { Select } from '../../components/ui/Select';
import { EmptyState, LoadingState } from '../../components/ui/State';
import { useCatalogCourses } from '../../hooks/useCatalog';
import { useCreateCourse } from '../../hooks/useCourses';
import { getManagedUsers } from '../../services/adminApi';
import type { CatalogCourse } from '../../types/api';
import { seasonLabel, type TermOption } from './termOptions';

export interface CourseDepartmentOption {
  id: string;
  name: string;
  terms: TermOption[];
}

interface NewCourseModalProps {
  open: boolean;
  academicYearId: string;
  departments: CourseDepartmentOption[];
  onClose: () => void;
}

export function NewCourseModal({ open, onClose, ...props }: NewCourseModalProps) {
  return (
    <Modal open={open} title="Yeni Ders Ekle" onClose={onClose}>
      <NewCourseForm onClose={onClose} {...props} />
    </Modal>
  );
}

function matches(course: CatalogCourse, search: string): boolean {
  const term = search.trim().toLocaleLowerCase('tr-TR');
  if (!term) return true;
  return `${course.code} ${course.name}`.toLocaleLowerCase('tr-TR').includes(term);
}

function NewCourseForm({ academicYearId, departments, onClose }: Omit<NewCourseModalProps, 'open'>) {
  const [chosenDepartmentId, setChosenDepartmentId] = useState('');
  const [catalogCourseId, setCatalogCourseId] = useState('');
  const [chosenTermId, setChosenTermId] = useState('');
  const [chosenResponsibleId, setChosenResponsibleId] = useState<string | null>(null);
  const [search, setSearch] = useState('');
  const createMutation = useCreateCourse();
  const department = departments.find(item => item.id === chosenDepartmentId) ?? departments[0];
  const departmentId = department?.id ?? '';
  const catalog = useCatalogCourses(departmentId);
  const users = useQuery({ queryKey: ['admin-users', ''], queryFn: () => getManagedUsers(''), retry: false });

  const terms = department?.terms ?? [];
  const termId = terms.find(term => term.id === chosenTermId)?.id
    ?? terms.find(term => term.academicYearId === academicYearId)?.id
    ?? terms[0]?.id
    ?? '';
  const activeCourses = (catalog.data ?? []).filter(course => course.isActive);
  const selected = activeCourses.find(course => course.id === catalogCourseId);
  const options = activeCourses.filter(course => course.id === catalogCourseId || matches(course, search));
  const instructors = (users.data ?? []).filter(user => user.isActive && user.role !== 'Admin');
  const coordinatorId = selected?.coordinatorUserId ?? '';
  const coordinatorListed = instructors.some(user => user.id === coordinatorId);
  const responsibleId = chosenResponsibleId ?? coordinatorId;

  const changeDepartment = (value: string) => {
    setChosenDepartmentId(value);
    setCatalogCourseId('');
    setChosenResponsibleId(null);
    setSearch('');
    createMutation.reset();
  };

  const changeCourse = (value: string) => {
    setCatalogCourseId(value);
    setChosenResponsibleId(null);
    createMutation.reset();
  };

  const submit = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (!selected || !termId) return;
    createMutation.mutate(
      { catalogCourseId: selected.id, termId, responsibleUserId: responsibleId || undefined },
      { onSuccess: onClose },
    );
  };

  return (
    <form className="grid gap-4" onSubmit={submit}>
      <p className="text-sm text-slate-500">Ders, bölüm kataloğundan seçilen döneme açılır; kod ve ad katalogdan gelir.</p>
      <Select label="Bölüm" value={departmentId} onChange={event => changeDepartment(event.target.value)} required>
        {departments.map(item => <option key={item.id} value={item.id}>{item.name}</option>)}
      </Select>
      {catalog.isLoading && <LoadingState label="Katalog yükleniyor..." />}
      {catalog.isError && (
        <div className="grid justify-items-start gap-2 rounded-lg border border-red-100 bg-red-50 p-3 text-sm text-red-700">
          <p role="alert">{catalog.error.message}</p>
          <Button type="button" variant="secondary" onClick={() => void catalog.refetch()}>Tekrar Dene</Button>
        </div>
      )}
      {catalog.isSuccess && activeCourses.length === 0 && (
        <EmptyState title="Bu bölümün kataloğu boş" description="Önce Yönetim Panelinden Bologna içe aktarma yapın." />
      )}
      {activeCourses.length > 0 && (
        <>
          <Input
            label="Katalog Dersinde Ara"
            value={search}
            onChange={event => setSearch(event.target.value)}
            placeholder="Ders kodu veya adı"
          />
          <Select label="Katalog Dersi" value={catalogCourseId} onChange={event => changeCourse(event.target.value)} required>
            <option value="">{options.length === 0 ? 'Aramaya uyan ders yok' : 'Katalog dersi seçin'}</option>
            {options.map(course => <option key={course.id} value={course.id}>{course.code} · {course.name}</option>)}
          </Select>
        </>
      )}
      {selected && <CatalogSummary course={selected} />}
      <Select label="Dönem" value={termId} onChange={event => setChosenTermId(event.target.value)} required>
        {terms.length === 0 && <option value="">Açık dönem yok</option>}
        {terms.map(term => <option key={term.id} value={term.id}>{term.label}</option>)}
      </Select>
      <Select label="Sorumlu Öğretim Elemanı" value={responsibleId} onChange={event => setChosenResponsibleId(event.target.value)}>
        {!coordinatorId && <option value="">Atama yapma (sorumlusuz aç)</option>}
        {coordinatorId && !coordinatorListed && <option value={coordinatorId}>{selected?.coordinatorName ?? 'Koordinatör'} (koordinatör)</option>}
        {instructors.map(user => (
          <option key={user.id} value={user.id}>{user.displayName}{user.id === coordinatorId ? ' (koordinatör)' : ''}</option>
        ))}
      </Select>
      {selected && !coordinatorId && selected.coordinatorName && (
        <p className="text-xs text-amber-700">Koordinatör {selected.coordinatorName} için sistemde bağlı hesap yok.</p>
      )}
      {users.isError && <p className="text-xs text-amber-700">Kullanıcı listesi yüklenemedi; yalnız koordinatör ataması yapılabilir.</p>}
      {createMutation.isError && (
        <p role="alert" className="rounded-lg border border-red-100 bg-red-50 p-3 text-sm text-red-700">{createMutation.error.message}</p>
      )}
      <div className="flex justify-end gap-2">
        <Button type="button" variant="secondary" onClick={onClose}>Vazgeç</Button>
        <Button type="submit" disabled={createMutation.isPending || !selected || !termId}>
          {createMutation.isPending ? 'Kaydediliyor...' : 'Dersi Oluştur'}
        </Button>
      </div>
    </form>
  );
}

function CatalogSummary({ course }: { course: CatalogCourse }) {
  const parts = [
    course.semester ? `${course.semester}. yarıyıl` : null,
    course.season ? seasonLabel(course.season) : null,
    course.ects !== null ? `${course.ects} AKTS` : null,
    course.outcomeCount > 0 ? `${course.outcomeCount} öğrenme çıktısı` : 'Öğrenme çıktısı yok',
  ].filter(Boolean);
  return <p className="rounded-lg bg-slate-50 p-3 text-xs text-slate-600">{parts.join(' · ')}</p>;
}
