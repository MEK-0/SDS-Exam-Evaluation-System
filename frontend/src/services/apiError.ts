// API hata yanıtının mesajını ve satır bazlı hata listesini taşır.
export class ApiError extends Error {
  readonly errors: string[];

  constructor(message: string, errors: string[] = []) {
    super(message);
    this.name = 'ApiError';
    this.errors = errors;
  }
}
