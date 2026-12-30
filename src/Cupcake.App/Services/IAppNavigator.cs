namespace Cupcake.App.Services;

public interface IAppNavigator
{
    void ShowSignIn(string errorMessage = "");

    void ShowShell();
}
