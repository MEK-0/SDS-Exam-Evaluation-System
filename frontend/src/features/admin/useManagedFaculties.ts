// Oturum sahibinin Dekanlık yaptığı fakülteleri, birden fazlaysa adlarıyla birlikte sunar.
import { useOrganization } from '../../hooks/useOrganization';
import { authStore } from '../../services/authStore';

export interface FacultyOption { id: string; name: string; }

export function useManagedFaculties(): { managedIds: string[] | null; faculties: FacultyOption[] } {
  const user = authStore.getUser();
  const ids = user?.managedFacultyIds ?? [];
  const organization = useOrganization(ids.length > 1);
  const faculties = ids.map(id => ({ id, name: organization.data?.faculties.find(item => item.id === id)?.name ?? 'Fakülte' }));
  return { managedIds: user ? ids : null, faculties };
}
