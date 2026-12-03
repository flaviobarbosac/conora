using Conora.Domain.Services;
using Xunit;

namespace Conora.UnitTests;

public class AcquisitionClassifierTests
{
    [Theory]
    [InlineData(null, AcquisitionClassifier.Organic)]
    [InlineData("", AcquisitionClassifier.Organic)]
    [InlineData("utm_source=google-play&utm_medium=organic", AcquisitionClassifier.Organic)]
    [InlineData("utm_source=facebook&utm_campaign=ep2", AcquisitionClassifier.Meta)]
    [InlineData("utm_source=instagram&utm_medium=paid", AcquisitionClassifier.Meta)]
    [InlineData("fbclid=abc", AcquisitionClassifier.Meta)]
    [InlineData("utm_source=youtube&utm_medium=cpc", AcquisitionClassifier.Youtube)]
    [InlineData("gclid=xyz&utm_source=google", AcquisitionClassifier.Google)]
    [InlineData("weird-campaign-xyz", AcquisitionClassifier.Unknown)]
    public void Classify_maps_known_sources(string? raw, string expected)
        => Assert.Equal(expected, AcquisitionClassifier.Classify(raw));
}
