// Yönetim panelinin kullanıcı oluşturma, düzenleme ve ders atama sekmesini sunar.
import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Card } from '../../components/ui/Card';
import { Button } from '../../components/ui/Button';
import { Input } from '../../components/ui/Input';
import { Select } from '../../components/ui/Select';
import { LoadingState } from '../../components/ui/State';
import { assignCourse, createManagedUser, getManagedUsers, getUserCourses, removeCourse } from '../../services/adminApi';
import type { ManagedUser, UserRole } from '../../types/api';
import { ErrorText } from './ErrorText';
import { RoleDemotionDialog } from './RoleDemotionDialog';
import { useUpdateManagedUser } from '../../hooks/useAdmin';
import { canManageFaculty } from '../../app/permissions';
import { useOrganization } from '../../hooks/useOrganization';
import { authStore } from '../../services/authStore';

const ROLE_LABELS: Record<UserRole, string> = { Admin: 'Dekanlık', AdminInstructor: 'Dekanlık + Öğretim Elemanı', Instructor: 'Öğretim Elemanı' };

function RoleOptions({ allowDean }: { allowDean: boolean }) {
  return (
    <>
      <option value="Instructor">{ROLE_LABELS.Instructor}</option>
      {allowDean && <option value="AdminInstructor">{ROLE_LABELS.AdminInstructor}</option>}
      {allowDean && <option value="Admin">{ROLE_LABELS.Admin}</option>}
    </>
  );
}

export function UsersPanel() {
  const queryClient = useQueryClient();
  const [search, setSearch] = useState('');
  const [form, setForm] = useState({ firstName: '', lastName: '', username: '', personnelNumber: '', role: 'Instructor' as UserRole, departmentId: '' });
  const allowDean = canManageFaculty(authStore.getUser());
  const organization = useOrganization();
  const departments = (organization.data?.faculties ?? []).flatMap(faculty => faculty.departments);
  const departmentName = (id: string | null) => departments.find(department => department.id === id)?.name ?? '';
  const createDepartmentId = form.departmentId || departments[0]?.id || '';
  const [selectedUser, setSelectedUser] = useState<ManagedUser | null>(null);
  const users = useQuery({ queryKey: ['admin-users', search], queryFn: () => getManagedUsers(search), retry: false });
  const create = useMutation({ mutationFn: () => createManagedUser({ ...form, departmentId: createDepartmentId || undefined, isActive: true }), onSuccess: () => { queryClient.invalidateQueries({ queryKey: ['admin-users'] }); setForm({ firstName: '', lastName: '', username: '', personnelNumber: '', role: 'Instructor', departmentId: '' }); } });
  return <div className="grid gap-6"><Card className="p-6"><h2 className="text-lg font-bold text-ink">Yeni kullanıcı</h2><form className="mt-4 grid gap-4 md:grid-cols-2" onSubmit={event => { event.preventDefault(); create.mutate(); }}><Input label="Ad" value={form.firstName} onChange={event => setForm({ ...form, firstName: event.target.value })} required /><Input label="Soyad" value={form.lastName} onChange={event => setForm({ ...form, lastName: event.target.value })} required /><Input label="Kurumsal e-posta" type="email" value={form.username} onChange={event => setForm({ ...form, username: event.target.value })} required /><Input label="Personel numarası" value={form.personnelNumber} onChange={event => setForm({ ...form, personnelNumber: event.target.value })} /><Select label="Rol" value={form.role} onChange={event => setForm({ ...form, role: event.target.value as UserRole })}><RoleOptions allowDean={allowDean} /></Select><Select label="Bölüm" value={createDepartmentId} onChange={event => setForm({ ...form, departmentId: event.target.value })}>{departments.map(department => <option key={department.id} value={department.id}>{department.name}</option>)}</Select><Button type="submit" disabled={create.isPending}>{create.isPending ? 'Oluşturuluyor...' : 'Kullanıcı oluştur'}</Button></form>{create.data && <p className="mt-4 rounded-lg border border-amber-200 bg-amber-50 p-3 text-sm text-amber-800">Geçici parola yalnızca bu ekranda gösterilir: <strong>{create.data.temporaryPassword}</strong></p>}{create.isError && <ErrorText error={create.error} />}</Card><Card><div className="flex flex-col gap-3 border-b border-slate-200 p-5 sm:flex-row sm:items-end sm:justify-between"><div><h2 className="font-bold text-ink">Kullanıcılar</h2><p className="mt-1 text-sm text-slate-500">E-posta, ad veya personel numarası ile arayın.</p></div><Input label="Ara" value={search} onChange={event => setSearch(event.target.value)} /></div>{users.isLoading ? <LoadingState label="Kullanıcılar yükleniyor..." /> : users.isError ? <ErrorText error={users.error} /> : <div className="overflow-x-auto"><table className="min-w-full text-left text-sm"><thead className="bg-slate-50 text-slate-500"><tr><th className="px-5 py-3">Ad Soyad</th><th className="px-5 py-3">E-posta</th><th className="px-5 py-3">Rol</th><th className="px-5 py-3">Kadro Bölümü</th><th className="px-5 py-3">Durum</th><th className="px-5 py-3">İşlem</th></tr></thead><tbody className="divide-y divide-slate-100">{users.data?.map(user => <tr key={user.id}><td className="px-5 py-3 font-semibold">{user.displayName}</td><td className="px-5 py-3">{user.username}</td><td className="px-5 py-3">{ROLE_LABELS[user.role]}</td><td className="px-5 py-3">{departmentName(user.departmentId)}</td><td className="px-5 py-3">{user.isActive ? 'Aktif' : 'Pasif'}</td><td className="px-5 py-3"><Button variant="secondary" onClick={() => setSelectedUser(user)}>Düzenle</Button></td></tr>)}</tbody></table></div>}</Card>{selectedUser && <UserEditor user={selectedUser} onClose={() => setSelectedUser(null)} onSaved={() => { queryClient.invalidateQueries({ queryKey: ['admin-users'] }); setSelectedUser(null); }} />}</div>;
}

export function UserEditor({ user, onClose, onSaved }: { user: ManagedUser; onClose: () => void; onSaved: () => void }) {
  const allowDean = canManageFaculty(authStore.getUser());
  const [form, setForm] = useState({ firstName: user.displayName.split(' ')[0] ?? '', lastName: user.displayName.split(' ').slice(1).join(' '), username: user.username, personnelNumber: user.personnelNumber ?? '', role: user.role, isActive: user.isActive });
  const [courseId, setCourseId] = useState('');
  const courses = useQuery({ queryKey: ['admin-user-courses', user.id], queryFn: () => getUserCourses(user.id) });
  const [confirmingDemotion, setConfirmingDemotion] = useState(false);
  const save = useUpdateManagedUser(user.id, onSaved);
  const isDemotion = user.role !== 'Instructor' && form.role === 'Instructor';
  const handleSave = () => {
    if (isDemotion) {
      setConfirmingDemotion(true);
      return;
    }
    save.mutate(form);
  };
  const assign = useMutation({ mutationFn: () => assignCourse(user.id, courseId), onSuccess: () => courses.refetch() });
  const remove = useMutation({ mutationFn: (id: string) => removeCourse(user.id, id), onSuccess: () => courses.refetch() });
  return <Card className="p-6"><div className="flex items-center justify-between"><h2 className="text-lg font-bold text-ink">Kullanıcıyı düzenle</h2><Button variant="ghost" onClick={onClose}>Kapat</Button></div><div className="mt-4 grid gap-4 md:grid-cols-2"><Input label="Ad" value={form.firstName} onChange={event => setForm({ ...form, firstName: event.target.value })} /><Input label="Soyad" value={form.lastName} onChange={event => setForm({ ...form, lastName: event.target.value })} /><Input label="Kurumsal e-posta" type="email" value={form.username} onChange={event => setForm({ ...form, username: event.target.value })} /><Input label="Personel numarası" value={form.personnelNumber} onChange={event => setForm({ ...form, personnelNumber: event.target.value })} /><Select label="Rol" value={form.role} onChange={event => setForm({ ...form, role: event.target.value as UserRole })}><RoleOptions allowDean={allowDean} /></Select><label className="flex items-center gap-2 pt-7 text-sm"><input type="checkbox" checked={form.isActive} onChange={event => setForm({ ...form, isActive: event.target.checked })} /> Aktif kullanıcı</label></div><Button className="mt-5" onClick={handleSave} disabled={save.isPending}>Değişiklikleri kaydet</Button>{save.isError && !confirmingDemotion && <ErrorText error={save.error} />}<RoleDemotionDialog open={confirmingDemotion} userId={user.id} isSaving={save.isPending} error={save.isError ? save.error : null} onCancel={() => setConfirmingDemotion(false)} onConfirm={(revokedAssignmentIds, reason) => save.mutate({ ...form, revokedAssignmentIds, reason })} /><div className="mt-7 border-t border-slate-200 pt-5"><h3 className="font-bold text-ink">Ders atamaları</h3>{user.role !== 'Admin' && <div className="mt-3 flex gap-2"><Select label="Ders" value={courseId} onChange={event => setCourseId(event.target.value)}><option value="">Ders seçiniz</option>{courses.data?.filter(course => !course.isAssigned).map(course => <option value={course.id} key={course.id}>{course.code} · {course.name}</option>)}</Select><Button className="mt-6" disabled={!courseId || assign.isPending} onClick={() => assign.mutate()}>Ders ata</Button></div>}{courses.data?.filter(course => course.isAssigned).map(course => <div className="mt-3 flex items-center justify-between rounded-lg border border-slate-200 p-3 text-sm" key={course.id}><span>{course.code} · {course.name}</span><Button variant="secondary" onClick={() => remove.mutate(course.id)}>Atamayı kaldır</Button></div>)}</div></Card>;
}

