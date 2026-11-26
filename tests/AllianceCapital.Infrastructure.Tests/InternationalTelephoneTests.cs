using AllianceCapital.Application.Clients;

namespace AllianceCapital.Infrastructure.Tests;
public sealed class InternationalTelephoneTests
{
    [Fact] public void DefaultsAndInternationalNumbersAreValidatedAndNormalized()
    {
        Assert.Equal("BF",InternationalTelephone.Countries[0].Region);
        Assert.Equal(226,InternationalTelephone.Countries[0].CallingCode);
        Assert.Equal("+22670000001",InternationalTelephone.Normalize("70 00 00 01","BF"));
        Assert.Equal("+33612345678",InternationalTelephone.Normalize("06 12 34 56 78","FR"));
        Assert.Equal("FR",InternationalTelephone.RegionForExisting("+33612345678"));
    }
    [Theory]
    [InlineData("+33612345678","BF")]
    [InlineData("123","BF")]
    [InlineData("telephone 70000001","BF")]
    [InlineData("70000001","ZZ")]
    [InlineData("70000001 ext 1","BF")]
    public void RejectsInvalidOrWrongRegion(string number,string region)
        => Assert.Throws<ArgumentException>(()=>InternationalTelephone.Normalize(number,region));
}
