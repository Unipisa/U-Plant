namespace UPlant.Mobile;

public sealed class App : Application
{
    protected override Window CreateWindow(IActivationState? activationState)
    {
        var page = new MainPage();
        NavigationPage.SetHasNavigationBar(page, false);
        var window = new Window(new NavigationPage(page));
        window.Resumed += async (_, _) => await page.RefreshProfileAsync();
        return window;
    }
}
