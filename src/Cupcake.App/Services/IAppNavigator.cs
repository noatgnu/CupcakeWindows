using Cupcake.Core.Browsing;
using Cupcake.Core.Editing;

namespace Cupcake.App.Services;

public interface IAppNavigator
{
    void ShowSignIn(string errorMessage = "");

    void ShowShell(bool offersImport = false);

    void ShowSdrfDocuments(DocumentWindow window);

    void ShowRecord(RecordLink link);
}
