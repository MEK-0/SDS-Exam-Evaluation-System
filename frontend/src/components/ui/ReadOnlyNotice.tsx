/* Ders üzerinde yazma yetkisi olmayan kullanıcıya salt okunur erişimini bildiren kısa bilgi şeridi sunar. */
export function ReadOnlyNotice() {
  return (
    <p role="status" className="mb-4 rounded-lg border border-sky-100 bg-sky-50 px-4 py-2 text-sm text-sky-800">
      Bu derste salt okunur erişiminiz var.
    </p>
  );
}
