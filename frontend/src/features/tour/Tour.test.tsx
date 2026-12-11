/* Tanıtım turunun otomatik başlama, Atla/Bitir/"Bir daha gösterme", "?" menüsü ve adım listesi davranışlarını doğrular. */
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { act, render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { Link, MemoryRouter, Route, Routes } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { AppLayout } from '../../components/layout/AppLayout';
import { authStore } from '../../services/authStore';
import * as tourApi from '../../services/tourApi';
import { dean, head, instructor, systemAdmin } from '../../test/authUsers';
import type { AuthUser, TourPreferences } from '../../types/api';
import { TourProvider } from './TourProvider';
import { hasVisibleTarget, runTour } from './tourRunner';
import { PAGE_TOURS, PAGE_TOUR_STEPS, welcomeStepsFor, welcomeTourIdFor } from './tourSteps';
import { usePageTour } from './usePageTour';

vi.mock('../../services/tourApi', () => ({ getTourPreferences: vi.fn(), saveTourPreferences: vi.fn() }));

let stored: TourPreferences;

function PageWithTour() {
  usePageTour(PAGE_TOURS.course);
  return (
    <div>
      <section data-tour="report-status">Rapor durumu</section>
      <Link to="/other">Diğer sayfa</Link>
    </div>
  );
}

function renderApp(user: AuthUser, path = '/dashboard', autoStart = true) {
  authStore.setSession('t', user);
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(
    <QueryClientProvider client={client}>
      <MemoryRouter initialEntries={[path]}>
        <TourProvider autoStart={autoStart}>
          <Routes>
            <Route path="/dashboard" element={<AppLayout><PageWithTour /></AppLayout>} />
            <Route path="/sistem/kullanicilar" element={<AppLayout><p>Kullanıcılar</p></AppLayout>} />
            <Route path="/other" element={<AppLayout><p>Diğer içerik</p></AppLayout>} />
            <Route path="/change-password" element={<p>Şifre değiştir</p>} />
          </Routes>
        </TourProvider>
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

const popoverTitle = () => document.querySelector('.driver-popover-title')?.textContent ?? null;
const popover = () => document.querySelector('.driver-popover');

beforeEach(() => {
  stored = { tourDisabled: false, completedTours: [] };
  Element.prototype.scrollIntoView = vi.fn();
  vi.mocked(tourApi.getTourPreferences).mockImplementation(async () => ({ ...stored, completedTours: [...stored.completedTours] }));
  vi.mocked(tourApi.saveTourPreferences).mockImplementation(async next => {
    stored = { ...next, completedTours: [...next.completedTours] };
    return stored;
  });
  document.body.innerHTML = '';
});

describe('karşılama turu', () => {
  it('Tour_ilk girişte karşılama turu başlar', async () => {
    renderApp(instructor());

    await waitFor(() => expect(popoverTitle()).toBe('Derslerim'));
  });

  it('Tour_Atla yalnız o turu tamamlar ve tercihi kapatmaz', async () => {
    renderApp(instructor());
    await waitFor(() => expect(popover()).not.toBeNull());

    await userEvent.click(screen.getByRole('button', { name: 'Atla' }));

    await waitFor(() => expect(tourApi.saveTourPreferences).toHaveBeenCalledWith({ tourDisabled: false, completedTours: ['welcome-instructor'] }));
    expect(popover()).toBeNull();
  });

  it('Tour_Bitir turu tamamlanmış sayar', async () => {
    renderApp(systemAdmin(), '/sistem/kullanicilar');
    await waitFor(() => expect(popover()).not.toBeNull());

    for (let index = 0; index < 5 && popover(); index += 1) {
      const next = document.querySelector<HTMLButtonElement>('.driver-popover-next-btn');
      if (!next) break;
      const isLast = next.textContent === 'Bitir';
      await userEvent.click(next);
      if (isLast) break;
    }

    await waitFor(() => expect(stored.completedTours).toEqual(['welcome-sysadmin']));
    expect(popover()).toBeNull();
  });

  it('Tour_Bir daha gösterme tourDisabled yapar, turu kapatır ve sonraki sayfa turu açılmaz', async () => {
    renderApp(instructor());
    await waitFor(() => expect(popover()).not.toBeNull());

    await userEvent.click(screen.getByRole('checkbox', { name: 'Bir daha gösterme' }));

    await waitFor(() => expect(tourApi.saveTourPreferences).toHaveBeenCalledWith({ tourDisabled: true, completedTours: [] }));
    expect(popover()).toBeNull();
    await userEvent.click(screen.getByRole('link', { name: 'Diğer sayfa' }));
    await act(async () => { await new Promise(resolve => setTimeout(resolve, 400)); });
    expect(popover()).toBeNull();
  });

  it('Tour_tamamlanmış karşılama turu yeniden açılmaz', async () => {
    stored = { tourDisabled: false, completedTours: ['welcome-instructor', PAGE_TOURS.course] };
    renderApp(instructor());

    await screen.findByRole('button', { name: 'Yardım ve turlar' });
    await act(async () => { await new Promise(resolve => setTimeout(resolve, 400)); });
    expect(popover()).toBeNull();
  });

  it('Tour_karşılama turu çalışırken sayfa turu aynı ziyarette açılmaz', async () => {
    renderApp(instructor());
    await waitFor(() => expect(popoverTitle()).toBe('Derslerim'));

    await userEvent.click(screen.getByRole('button', { name: 'Atla' }));
    await act(async () => { await new Promise(resolve => setTimeout(resolve, 500)); });

    expect(popover()).toBeNull();
    expect(stored.completedTours).toEqual(['welcome-instructor']);
  });

  it('Tour_aktif tur sayfa değişince kapanır ve tamamlanmış sayılmaz', async () => {
    renderApp(instructor());
    await waitFor(() => expect(popover()).not.toBeNull());

    await userEvent.click(screen.getByRole('link', { name: 'Diğer sayfa' }));

    await waitFor(() => expect(popover()).toBeNull());
    expect(tourApi.saveTourPreferences).not.toHaveBeenCalled();
  });

  it('Tour_şifre değiştirme ekranında tur başlamaz', async () => {
    renderApp(instructor(), '/change-password');
    await act(async () => { await new Promise(resolve => setTimeout(resolve, 400)); });

    expect(popover()).toBeNull();
  });

  it('Tour_şifresini değiştirmesi gereken kullanıcıda tur başlamaz', async () => {
    renderApp(instructor({ mustChangePassword: true }));
    await act(async () => { await new Promise(resolve => setTimeout(resolve, 400)); });

    expect(popover()).toBeNull();
    expect(tourApi.getTourPreferences).not.toHaveBeenCalled();
  });

  it('Tour_test ortamında otomatik başlatma varsayılan olarak kapalıdır', async () => {
    renderApp(instructor(), '/dashboard', undefined);
    await act(async () => { await new Promise(resolve => setTimeout(resolve, 400)); });

    expect(popover()).toBeNull();
  });
});

describe('"?" menüsü', () => {
  it('Tour_tourDisabled iken de karşılama turunu başlatır', async () => {
    stored = { tourDisabled: true, completedTours: [] };
    renderApp(instructor(), '/dashboard', false);

    await userEvent.click(await screen.findByRole('button', { name: 'Yardım ve turlar' }));
    await userEvent.click(screen.getByRole('menuitem', { name: 'Karşılama turunu başlat' }));

    await waitFor(() => expect(popoverTitle()).toBe('Derslerim'));
  });

  it('Tour_tourDisabled iken sayfa turunu başlatır', async () => {
    stored = { tourDisabled: true, completedTours: [] };
    renderApp(instructor(), '/dashboard', false);

    await userEvent.click(await screen.findByRole('button', { name: 'Yardım ve turlar' }));
    await userEvent.click(screen.getByRole('menuitem', { name: 'Bu sayfanın turunu başlat' }));

    await waitFor(() => expect(popoverTitle()).toBe('Rapor durumu'));
  });

  it('Tour_sayfa turu yoksa sayfa turu seçeneği görünmez', async () => {
    renderApp(instructor(), '/other', false);

    await userEvent.click(await screen.findByRole('button', { name: 'Yardım ve turlar' }));

    expect(screen.queryByRole('menuitem', { name: 'Bu sayfanın turunu başlat' })).not.toBeInTheDocument();
    expect(screen.getByRole('menuitem', { name: 'Karşılama turunu başlat' })).toBeInTheDocument();
  });

  it('Tour_Turları yeniden etkinleştir tercihi sıfırlar', async () => {
    stored = { tourDisabled: true, completedTours: ['welcome-instructor', 'page-course'] };
    renderApp(instructor(), '/dashboard', false);

    await userEvent.click(await screen.findByRole('button', { name: 'Yardım ve turlar' }));
    await userEvent.click(screen.getByRole('menuitem', { name: 'Turları yeniden etkinleştir' }));

    await waitFor(() => expect(stored).toEqual({ tourDisabled: false, completedTours: [] }));
  });

  it('Tour_Turları yeniden etkinleştir sonrası karşılama turu otomatik açılır', async () => {
    stored = { tourDisabled: true, completedTours: ['welcome-instructor'] };
    renderApp(instructor(), '/dashboard', true);

    await userEvent.click(await screen.findByRole('button', { name: 'Yardım ve turlar' }));
    await userEvent.click(screen.getByRole('menuitem', { name: 'Turları yeniden etkinleştir' }));

    await waitFor(() => expect(popoverTitle()).toBe('Derslerim'));
  });
});

describe('adım listeleri', () => {
  const titles = (user: AuthUser) => welcomeStepsFor(welcomeTourIdFor(user)!).map(step => step.title);

  it('Tour_öğretim elemanı adımları', () => {
    expect(welcomeTourIdFor(instructor())).toBe('welcome-instructor');
    expect(titles(instructor())).toEqual(['Derslerim', 'Rolünüz', 'İşlem Kayıtlarım', 'Soru Bankası', 'Yardım her zaman yanınızda']);
  });

  it('Tour_bölüm başkanı adımları', () => {
    expect(welcomeTourIdFor(head())).toBe('welcome-department-head');
    expect(titles(head())).toEqual(['Rolünüz', 'Bölüm Değerlendirmesi', 'Yeni Ders Ekle', 'Bologna İçe Aktarma', 'Raporlar', 'İşlem kayıtları', 'Yardım her zaman yanınızda']);
  });

  it('Tour_dekan adımları', () => {
    expect(welcomeTourIdFor(dean())).toBe('welcome-dean');
    expect(titles(dean())).toEqual(['Rolünüz', 'Yönetim', 'Bölüm Değerlendirmesi', 'Raporlar', 'İşlem kayıtları', 'Yardım her zaman yanınızda']);
  });

  it('Tour_sistem yöneticisi adımları', () => {
    expect(welcomeTourIdFor(systemAdmin())).toBe('welcome-sysadmin');
    expect(titles(systemAdmin())).toEqual(['Kullanıcılar', 'Teknik Ayarlar', 'Sistem Logları', 'Yardım her zaman yanınızda']);
  });

  it('Tour_rolsüz kullanıcıya karşılama turu yoktur', () => {
    expect(welcomeTourIdFor({ roles: [], managedDepartmentIds: [], managedFacultyIds: [] })).toBeNull();
  });

  it('Tour_sihirbaz turları adım bazlı kimliklere sahiptir ve 2-5 adım içerir', () => {
    const wizardIds = Object.values(PAGE_TOURS).filter(id => id.startsWith('page-exam-wizard-'));

    expect(wizardIds).toEqual([
      'page-exam-wizard-upload',
      'page-exam-wizard-answer-key',
      'page-exam-wizard-matching',
      'page-exam-wizard-grades',
      'page-exam-wizard-outcomes',
    ]);
    wizardIds.forEach(id => expect(PAGE_TOUR_STEPS[id as keyof typeof PAGE_TOUR_STEPS].length).toBeGreaterThanOrEqual(1));
  });

  it('Tour_her sayfa turunun bütün sayfa kimlikleri için adımı vardır', () => {
    Object.values(PAGE_TOURS).forEach(id => expect(PAGE_TOUR_STEPS[id].length).toBeGreaterThan(0));
  });
});

describe('DOM\'da olmayan hedefler', () => {
  it('Tour_olmayan hedefli adım atlanır, tur kırılmadan kalan adımlarla çalışır', async () => {
    document.body.innerHTML = '<div data-tour="b">B</div>';
    const steps = [
      { target: 'yok', title: 'Yok', description: 'x' },
      { target: ['yok-2', 'b'], title: 'Var', description: 'y' },
    ];

    const handle = runTour(steps, () => undefined);

    expect(popoverTitle()).toBe('Var');
    handle?.destroy();
  });

  it('Tour_hiç hedef yoksa tur açılmaz ve hata fırlatmaz', () => {
    document.body.innerHTML = '';
    const steps = [{ target: 'yok', title: 'Yok', description: 'x' }];

    expect(hasVisibleTarget(steps)).toBe(false);
    expect(runTour(steps, () => undefined)).toBeNull();
    expect(popover()).toBeNull();
  });

  it('Tour_aynı öğeyi gösteren yinelenen adımlar tek adıma iner', () => {
    document.body.innerHTML = '<div data-tour="menu-toggle">M</div>';
    const steps = [
      { target: ['nav-a', 'menu-toggle'], title: 'Bir', description: 'x' },
      { target: ['nav-b', 'menu-toggle'], title: 'İki', description: 'y' },
    ];

    const handle = runTour(steps, () => undefined);

    expect(popoverTitle()).toBe('Bir');
    expect(document.querySelector('.driver-popover-next-btn')?.textContent).toBe('Bitir');
    handle?.destroy();
  });
});
