/* Tek seferde tek tur çalıştırır; otomatik başlatmayı tercihlere göre yönetir ve "?" menüsüne eylemleri sunar. */
import { createContext, useCallback, useContext, useEffect, useMemo, useRef, useState } from 'react';
import type { PropsWithChildren } from 'react';
import { useLocation, useNavigate } from 'react-router-dom';
import { homePathFor } from '../../app/homePath';
import { useTourPreferences, useUpdateTourPreferences } from '../../hooks/useTour';
import { useSessionToken } from '../../hooks/useSessionToken';
import { authStore } from '../../services/authStore';
import { hasVisibleTarget, runTour } from './tourRunner';
import type { TourHandle, TourOutcome, TourStep } from './tourRunner';
import { PAGE_TOUR_STEPS, welcomeStepsFor, welcomeTourIdFor } from './tourSteps';
import type { PageTourId } from './tourSteps';

interface PendingStart {
  id: string;
  steps: TourStep[];
  welcome: boolean;
  path: string;
}

interface PageRegistration {
  id: PageTourId;
}

export interface TourContextValue {
  available: boolean;
  hasPageTour: boolean;
  hasWelcomeTour: boolean;
  startPageTour: () => void;
  startWelcomeTour: () => void;
  reenableTours: () => void;
  registerPageTour: (id: PageTourId) => () => void;
}

const UNAVAILABLE: TourContextValue = {
  available: false,
  hasPageTour: false,
  hasWelcomeTour: false,
  startPageTour: () => undefined,
  startWelcomeTour: () => undefined,
  reenableTours: () => undefined,
  registerPageTour: () => () => undefined,
};

const TourContext = createContext<TourContextValue>(UNAVAILABLE);

export function useTourControls(): TourContextValue {
  return useContext(TourContext);
}

const POLL_INTERVAL_MS = 250;
const POLL_ATTEMPTS = 16;

export function defaultAutoStart(): boolean {
  return import.meta.env.MODE !== 'test';
}

export function TourProvider({ children, autoStart = defaultAutoStart() }: PropsWithChildren<{ autoStart?: boolean }>) {
  const token = useSessionToken();
  const user = token ? authStore.getUser() : null;
  const location = useLocation();
  const navigate = useNavigate();
  const preferenceUserId = user && !user.mustChangePassword ? user.id : null;
  const preferences = useTourPreferences(preferenceUserId);
  const { update } = useUpdateTourPreferences(preferenceUserId);
  const [page, setPage] = useState<PageRegistration | null>(null);
  const [pending, setPending] = useState<PendingStart | null>(null);
  const activeRef = useRef<TourHandle | null>(null);
  const suppressedPageKeyRef = useRef<string | null>(null);
  const welcomeId = welcomeTourIdFor(user);
  const homePath = user ? homePathFor(user) : '/dashboard';
  const onWelcomePath = location.pathname === '/dashboard' || location.pathname === homePath;
  const blocked = !user || user.mustChangePassword || location.pathname === '/change-password';

  const stopActive = useCallback(() => {
    const handle = activeRef.current;
    activeRef.current = null;
    handle?.destroy();
  }, []);

  const settle = useCallback((id: string, outcome: TourOutcome) => {
    activeRef.current = null;
    if (outcome === 'never') {
      update(current => ({ ...current, tourDisabled: true }));
      return;
    }
    update(current => ({
      ...current,
      completedTours: current.completedTours.includes(id) ? current.completedTours : [...current.completedTours, id],
    }));
  }, [update]);

  const begin = useCallback((id: string, steps: TourStep[]): boolean => {
    if (activeRef.current) return false;
    const handle = runTour(steps, outcome => settle(id, outcome));
    activeRef.current = handle;
    return handle !== null;
  }, [settle]);

  useEffect(() => {
    stopActive();
    setPending(current => (current?.path === location.pathname ? current : null));
  }, [location.pathname, stopActive]);

  useEffect(() => stopActive, [stopActive]);

  useEffect(() => {
    if (blocked) return undefined;
    const data = preferences.data;
    let candidate: PendingStart | null = pending;
    if (!candidate && autoStart && data && !data.tourDisabled) {
      if (welcomeId && onWelcomePath && !data.completedTours.includes(welcomeId)) {
        candidate = { id: welcomeId, steps: welcomeStepsFor(welcomeId), welcome: true, path: location.pathname };
      } else if (page && !data.completedTours.includes(page.id) && suppressedPageKeyRef.current !== location.key) {
        candidate = { id: page.id, steps: PAGE_TOUR_STEPS[page.id], welcome: false, path: location.pathname };
      }
    }
    if (!candidate) return undefined;
    const chosen = candidate;
    let attempts = 0;
    let timer: ReturnType<typeof setTimeout> | undefined;
    const attempt = () => {
      if (activeRef.current) return;
      if (hasVisibleTarget(chosen.steps)) {
        if (chosen.welcome) suppressedPageKeyRef.current = location.key;
        if (chosen === pending) setPending(null);
        begin(chosen.id, chosen.steps);
        return;
      }
      attempts += 1;
      if (attempts < POLL_ATTEMPTS) timer = setTimeout(attempt, POLL_INTERVAL_MS);
      else if (chosen === pending) setPending(null);
    };
    timer = setTimeout(attempt, 0);
    return () => {
      if (timer) clearTimeout(timer);
    };
  }, [autoStart, begin, blocked, location.key, onWelcomePath, page, pending, preferences.data, welcomeId]);

  const startPageTour = useCallback(() => {
    if (!page) return;
    stopActive();
    setPending({ id: page.id, steps: PAGE_TOUR_STEPS[page.id], welcome: false, path: location.pathname });
  }, [location.pathname, page, stopActive]);

  const startWelcomeTour = useCallback(() => {
    if (!welcomeId) return;
    stopActive();
    const path = onWelcomePath ? location.pathname : homePath;
    if (!onWelcomePath) navigate(homePath);
    setPending({ id: welcomeId, steps: welcomeStepsFor(welcomeId), welcome: true, path });
  }, [homePath, location.pathname, navigate, onWelcomePath, stopActive, welcomeId]);

  const reenableTours = useCallback(() => {
    update(() => ({ tourDisabled: false, completedTours: [] }));
  }, [update]);

  const registerPageTour = useCallback((id: PageTourId) => {
    setPage(current => (current?.id === id ? current : { id }));
    return () => setPage(current => (current?.id === id ? null : current));
  }, []);

  const value = useMemo<TourContextValue>(() => ({
    available: Boolean(user) && !blocked && Boolean(preferences.data),
    hasPageTour: page !== null,
    hasWelcomeTour: welcomeId !== null,
    startPageTour,
    startWelcomeTour,
    reenableTours,
    registerPageTour,
  }), [blocked, page, preferences.data, reenableTours, registerPageTour, startPageTour, startWelcomeTour, user, welcomeId]);

  return <TourContext.Provider value={value}>{children}</TourContext.Provider>;
}
