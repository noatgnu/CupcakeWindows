using Cupcake.Core.Navigation;
using Xunit;

namespace Cupcake.App.UITests;

[Collection("Cupcake app")]
public sealed class EditProtocolTests
{
    [Fact]
    public void AProtocolIsWrittenStepByStep()
    {
        using var app = BrowseTests.OpenSample();
        app.Open(AppSection.Protocols);

        app.PressEdit("New Protocol");
        app.Enter("titleField", "Hot start PCR");
        app.Submit();
        app.WaitForDetail("Hot start PCR");
        app.ChooseEdit("Add Section");
        app.Enter("nameField", "Mix");
        app.Submit();
        app.PressEdit("Add Step, Mix");
        app.Press("PrimaryButton");
        app.WaitForText("What's this step? is needed.");
        app.Type("RichText", "Add the enzyme");
        app.Enter("DurationMinutes", "5");
        app.Submit();
        app.WaitForText("Add the enzyme");

        app.ChooseEdit("Attach Reagent", "step 1");
        app.EnterText("ReagentName", "Taq");
        app.ChooseItem("ReagentUnit", "uL");
        app.EnterNumber("quantityField", 0.5);
        app.Submit();
        app.WaitForText("Taq: 0.5 uL");
        app.ChooseEdit("Remove Reagent", "Taq: 0.5 uL");
        app.Submit();
        app.WaitForNoText("Taq: 0.5 uL");
        app.ChooseEdit("Delete Protocol");
        app.Submit();
        app.WaitForRows(SampleNotebook.Protocol, "Tryptic digest");
    }

    [Fact]
    public void FormattedStepsKeepTheirFormattingWhenEdited()
    {
        const string Html =
            "<h3>Wash</h3><p>Add <strong>5</strong> mL H<sub>2</sub>O, see <a href=\"https://example.org/\">notes</a> now</p><ol><li>Spin</li><li>Rest</li></ol>";
        using var app = BrowseTests.OpenSample();
        app.Restart(() => app.ChangeOfflineNotebook(context =>
        {
            foreach (var step in context.ProtocolSteps)
            {
                step.StepDescription = Html;
            }

            return Task.CompletedTask;
        }));
        app.Open(AppSection.Protocols);
        app.OpenRow(SampleNotebook.Protocol);
        app.PressEdit("Edit Step, step 1");
        app.Type("RichText", "First: ");
        app.Submit();
        app.WaitForText("First: Wash");

        Assert.Contains(
            Html.Replace("Wash", "First: Wash", StringComparison.Ordinal),
            app.ReadOfflineNotebook(context => context.ProtocolSteps.Select(step => step.StepDescription).ToList()));
    }
}
