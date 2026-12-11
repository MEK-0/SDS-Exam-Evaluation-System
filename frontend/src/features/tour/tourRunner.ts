/* driver.js'i sarar: DOM'da olmayan adımları atlar, Geri/İleri/Atla/Bitir ve "Bir daha gösterme" kontrollerini ekler. */
import { driver } from 'driver.js';
import type { DriveStep } from 'driver.js';
import 'driver.js/dist/driver.css';
import './TourPopover.css';

export interface TourStep {
  target: string | string[];
  title: string;
  description: string;
}

export type TourOutcome = 'done' | 'skip' | 'never';

export interface TourHandle {
  destroy: () => void;
}

export function targetSelector(name: string): string {
  return `[data-tour="${name}"]`;
}

function isVisible(element: Element): boolean {
  if (typeof navigator !== 'undefined' && navigator.userAgent.includes('jsdom')) return true;
  return element.getClientRects().length > 0;
}

function findTarget(target: string | string[], used: Set<Element>): Element | null {
  const names = Array.isArray(target) ? target : [target];
  for (const name of names) {
    const element = document.querySelector(targetSelector(name));
    if (element && isVisible(element) && !used.has(element)) return element;
  }
  return null;
}

export function resolveSteps(steps: TourStep[]): DriveStep[] {
  const used = new Set<Element>();
  const resolved: DriveStep[] = [];
  for (const step of steps) {
    const element = findTarget(step.target, used);
    if (!element) continue;
    used.add(element);
    resolved.push({ element, popover: { title: step.title, description: step.description } });
  }
  return resolved;
}

export function hasVisibleTarget(steps: TourStep[]): boolean {
  return resolveSteps(steps).length > 0;
}

export function runTour(steps: TourStep[], onSettled: (outcome: TourOutcome) => void): TourHandle | null {
  const resolved = resolveSteps(steps);
  if (resolved.length === 0) return null;
  let settled = false;
  const settle = (outcome: TourOutcome) => {
    if (settled) return;
    settled = true;
    onSettled(outcome);
  };
  const instance = driver({
    steps: resolved,
    showProgress: true,
    progressText: '{{current}} / {{total}}',
    nextBtnText: 'İleri',
    prevBtnText: 'Geri',
    doneBtnText: 'Bitir',
    showButtons: ['previous', 'next'],
    allowClose: true,
    smoothScroll: true,
    stagePadding: 6,
    popoverClass: 'sds-tour-popover',
    onPopoverRender: popover => {
      const extras = document.createElement('div');
      extras.className = 'sds-tour-extras';
      const label = document.createElement('label');
      const checkbox = document.createElement('input');
      checkbox.type = 'checkbox';
      checkbox.setAttribute('aria-label', 'Bir daha gösterme');
      checkbox.addEventListener('change', () => {
        if (!checkbox.checked) return;
        settle('never');
        instance.destroy();
      });
      label.append(checkbox, document.createTextNode('Bir daha gösterme'));
      const skip = document.createElement('button');
      skip.type = 'button';
      skip.textContent = 'Atla';
      skip.addEventListener('click', () => {
        settle('skip');
        instance.destroy();
      });
      extras.append(label, skip);
      popover.wrapper.appendChild(extras);
    },
    onDestroyed: (_element, _step, options) => {
      if (options.reason === 'done') settle('done');
      else if (options.reason === 'close' || options.reason === 'escape' || options.reason === 'overlay') settle('skip');
    },
  });
  instance.drive();
  return { destroy: () => instance.destroy() };
}
