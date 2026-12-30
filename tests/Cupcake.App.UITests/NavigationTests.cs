using Cupcake.Core.Navigation;
using Xunit;

namespace Cupcake.App.UITests;

[Collection("Cupcake app")]
public sealed class NavigationTests
{
    [Fact]
    public void EverySectionOpensItsPage()
    {
        using var app = new CupcakeAppDriver();
        app.ContinueOffline();

        foreach (var section in Enum.GetValues<AppSection>().Reverse())
        {
            app.Open(section);
            Assert.Equal(section.Label(), app.SectionTitle);
        }
    }
}
