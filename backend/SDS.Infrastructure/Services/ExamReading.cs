// Bir sınavın analiz ekranı değerlerini, soru yanıtlarını ve öğrenci ayrıntısını rapor servislerine taşır.
using SDS.Application.Analysis;
using SDS.Domain.Entities;

namespace SDS.Infrastructure.Services;

internal sealed record ExamReading(
    Guid ExamId,
    ExamType ExamType,
    DateOnly? ExamDate,
    string? EvaluationNote,
    AnalysisResponse Overview,
    IReadOnlyDictionary<int, IReadOnlyList<ItemResponseInput>> Responses,
    Func<Guid, AnalysisStudentDetailResponse?> Detail);
