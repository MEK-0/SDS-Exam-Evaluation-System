/* Ders ve akademik yıl sorgularını TanStack Query ile sunar. */
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { addAssistant, assignInstructor, createCourse, getAcademicYears, getAssistantCandidates, getCourse, getCourses, getCourseStaff, removeAssistant } from '../services/courseApi';

export function useCourses() { return useQuery({ queryKey: ['courses'], queryFn: getCourses, retry: false }); }
export function useCourse(courseId: string) { return useQuery({ queryKey: ['courses', courseId], queryFn: () => getCourse(courseId), enabled: Boolean(courseId), retry: false }); }
export function useAcademicYears() { return useQuery({ queryKey: ['academic-years'], queryFn: getAcademicYears, retry: false }); }
export function useCreateCourse() { const queryClient = useQueryClient(); return useMutation({ mutationFn: createCourse, onSuccess: () => queryClient.invalidateQueries({ queryKey: ['courses'] }) }); }
export function useCreateCourseWithInstructor() { const queryClient = useQueryClient(); return useMutation({ mutationFn: async (input: { code: string; name: string; academicYearId: string; departmentId?: string; instructorId: string }) => { const course = await createCourse({ code: input.code, name: input.name, academicYearId: input.academicYearId, departmentId: input.departmentId }); if (input.instructorId) await assignInstructor(course.id, input.instructorId); return course; }, onSettled: () => queryClient.invalidateQueries({ queryKey: ['courses'] }) }); }

export function useCourseStaff(courseId: string) {
  return useQuery({ queryKey: ['course-staff', courseId], queryFn: () => getCourseStaff(courseId), enabled: Boolean(courseId), retry: false });
}

export function useAssistantActions(courseId: string) {
  const queryClient = useQueryClient();
  const onSuccess = () => queryClient.invalidateQueries({ queryKey: ['course-staff', courseId] });
  return {
    add: useMutation({ mutationFn: (userId: string) => addAssistant(courseId, userId), onSuccess }),
    remove: useMutation({ mutationFn: (userId: string) => removeAssistant(courseId, userId), onSuccess }),
  };
}

export const ASSISTANT_SEARCH_MIN_LENGTH = 3;

export function useAssistantCandidates(courseId: string, search: string) {
  return useQuery({
    queryKey: ['assistant-candidates', courseId, search],
    queryFn: () => getAssistantCandidates(courseId, search),
    enabled: Boolean(courseId) && search.length >= ASSISTANT_SEARCH_MIN_LENGTH,
    retry: false,
  });
}
