using System.Net;
using System.Text.Json;
using Microsoft.Maui.Controls.Shapes;

namespace UPlant.Mobile;

internal sealed class RoutesPage : ContentPage
{
    private static readonly Color Ink = Color.FromArgb("#20362D");
    private static readonly Color Green = Color.FromArgb("#1C4836");
    private static readonly Color Red = Color.FromArgb("#981B24");
    private readonly MobileSession _session;
    private readonly string _culture;
    private readonly Func<string, string> _translate;
    private readonly RouteSummary? _route;
    private readonly VerticalStackLayout _body = new() { Spacing = 10 };
    private readonly Label _feedback = new() { TextColor = Ink, IsVisible = false };
    private readonly Button _retry;
    private CancellationTokenSource? _request;
    private bool _opening;

    public RoutesPage(MobileSession session, string culture, Func<string, string> translate, RouteSummary? route = null)
    {
        _session = session;
        _culture = culture;
        _translate = translate;
        _route = route;
        Title = route?.Title ?? translate("Routes");
        NavigationPage.SetHasNavigationBar(this, false);
        SafeAreaEdges = SafeAreaEdges.All;
        BackgroundColor = Colors.White;

        var back = MakeButton(translate(route == null ? "BackToMenu" : "RouteBackToList"), async () =>
        {
            if (Navigation.NavigationStack.Count > 1)
            {
                await Navigation.PopAsync(animated: false);
            }
        }, secondary: true);
        back.HorizontalOptions = LayoutOptions.Start;
        _retry = MakeButton(translate("IndividualRetry"), LoadAsync, secondary: true);
        _retry.IsVisible = false;
        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = new Thickness(18, 8, 18, 24), Spacing = 12,
                Children = { back, _feedback, _retry, _body }
            }
        };
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await LoadAsync();
    }

    protected override void OnDisappearing()
    {
        _request?.Cancel();
        base.OnDisappearing();
    }

    private async Task LoadAsync()
    {
        if (_request != null) return;
        using var request = new CancellationTokenSource();
        _request = request;
        _retry.IsVisible = false;
        _body.Children.Clear();
        _body.Children.Add(Heading(Title));
        SetFeedback("RouteLoading");
        try
        {
            if (_route is { } route)
            {
                var details = await _session.RouteAsync(route.Id, _culture, request.Token);
                request.Token.ThrowIfCancellationRequested();
                RenderDetails(route, details);
            }
            else
            {
                var routes = await _session.RoutesAsync(_culture, request.Token);
                request.Token.ThrowIfCancellationRequested();
                RenderRoutes(routes);
            }
            SetFeedback(null);
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested)
        {
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or OperationCanceledException or ObjectDisposedException)
        {
            SetFeedback(ErrorKey(ex, "IndividualSearchError", _route == null ? null : "RouteUnavailable"));
            _retry.IsVisible = true;
        }
        finally
        {
            _request = null;
        }
    }

    private void RenderRoutes(RouteSummary[] routes)
    {
        if (routes.Length == 0) _body.Children.Add(Text(_translate("RouteListEmpty")));
        foreach (var route in routes)
        {
            var title = route.Active ? route.Title : string.Format(_translate("RouteInactive"), route.Title);
            _body.Children.Add(MakeButton(title, () => OpenAsync(new RoutesPage(_session, _culture, _translate, route)),
                secondary: true));
        }
    }

    private void RenderDetails(RouteSummary route, RouteDetails details)
    {
        Title = details.Title;
        _body.Children[0] = Heading(details.Title);
        if (!string.IsNullOrWhiteSpace(details.Description)) _body.Children.Add(Text(details.Description));
        if (details.CanAddIndividuals)
        {
            _body.Children.Add(MakeButton(_translate("RouteAddIndividuals"), () =>
                OpenAsync(new IndividualSearchPage(_session, _culture, _translate, showPrint: false,
                    route: route with { Title = details.Title }))));
        }
        _body.Children.Add(Heading(_translate("RouteIndividuals"), major: false));
        var individuals = new VerticalStackLayout { Spacing = 10 };
        _body.Children.Add(individuals);
        if (details.Individuals.Length == 0) individuals.Children.Add(Text(_translate("RouteIndividualsEmpty")));
        foreach (var individual in details.Individuals)
        {
            individuals.Children.Add(CreateIndividualRow(route.Id, individual, details.CanRemoveIndividuals, individuals));
        }
    }

    private Border CreateIndividualRow(Guid routeId, RouteIndividual individual, bool canRemove, VerticalStackLayout individuals)
    {
        var name = string.IsNullOrWhiteSpace(individual.ScientificName)
            ? _translate("UnknownScientificName") : individual.ScientificName;
        var details = new VerticalStackLayout { Spacing = 4, Children = { Text(name, bold: true) } };
        if (!string.IsNullOrWhiteSpace(individual.Number))
        {
            details.Children.Add(Text($"{_translate("IndividualNumber")} · {individual.Number}"));
        }
        if (individual.IsDead)
        {
            var dot = new Ellipse { Fill = Red, WidthRequest = 8, HeightRequest = 8, VerticalOptions = LayoutOptions.Center };
            AutomationProperties.SetIsInAccessibleTree(dot, false);
            var status = Text(_translate("RouteDead"), bold: true);
            status.TextColor = Red;
            details.Children.Add(new HorizontalStackLayout { Spacing = 6, Children = { dot, status } });
        }

        var row = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) }, ColumnSpacing = 8 };
        row.Add(details);
        var card = new Border
        {
            Content = row, Padding = 12, Stroke = Color.FromArgb(individual.IsDead ? "#E9ADB1" : "#CCE2D3"),
            StrokeShape = new RoundRectangle { CornerRadius = 10 },
            BackgroundColor = Color.FromArgb(individual.IsDead ? "#FFF3F3" : "#F5FAF6")
        };
        if (canRemove)
        {
            var identity = string.IsNullOrWhiteSpace(individual.Number) ? name : $"{name} · {individual.Number}";
            var remove = new ImageButton
            {
                Source = "uplant_remove", BackgroundColor = Colors.Transparent, Padding = 12,
                WidthRequest = 48, HeightRequest = 48, VerticalOptions = LayoutOptions.Center
            };
            SemanticProperties.SetDescription(remove, $"{_translate("RouteRemoveIndividual")} · {identity}");
            remove.Clicked += async (_, _) => await RemoveIndividualAsync(routeId, individual.Id, identity, card, individuals);
            row.Add(remove, 1);
        }
        return card;
    }

    private async Task RemoveIndividualAsync(Guid routeId, Guid individualId, string identity, Border card,
        VerticalStackLayout individuals)
    {
        if (_request != null || _opening) return;
        using var request = new CancellationTokenSource();
        _request = request;
        try
        {
            var message = string.Format(_translate("RouteConfirmRemoveMessage"), identity, Title);
            if (!await DisplayAlertAsync(_translate("RouteRemoveIndividual"), message, _translate("RouteRemove"), _translate("Cancel")))
            {
                return;
            }
            request.Token.ThrowIfCancellationRequested();
            _body.IsEnabled = false;
            await _session.RemoveRouteIndividualAsync(routeId, individualId, request.Token);
            request.Token.ThrowIfCancellationRequested();
            individuals.Children.Remove(card);
            if (individuals.Children.Count == 0) individuals.Children.Add(Text(_translate("RouteIndividualsEmpty")));
            SetFeedback("RouteIndividualRemoved");
            SemanticScreenReader.Default.Announce(_translate("RouteIndividualRemoved"));
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested)
        {
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or ObjectDisposedException)
        {
            if (!request.IsCancellationRequested && Window != null)
            {
                var error = ErrorKey(ex, "RouteRemoveUnconfirmed");
                await DisplayAlertAsync(_translate("RouteRemoveIndividual"), _translate(error), _translate("IndividualCloseAttachment"));
            }
        }
        finally
        {
            _body.IsEnabled = true;
            _request = null;
        }
    }

    private static string ErrorKey(Exception ex, string fallback, string? notFound = null) =>
        (ex as HttpRequestException)?.StatusCode switch
    {
        HttpStatusCode.Unauthorized => "IndividualSessionExpired",
        HttpStatusCode.Forbidden => "IndividualAccessDenied",
        HttpStatusCode.NotFound => notFound ?? fallback,
        _ when ex is ObjectDisposedException => "IndividualSessionExpired",
        _ => fallback
    };

    private async Task OpenAsync(Page page)
    {
        if (_opening) return;
        _opening = true;
        try
        {
            await Navigation.PushAsync(page, animated: false);
        }
        finally
        {
            _opening = false;
        }
    }

    private Button MakeButton(string label, Func<Task> click, bool secondary = false)
    {
        var button = new Button
        {
            Text = label, TextColor = secondary ? Green : Colors.White,
            BackgroundColor = secondary ? Colors.White : Green, BorderWidth = 1, BorderColor = Green,
            CornerRadius = 10, MinimumHeightRequest = 46, LineBreakMode = LineBreakMode.WordWrap
        };
        button.Clicked += async (_, _) => await click();
        return button;
    }

    private static Label Text(string text, bool bold = false) => new()
    {
        Text = text, TextColor = Ink, FontAttributes = bold ? FontAttributes.Bold : FontAttributes.None
    };

    private static Label Heading(string text, bool major = true)
    {
        var heading = Text(text, bold: true);
        heading.FontSize = major ? 24 : 18;
        SemanticProperties.SetHeadingLevel(heading, major ? SemanticHeadingLevel.Level1 : SemanticHeadingLevel.Level2);
        return heading;
    }

    private void SetFeedback(string? key)
    {
        _feedback.Text = key == null ? "" : _translate(key);
        _feedback.IsVisible = key != null;
    }
}
