// API hata yanıtının mesajını, durum kodunu, onay ayrıntısını ve satır bazlı hata listesini taşır.
export class ApiError extends Error {
  readonly errors: string[];
  readonly status: number | null;
  readonly data: unknown;

  constructor(message: string, errors: string[] = [], status: number | null = null, data: unknown = null) {
    super(message);
    this.name = 'ApiError';
    this.errors = errors;
    this.status = status;
    this.data = data;
  }
}

function readCount(error: unknown, key: string): number | null {
  if (!(error instanceof ApiError) || error.status !== 409) return null;
  const data = error.data;
  if (typeof data !== 'object' || data === null) return null;
  const value = (data as Record<string, unknown>)[key];
  return typeof value === 'number' ? value : null;
}

export function readGradeRemovalCount(error: unknown): number | null {
  return readCount(error, 'gradedStudentCount');
}

export function readScoreResetCount(error: unknown): number | null {
  return readCount(error, 'enteredStudentCount');
}

export function readScoreRemovalCount(error: unknown): number | null {
  return readCount(error, 'questionScoreCount');
}

export function readOverrideReplacementCount(error: unknown): number | null {
  return readCount(error, 'overriddenStudentCount');
}

export function readServerMessage(error: unknown, fallback: string): string {
  if (error instanceof ApiError) {
    const isTransportMessage = error.status === null || error.message.startsWith('Request failed');
    return isTransportMessage ? fallback : error.message;
  }
  return error instanceof Error && error.message ? error.message : fallback;
}
