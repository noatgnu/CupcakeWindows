using Cupcake.Core.Navigation;
using Xunit;

namespace Cupcake.Core.Tests.Navigation;

public sealed class AppSectionTests
{
    [Fact]
    public void EverySectionHasADistinctLabel()
    {
        var labels = Enum.GetValues<AppSection>().Select(section => section.Label()).ToList();

        Assert.All(labels, label => Assert.False(string.IsNullOrWhiteSpace(label)));
        Assert.Equal(labels.Count, labels.Distinct().Count());
    }

    [Fact]
    public void UndefinedSectionIsRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ((AppSection)999).Label());
    }
}
