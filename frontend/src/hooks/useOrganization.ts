// Kurum hiyerarşisi sorgusunu ve Dekanlık yönetim işlemlerini TanStack Query ile sunar.
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import * as organizationApi from '../services/organizationApi';
import type { TermSeason, TermStatus } from '../types/api';

const ORGANIZATION_KEY = ['organization'];

export function useOrganization(enabled = true) {
  return useQuery({ queryKey: ORGANIZATION_KEY, queryFn: organizationApi.getOrganization, enabled, retry: false });
}

export function useOrganizationActions() {
  const queryClient = useQueryClient();
  const onSuccess = async () => {
    await queryClient.invalidateQueries({ queryKey: ORGANIZATION_KEY });
    await queryClient.invalidateQueries({ queryKey: ['academic-years'] });
  };
  return {
    createYear: useMutation({ mutationFn: organizationApi.createAcademicYear, onSuccess }),
    createTerm: useMutation({
      mutationFn: (input: { academicYearId: string; season: TermSeason }) => organizationApi.createTerm(input),
      onSuccess,
    }),
    changeTermStatus: useMutation({
      mutationFn: (input: { termId: string; status: TermStatus }) => organizationApi.changeTermStatus(input.termId, input.status),
      onSuccess,
    }),
    createDepartment: useMutation({
      mutationFn: (input: { facultyId: string; name: string }) => organizationApi.createDepartment(input.facultyId, input.name),
      onSuccess,
    }),
    renameDepartment: useMutation({
      mutationFn: (input: { departmentId: string; name: string }) => organizationApi.renameDepartment(input.departmentId, input.name),
      onSuccess,
    }),
    assignHead: useMutation({
      mutationFn: (input: { departmentId: string; userId: string }) => organizationApi.assignDepartmentHead(input.departmentId, input.userId),
      onSuccess,
    }),
    removeHead: useMutation({
      mutationFn: (input: { departmentId: string; userId: string }) => organizationApi.removeDepartmentHead(input.departmentId, input.userId),
      onSuccess,
    }),
    grantDean: useMutation({
      mutationFn: (input: { facultyId: string; userId: string }) => organizationApi.grantDean(input.facultyId, input.userId),
      onSuccess,
    }),
    revokeDean: useMutation({
      mutationFn: (input: { facultyId: string; userId: string }) => organizationApi.revokeDean(input.facultyId, input.userId),
      onSuccess,
    }),
  };
}
