using Cupcake.Core.Navigation;
using Xunit;

namespace Cupcake.App.UITests;

[Collection("Cupcake app")]
public sealed class EditStorageTests
{
    private const string Pixel =
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==";

    [Fact]
    public void AReagentIsStoredUsedAndDeleted()
    {
        using var app = BrowseTests.OpenSample();
        var picture = Path.Combine(app.OfflinePaths.Directory, "tube.png");
        File.WriteAllBytes(picture, Convert.FromBase64String(Pixel));
        app.Open(AppSection.Inventory);
        app.OpenRow(SampleNotebook.Freezer);
        app.OpenRow(SampleNotebook.Shelf);

        app.PressEdit("Add Reagent");
        app.EnterText("ReagentName", "Trypsin");
        app.ChooseItem("ReagentUnit", "ug");
        app.EnterNumber("quantityField", 20);
        app.Toggle("expiresField");
        app.Press("PrimaryButton");
        app.WaitForText("Choose the expiration date.");
        app.Toggle("expiresField");
        app.Enter("FilePath", app.OfflinePaths.DatabaseFile);
        app.Press("PrimaryButton");
        app.WaitForText("Cupcake can't open that picture.");
        app.Enter("FilePath", picture);
        app.Submit();
        app.WaitForDetail("Trypsin");
        app.WaitForPicture("Picture of Trypsin");

        app.PressEdit("Record Action");
        app.EnterNumber("quantityField", 5);
        app.Submit();
        app.WaitForText("Reserve 5 ug");
        app.WaitForText("15 ug");
        app.ChooseEdit("Edit Reagent");
        app.Toggle("removePhotoField");
        app.EnterNumber("lowStockField", 16);
        app.Submit();
        app.WaitForText("Low stock");
        app.WaitForText("16 ug");
        app.ChooseEdit("Delete Stored Reagent");
        app.Submit();
        app.WaitForRows("Urea");
    }
}
