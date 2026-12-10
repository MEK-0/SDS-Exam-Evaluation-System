/* Salt okunur (canEdit=false) derste yazma butonlarının DOM içinde bulunmadığını ve şeridin göründüğünü doğrular. */
import { render, screen } from '@testing-library/react';
import { FileText } from 'lucide-react';
import { describe, expect, it } from 'vitest';
import { ReadOnlyNotice } from '../../components/ui/ReadOnlyNotice';
import { ExamTypeCard } from './ExamTypeCard';

const noop = () => undefined;

describe('salt okunur ders', () => {
  it('ROL_ReadOnlyNoticeText', () => {
    render(<ReadOnlyNotice />);
    expect(screen.getByRole('status')).toHaveTextContent('Bu derste salt okunur erişiminiz var.');
  });

  it('ROL_ExamTypeCardHidesWriteMenuItemsWhenCannotEdit', () => {
    render(
      <ExamTypeCard label="Vize" icon={FileText} tone="bg-brand-50" exams={[]} isMenuOpen canEdit={false} onToggleMenu={noop} onNew={noop} onEdit={noop} onAnalysis={noop} />,
    );
    expect(screen.queryByText('Yeni Sınav Girişi')).not.toBeInTheDocument();
    expect(screen.queryByText('Sınavı Düzenle')).not.toBeInTheDocument();
  });
});
