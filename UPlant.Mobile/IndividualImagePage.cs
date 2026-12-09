namespace UPlant.Mobile;

internal sealed class IndividualImagePage : ContentPage
{
    private readonly string _path;
    private readonly Image _preview;

    public IndividualImagePage(string name, string path, Func<string, string> translate)
    {
        _path = path;
        Title = name;
        NavigationPage.SetHasNavigationBar(this, false);
        SafeAreaEdges = SafeAreaEdges.All;
        BackgroundColor = Colors.White;

        var close = new Button
        {
            Text = translate("IndividualCloseAttachment"), HorizontalOptions = LayoutOptions.Start,
            TextColor = Colors.White, BackgroundColor = Color.FromArgb("#1C4836"), MinimumHeightRequest = 46
        };
        close.Clicked += async (_, _) =>
        {
            close.IsEnabled = false;
            await Navigation.PopAsync(animated: false);
        };
        var header = new VerticalStackLayout
        {
            Spacing = 8, Children = { close, new Label { Text = name, TextColor = Color.FromArgb("#20362D"), FontAttributes = FontAttributes.Bold } }
        };
        _preview = new Image { Source = ImageSource.FromFile(path), Aspect = Aspect.AspectFit };
        SemanticProperties.SetDescription(_preview, name);
        var layout = new Grid { Padding = new Thickness(18, 12), RowSpacing = 10,
            RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star) } };
        layout.Add(header, 0, 0);
        layout.Add(_preview, 0, 1);
        Content = layout;
    }

    protected override void OnNavigatedFrom(NavigatedFromEventArgs args)
    {
        _preview.Source = null;
        AttachmentCache.Delete(_path);
        base.OnNavigatedFrom(args);
    }
}
