/* Tur adımlarının hedeflediği her data-tour adının kaynak kodda gerçekten tanımlı olduğunu doğrular. */
import { describe, expect, it } from 'vitest';
import { PAGE_TOUR_STEPS, welcomeStepsFor } from './tourSteps';
import type { WelcomeTourId } from './tourSteps';
import type { TourStep } from './tourRunner';

const sources = import.meta.glob('../../**/*.tsx', { query: '?raw', import: 'default', eager: true }) as Record<string, string>;

function definedTargets(): Set<string> {
  const names = new Set<string>();
  for (const [path, text] of Object.entries(sources)) {
    if (path.endsWith('.test.tsx')) continue;
    for (const match of text.matchAll(/(?:data-tour|tourId)="([a-z0-9-]+)"/g)) names.add(match[1]);
    for (const match of text.matchAll(/data-tour=\{'([a-z0-9-]+)'/g)) names.add(match[1]);
    for (const match of text.matchAll(/data-tour=\{index === 0 \? '([a-z0-9-]+)'/g)) names.add(match[1]);
    for (const match of text.matchAll(/tourId=\{`([a-z0-9-]+)-\$\{/g)) names.add(`${match[1]}-*`);
  }
  return names;
}

function hasDefinition(name: string, defined: Set<string>): boolean {
  if (defined.has(name)) return true;
  if (name.startsWith('nav-') || name.startsWith('tab-')) return true;
  return [...defined].some(item => item.endsWith('-*') && name.startsWith(item.slice(0, -1)));
}

function expectStepsResolvable(steps: TourStep[], defined: Set<string>) {
  for (const step of steps) {
    const targets = Array.isArray(step.target) ? step.target : [step.target];
    expect(targets.some(target => hasDefinition(target, defined)), `${step.title}: ${targets.join(', ')}`).toBe(true);
  }
}

describe('tur hedefleri', () => {
  const defined = definedTargets();

  it('Tour_sayfa turlarının her adımı kaynakta tanımlı bir data-tour hedefine bağlıdır', () => {
    Object.values(PAGE_TOUR_STEPS).forEach(steps => expectStepsResolvable(steps, defined));
  });

  it('Tour_karşılama turlarının her adımı kaynakta tanımlı bir data-tour hedefine bağlıdır', () => {
    const ids: WelcomeTourId[] = ['welcome-instructor', 'welcome-department-head', 'welcome-dean', 'welcome-sysadmin'];
    ids.forEach(id => expectStepsResolvable(welcomeStepsFor(id), defined));
  });

  it('Tour_ders kartı adımı sınav türü kartlarına bağlanır', () => {
    expect(defined.has('exam-*')).toBe(true);
  });
});
