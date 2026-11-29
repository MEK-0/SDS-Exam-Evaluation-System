/* Ders ve akademik yıl sorgularını TanStack Query ile sunar. */
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { assignInstructor, createCourse, getAcademicYears, getCourse, getCourses } from '../services/courseApi';

export function useCourses() { return useQuery({ queryKey: ['courses'], queryFn: getCourses, retry: false }); }
export function useCourse(courseId: string) { return useQuery({ queryKey: ['courses', courseId], queryFn: () => getCourse(courseId), enabled: Boolean(courseId), retry: false }); }
export function useAcademicYears() { return useQuery({ queryKey: ['academic-years'], queryFn: getAcademicYears, retry: false }); }
export function useCreateCourse() { const queryClient = useQueryClient(); return useMutation({ mutationFn: createCourse, onSuccess: () => queryClient.invalidateQueries({ queryKey: ['courses'] }) }); }
export function useCreateCourseWithInstructor() { const queryClient = useQueryClient(); return useMutation({ mutationFn: async (input: { code: string; name: string; academicYearId: string; instructorId: string }) => { const course = await createCourse({ code: input.code, name: input.name, academicYearId: input.academicYearId }); if (input.instructorId) await assignInstructor(course.id, input.instructorId); return course; }, onSettled: () => queryClient.invalidateQueries({ queryKey: ['courses'] }) }); }
