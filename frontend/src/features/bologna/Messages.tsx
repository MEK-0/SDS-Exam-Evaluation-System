// Bologna ekranındaki ortak hata ve uyarı kutularını sunar.
import type { PropsWithChildren } from 'react';
import { ApiError } from '../../services/apiError';

export function ErrorBox({ error }: { error: Error }) {
  const details = error instanceof ApiError ? error.errors : [];
  return (
    <div role="alert" className="rounded-lg border border-red-100 bg-red-50 p-3 text-sm text-red-700">
      <p>{error.message}</p>
      {details.length > 0 && (
        <ul className="mt-2 max-h-48 list-disc overflow-y-auto pl-5">
          {details.map((detail, index) => <li key={index}>{detail}</li>)}
        </ul>
      )}
    </div>
  );
}

export function WarningBox({ children }: PropsWithChildren) {
  return <div className="rounded-lg border border-amber-100 bg-amber-50 p-3 text-sm text-amber-800">{children}</div>;
}

export function SuccessBox({ children }: PropsWithChildren) {
  return <div role="status" className="rounded-lg border border-green-100 bg-green-50 p-3 text-sm text-green-700">{children}</div>;
}
