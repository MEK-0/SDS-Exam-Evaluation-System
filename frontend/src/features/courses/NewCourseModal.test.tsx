/* Katalogdan dönemlik ders açma penceresini (K21) doğrular. */
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import * as adminApi from '../../services/adminApi';
import * as catalogApi from '../../services/catalogApi';
import * as courseApi from '../../services/courseApi';
import type { CatalogCourse, Course, ManagedUser } from '../../types/api';
import { NewCourseModal } from './NewCourseModal';

vi.mock('../../services/courseApi', () => ({ createCourse: vi.fn() }));
vi.mock('../../services/catalogApi', () => ({ getCatalogCourses: vi.fn() }));
vi.mock('../../services/adminApi', () => ({ getManagedUsers: vi.fn() }));

function catalogCourse(overrides: Partial<CatalogCourse>): CatalogCourse {
  return {
    id: 'cc1', departmentId: 'd1', code: '3301101', name: 'Programlama I', semester: 1, season: 'Fall', ects: 6, credit: 4,
    type: 'Compulsory', coordinatorUserId: 'u-koord', coordinatorUsername: 'deniz.ornek@sds.local', coordinatorName: 'Deniz Örnek',
    isActive: true, currentVersionId: 'v1', currentVersionNo: 1, outcomeCount: 5,
    ...overrides,
  };
}

function user(id: string, displayName: string): ManagedUser {
  return { id, username: `${id}@sds.local`, displayName, personnelNumber: null, role: 'Instructor', isActive: true, mustChangePassword: false, departmentId: 'd1' };
}

const departments = [{
  id: 'd1',
  name: 'Bilgisayar Mühendisliği',
  terms: [
    { id: 't-eski', academicYearId: 'y1', season: 'Spring' as const, label: '2025-2026 Bahar' },
    { id: 't-yeni', academicYearId: 'y2', season: 'Fall' as const, label: '2026-2027 Güz' },
  ],
}];

const onClose = vi.fn();

function renderModal() {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } });
  return render(
    <QueryClientProvider client={client}>
      <NewCourseModal open academicYearId="y2" departments={departments} onClose={onClose} />
    </QueryClientProvider>,
  );
}

beforeEach(() => {
  vi.resetAllMocks();
  vi.mocked(catalogApi.getCatalogCourses).mockResolvedValue([
    catalogCourse({}),
    catalogCourse({ id: 'cc2', code: '3301202', name: 'Veri Yapıları', coordinatorUserId: null, coordinatorUsername: null, coordinatorName: null }),
    catalogCourse({ id: 'cc3', code: '3301999', name: 'Kalkan Ders', isActive: false }),
  ]);
  vi.mocked(adminApi.getManagedUsers).mockResolvedValue([user('u-koord', 'Deniz Örnek'), user('u-diger', 'Ekin Kurgu')]);
});

describe('NewCourseModal', () => {
  it('K21_CourseIsOpenedFromCatalogWithCoordinatorAsDefault', async () => {
    const actor = userEvent.setup();
    vi.mocked(courseApi.createCourse).mockResolvedValue({} as Course);
    renderModal();
    await actor.selectOptions(await screen.findByLabelText('Katalog Dersi'), 'cc1');
    expect(screen.queryByLabelText('Ders Kodu')).not.toBeInTheDocument();
    expect(screen.queryByLabelText('Ders Adı')).not.toBeInTheDocument();
    expect(screen.getByLabelText('Dönem')).toHaveValue('t-yeni');
    await waitFor(() => expect(screen.getByLabelText('Sorumlu Öğretim Elemanı')).toHaveValue('u-koord'));
    await actor.click(screen.getByRole('button', { name: 'Dersi Oluştur' }));
    await waitFor(() => expect(vi.mocked(courseApi.createCourse).mock.calls[0]?.[0]).toEqual({
      catalogCourseId: 'cc1', termId: 't-yeni', responsibleUserId: 'u-koord',
    }));
    await waitFor(() => expect(onClose).toHaveBeenCalled());
  });

  it('K21_ResponsibleCanBeChanged', async () => {
    const actor = userEvent.setup();
    vi.mocked(courseApi.createCourse).mockResolvedValue({} as Course);
    renderModal();
    await actor.selectOptions(await screen.findByLabelText('Katalog Dersi'), 'cc1');
    await screen.findByRole('option', { name: 'Ekin Kurgu' });
    await actor.selectOptions(screen.getByLabelText('Sorumlu Öğretim Elemanı'), 'u-diger');
    await actor.click(screen.getByRole('button', { name: 'Dersi Oluştur' }));
    await waitFor(() => expect(vi.mocked(courseApi.createCourse).mock.calls[0]?.[0].responsibleUserId).toBe('u-diger'));
  });

  it('K21_CatalogCoursesAreSearchableAndPassiveOnesHidden', async () => {
    const actor = userEvent.setup();
    renderModal();
    const select = await screen.findByLabelText('Katalog Dersi');
    expect(within(select).queryByText(/Kalkan Ders/)).not.toBeInTheDocument();
    await actor.type(screen.getByLabelText('Katalog Dersinde Ara'), 'veri');
    expect(within(select).getByText('3301202 · Veri Yapıları')).toBeInTheDocument();
    expect(within(select).queryByText('3301101 · Programlama I')).not.toBeInTheDocument();
  });

  it('K21_DuplicateOpeningShowsBackendMessage', async () => {
    const actor = userEvent.setup();
    vi.mocked(courseApi.createCourse).mockRejectedValue(new Error('Bu ders bu dönemde zaten açılmış.'));
    renderModal();
    await actor.selectOptions(await screen.findByLabelText('Katalog Dersi'), 'cc2');
    await actor.click(screen.getByRole('button', { name: 'Dersi Oluştur' }));
    expect(await screen.findByText('Bu ders bu dönemde zaten açılmış.')).toBeInTheDocument();
    expect(vi.mocked(courseApi.createCourse).mock.calls[0]?.[0].responsibleUserId).toBeUndefined();
    expect(onClose).not.toHaveBeenCalled();
  });

  it('K21_EmptyCatalogIsExplained', async () => {
    vi.mocked(catalogApi.getCatalogCourses).mockResolvedValue([]);
    renderModal();
    expect(await screen.findByText('Bu bölümün kataloğu boş')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Dersi Oluştur' })).toBeDisabled();
  });

  it('K21_CatalogErrorOffersRetry', async () => {
    const actor = userEvent.setup();
    vi.mocked(catalogApi.getCatalogCourses).mockRejectedValueOnce(new Error('Katalog okunamadı.'));
    renderModal();
    expect(await screen.findByText('Katalog okunamadı.')).toBeInTheDocument();
    await actor.click(screen.getByRole('button', { name: 'Tekrar Dene' }));
    expect(await screen.findByLabelText('Katalog Dersi')).toBeInTheDocument();
  });
});
