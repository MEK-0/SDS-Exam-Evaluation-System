// Boş optik form indirme işlemini TanStack Query mutation'ı olarak sunar.
import { useMutation } from '@tanstack/react-query';
import { downloadOpticalForm, type OpticalFormRequest } from '../services/opticalFormApi';

export function useDownloadOpticalForm() {
  return useMutation({ mutationFn: (request: OpticalFormRequest) => downloadOpticalForm(request) });
}
