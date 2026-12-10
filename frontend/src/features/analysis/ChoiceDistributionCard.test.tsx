// Şık dağılımı kartında birden fazla kitapçığın referans şıklarıyla birleşik tek satır olarak gösterilmesini ve kitapçık bazlı dökümün açılmasını doğrular.
import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import type { Choice, ChoiceDistribution } from '../../types/api';
import { ChoiceDistributionCard } from './ChoiceDistributionCard';

const choices = (counts: number[], correct: string): Choice[] => ['A', 'B', 'C', 'D', 'E'].map((option, index) => ({
  option,
  count: counts[index],
  percentage: counts[index] * 25,
  isCorrect: option === correct,
}));

const merged: ChoiceDistribution = {
  questionNumber: 13,
  bookletCode: 'A',
  choices: choices([2, 0, 2, 0, 0], 'A'),
  blankCount: 0,
  participatingCount: 4,
  booklets: [
    { bookletCode: 'A', bookletQuestionNumber: 13, choices: choices([1, 0, 1, 0, 0], 'A'), blankCount: 0, participatingCount: 2 },
    { bookletCode: 'B', bookletQuestionNumber: 6, choices: choices([1, 1, 0, 0, 0], 'B'), blankCount: 0, participatingCount: 2 },
  ],
};

const single: ChoiceDistribution = {
  questionNumber: 1,
  bookletCode: 'A',
  choices: choices([1, 0, 0, 0, 0], 'A'),
  blankCount: 0,
  participatingCount: 1,
  booklets: [{ bookletCode: 'A', bookletQuestionNumber: 1, choices: choices([1, 0, 0, 0, 0], 'A'), blankCount: 0, participatingCount: 1 }],
};

describe('ChoiceDistributionCard', () => {
  it('M9_11_ShowsOneMergedRowPerQuestionWithReferenceLetters', () => {
    render(<ChoiceDistributionCard items={[merged]} />);

    expect(screen.getByText('S13 · Tüm kitapçıklar (A şıklarıyla)')).toBeInTheDocument();
    expect(screen.getAllByText(/^S13 ·/)).toHaveLength(1);
    expect(screen.getByText(/referans kitapçığın şık harfleriyle tek satırda sayılır/)).toBeInTheDocument();
  });

  it('M9_11_BookletBreakdownIsExpandableAndKeepsOwnLetters', async () => {
    const user = userEvent.setup();
    render(<ChoiceDistributionCard items={[merged]} />);

    const details = screen.getByText('Kitapçık bazlı döküm (S13)').closest('details') as HTMLElement;
    expect(details).not.toHaveAttribute('open');
    await user.click(screen.getByText('Kitapçık bazlı döküm (S13)'));

    expect(details).toHaveAttribute('open');
    expect(within(details).getByText(/B kitapçığı · soru 6 · 2 öğrenci/)).toBeInTheDocument();
    expect(within(details).getByText(/A kitapçığı · soru 13 · 2 öğrenci/)).toBeInTheDocument();
  });

  it('M9_11_SingleBookletRowKeepsTheOldTitleAndHasNoBreakdown', () => {
    render(<ChoiceDistributionCard items={[single]} />);

    expect(screen.getByText('S1 · A Kitapçığı')).toBeInTheDocument();
    expect(screen.queryByText(/Kitapçık bazlı döküm/)).not.toBeInTheDocument();
  });
});
