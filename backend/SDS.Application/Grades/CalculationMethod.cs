// Sonuçlarla saklanan hesaplama yöntemi sürümünü ve desteklenen sürümleri tanımlar.
namespace SDS.Application.Grades;

public static class CalculationMethod
{
    public const int Current = 1;

    public static void EnsureSupported(int version)
    {
        if (version != 1) throw new InvalidOperationException($"Bu sonuç bilinmeyen bir hesaplama yöntemi sürümüyle (sürüm {version}) saklanmış; güncel yöntemle hesaplanamaz.");
    }
}
