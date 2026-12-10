/* Ders üzerinde yazma yetkisi olmayan kullanıcıya salt okunur erişimini bildiren kısa bilgi şeridi sunar. */
export const READ_ONLY_MESSAGE = 'Bu derste salt okunur erişiminiz var.';
export const REPORT_LOCKED_MESSAGE = 'Rapor bölüm başkanlığına gönderildi. Değişiklik için raporu geri çekin veya revizyon bekleyin.';

export function ReadOnlyNotice({ message = READ_ONLY_MESSAGE }: { message?: string }) {
  return (
    <p role="status" className="mb-4 rounded-lg border border-sky-100 bg-sky-50 px-4 py-2 text-sm text-sky-800">
      {message}
    </p>
  );
}
