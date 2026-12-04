// Hesaplanan notun, eşleştirme ya da cevap anahtarı değişikliğinden önce üretilip üretilmediğini belirler.
using SDS.Domain.Entities;

namespace SDS.Infrastructure.Services;

internal static class ResultFreshness
{
    public const string StaleMessage = "Notlar güncel değil. Sınavı tamamlamadan önce Not Düzenleme adımında notları yeniden hesaplayın.";

    public static bool IsOutdated(ExamResult result, Exam exam, ExamAnswerKey key)
    {
        return result.CalculatedAt < exam.MatchingUpdatedAt || result.CalculatedAt < key.UpdatedAt;
    }
}
