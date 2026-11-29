/* Giriş sonrası açılacak sayfayı rolden belirler: yalnız Admin yönetim paneline gider. */
export function homePathFor(role: string | null | undefined): string {
  return role === 'Admin' ? '/yonetim' : '/dashboard';
}
