// Yönetim paneli sekmelerinde ortak hata mesajı kartını sunar.
export function ErrorText({ error }: { error: unknown }) {
  const message = error instanceof Error ? error.message : 'İşlem sırasında hata oluştu.';
  return <p className="m-5 rounded-lg border border-red-100 bg-red-50 p-3 text-sm text-red-700" role="alert">{message}</p>;
}
