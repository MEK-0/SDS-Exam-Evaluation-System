// Koordinatör unvanlarının yazım biçiminden bağımsız ayıklandığını doğrular.
using SDS.Application.Bologna;
using Xunit;

namespace SDS.Tests;

public sealed class CoordinatorTitleTests
{
    [Theory]
    [InlineData("Dr. Kurgu Örnekoğlu")]
    [InlineData("DR. KURGU ÖRNEKOĞLU")]
    [InlineData("Prof. Dr. Kurgu Örnekoğlu")]
    [InlineData("Doç. Dr. Kurgu Örnekoğlu")]
    [InlineData("Dr. Öğr. Üyesi Kurgu Örnekoğlu")]
    [InlineData("Arş. Gör. Kurgu Örnekoğlu")]
    [InlineData("Öğretim Görevlisi Kurgu Örnekoğlu")]
    [InlineData("Kurgu Örnekoğlu")]
    public void Y2_10_TitleIsStrippedRegardlessOfLetterCase(string fullName)
    {
        Assert.Equal("kurgu.ornekoglu@sds.local", CoordinatorNames.ResolveUsername(null, fullName));
    }
}
