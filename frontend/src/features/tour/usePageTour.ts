/* Sayfanın tur kimliğini TourProvider'a bildirir; sağlayıcı yoksa hiçbir şey yapmaz. */
import { useEffect } from 'react';
import { useTourControls } from './TourProvider';
import type { PageTourId } from './tourSteps';

export function usePageTour(id: PageTourId) {
  const { registerPageTour } = useTourControls();
  useEffect(() => registerPageTour(id), [id, registerPageTour]);
}
