using System.Net;
using System.Text.Json;
using Microsoft.Maui.Controls.Shapes;

namespace UPlant.Mobile;

internal sealed class IndividualSearchPage : ContentPage
{
    private static readonly Color Ink = Color.FromArgb("#20362D");
    private static readonly Color Green = Color.FromArgb("#1C4836");
    private static readonly Color Red = Color.FromArgb("#981B24");
    private static readonly Color BorderColor = Color.FromArgb("#D7E3DC");
    private readonly MobileSession _session;
    private readonly string _culture;
    private readonly Func<string, string> _translate;
    private readonly bool _showPrint;
    private readonly RouteSummary? _route;
    private readonly Entry _name;
    private readonly Picker _sector;
    private readonly Picker _collection;
    private readonly Button _search;
    private readonly Button _advanced;
    private readonly Button _more;
    private readonly VerticalStackLayout _filters;
    private readonly VerticalStackLayout _suggestions = new() { IsVisible = false, Spacing = 2 };
    private readonly Button[] _suggestionButtons = new Button[6];
    private readonly ScrollView _form;
    private readonly Grid _body;
    private readonly Label _searchStatus = new() { TextColor = Ink, IsVisible = false };
    private readonly Label _actionStatus = new() { TextColor = Ink, IsVisible = false };
    private readonly CollectionView _results;
    private readonly System.Collections.ObjectModel.ObservableCollection<IndividualResult> _items = [];
    private CancellationTokenSource? _request;
    private CancellationTokenSource? _suggestionRequest;
    private (string Name, Guid? Sector, Guid? Collection) _lastQuery;
    private bool _hasMore;
    private bool _filtersLoaded;
    private bool _printing;
    private bool _openingIndividual;
    private bool _selectingSuggestion;

    public IndividualSearchPage(MobileSession session, string culture, Func<string, string> translate, bool showPrint,
        RouteSummary? route = null)
    {
        _session = session;
        _culture = culture;
        _translate = translate;
        _showPrint = showPrint;
        _route = route;
        Title = route == null ? translate(showPrint ? "Labels" : "Individual") : route.Title;
        NavigationPage.SetHasNavigationBar(this, false);
        SafeAreaEdges = SafeAreaEdges.All;
        BackgroundColor = Colors.White;

        _name = new Entry
        {
            Placeholder = translate("ScientificNameExample"),
            TextColor = Ink,
            BackgroundColor = Colors.Transparent,
            PlaceholderColor = Color.FromArgb("#56655D"),
            MaxLength = 160,
            ReturnType = ReturnType.Search,
            MinimumHeightRequest = 48
        };
        SemanticProperties.SetDescription(_name, translate("ScientificName"));
        _name.Completed += SearchClicked;
        _name.TextChanged += UpdateSuggestionsAsync;
        _sector = CreatePicker("IndividualSector");
        _collection = CreatePicker("IndividualCollection");
        _sector.SelectedIndexChanged += (_, _) => ClearSuggestions();
        _collection.SelectedIndexChanged += (_, _) => ClearSuggestions();
        _filters = new VerticalStackLayout
        {
            IsVisible = false,
            Spacing = 6,
            Children = { Field("IndividualSector", _sector), Field("IndividualCollection", _collection) }
        };
        _search = MakeButton("SearchIndividuals", true);
        _search.Clicked += SearchClicked;
        _advanced = MakeButton("AdvancedSearch", false);
        _advanced.Clicked += ToggleFiltersAsync;
        _more = MakeButton("MoreIndividuals", false);
        _more.IsVisible = false;
        _more.Clicked += async (_, _) => await SearchAsync(append: true);

        for (var index = 0; index < _suggestionButtons.Length; index++)
        {
            var suggestion = new Button
            {
                IsVisible = false, TextColor = Green, BackgroundColor = Color.FromArgb("#EAF3ED"),
                HorizontalOptions = LayoutOptions.Fill, MinimumHeightRequest = 44, CornerRadius = 8
            };
            suggestion.Clicked += SelectSuggestionAsync;
            _suggestionButtons[index] = suggestion;
            _suggestions.Children.Add(suggestion);
        }

        var heading = new Label
        {
            Text = route == null ? translate("IndividualSearchTitle") : string.Format(translate("RouteAddTo"), route.Title),
            FontSize = 24, FontAttributes = FontAttributes.Bold, TextColor = Ink
        };
        SemanticProperties.SetHeadingLevel(heading, SemanticHeadingLevel.Level1);
        var header = new VerticalStackLayout
        {
            Padding = new Thickness(18, 12, 18, 12),
            Spacing = 10,
            Children = { heading, Field("ScientificName", _name), _suggestions, _advanced, _filters, _search, _searchStatus }
        };
        if (!_showPrint)
        {
            var scan = MakeButton("IndividualScanQr", true);
            scan.Clicked += async (_, _) => await ScanIndividualAsync(scan);
            header.Children.Insert(1, scan);
        }

        _form = new ScrollView { Content = header };
        _results = new CollectionView
        {
            Footer = new VerticalStackLayout { Padding = new Thickness(18, 4, 18, 16), Children = { _more } },
            ItemsSource = _items,
            SelectionMode = SelectionMode.None,
            ItemTemplate = new DataTemplate(CreateResultCard)
        };
        var back = MakeButton(route == null ? "BackToMenu" : "RouteBackToDetails", false);
        back.HorizontalOptions = LayoutOptions.Start;
        back.Margin = new Thickness(18, 8, 18, 0);
        back.Clicked += async (_, _) =>
        {
            if (Navigation.NavigationStack.Count > 1)
            {
                back.IsEnabled = false;
                await Navigation.PopAsync(animated: false);
            }
        };
        _body = new Grid
        {
            RowDefinitions =
            {
                new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto),
                new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto)
            }
        };
        _body.Add(back, 0, 0);
        _body.Add(_form, 0, 1);
        _body.Add(_results, 0, 2);
        var actionFeedback = new Border
        {
            Content = _actionStatus, Padding = new Thickness(16, 10), StrokeThickness = 0,
            BackgroundColor = Color.FromArgb("#EAF3ED")
        };
        actionFeedback.SetBinding(IsVisibleProperty, new Binding(nameof(IsVisible), source: _actionStatus));
        _body.Add(actionFeedback, 0, 3);
        _body.SizeChanged += (_, _) => UpdateFormHeight();
        Content = _body;
    }

    private void UpdateFormHeight()
    {
        if (_body.Height > 0)
        {
            _form.MaximumHeightRequest = _items.Count == 0
                ? Math.Max(0, _body.Height - 60) : _body.Height * 0.55;
        }
    }

    private Picker CreatePicker(string key)
    {
        var picker = new Picker { Title = _translate(key), TextColor = Ink, TitleColor = Ink, MinimumHeightRequest = 48 };
        picker.ItemDisplayBinding = Binding.Create(static (IndividualFilter item) => item.Name);
        SemanticProperties.SetDescription(picker, _translate(key));
        return picker;
    }

    private VerticalStackLayout Field(string key, View control) => new()
    {
        Spacing = 5,
        Children =
        {
            new Label { Text = _translate(key), TextColor = Ink, FontAttributes = FontAttributes.Bold },
            new Border
            {
                Stroke = Green, StrokeThickness = 1.5, StrokeShape = new RoundRectangle { CornerRadius = 10 },
                BackgroundColor = Color.FromArgb("#F5FAF6"), Padding = new Thickness(10, 0), Content = control
            }
        }
    };

    private Button MakeButton(string key, bool primary) => new()
    {
        Text = _translate(key),
        TextColor = primary ? Colors.White : Green,
        BackgroundColor = primary ? Green : Colors.White,
        BorderColor = primary ? Green : BorderColor,
        BorderWidth = 1,
        CornerRadius = 10,
        MinimumHeightRequest = 48
    };

    private View CreateResultCard()
    {
        var name = new Label { FontAttributes = FontAttributes.Bold, TextColor = Ink, FontSize = 18 };
        SemanticProperties.SetHeadingLevel(name, SemanticHeadingLevel.Level2);
        var number = new Label { TextColor = Ink };
        var sector = new Label { TextColor = Ink };
        var collection = new Label { TextColor = Ink };
        var state = new Label { FontAttributes = FontAttributes.Bold };
        var details = new VerticalStackLayout { Spacing = 5, Children = { name, number, sector, collection } };
        if (!_showPrint) details.Children.Insert(1, state);
        Button? print = null;
        if (_showPrint)
        {
            print = MakeButton("PrintIndividualLabel", true);
            print.Clicked += PrintClickedAsync;
            details.Children.Add(print);
        }
        else
        {
            var open = MakeButton(_route == null ? "IndividualOpenDetails" : "RouteAddIndividual", true);
            open.Clicked += async (_, _) =>
            {
                if (open.BindingContext is IndividualResult item)
                {
                    await SelectIndividualAsync(item.Id, item);
                }
            };
            details.Children.Add(open);
        }
        var card = new Border
        {
            Margin = new Thickness(18, 0, 18, 10),
            Padding = new Thickness(14),
            Stroke = BorderColor,
            StrokeShape = new RoundRectangle { CornerRadius = 12 },
            Content = details
        };
        card.BindingContextChanged += (_, _) =>
        {
            if (card.BindingContext is not IndividualResult item)
            {
                return;
            }
            name.Text = string.IsNullOrWhiteSpace(item.ScientificName) ? _translate("UnknownScientificName") : item.ScientificName;
            state.Text = FormatState(item.State, item.IsDead);
            state.TextColor = item.IsDead ? Red : Ink;
            SetDetail(number, "IndividualNumber", item.Number);
            SetDetail(sector, "IndividualSector", item.Sector);
            SetDetail(collection, "IndividualCollection", item.Collection);
            if (print != null)
            {
                print.IsVisible = item.Label != null;
            }
        };
        return card;
    }

    private async Task ScanIndividualAsync(Button scan)
    {
        if (_openingIndividual || (_route != null && _request != null))
        {
            return;
        }
        scan.IsEnabled = false;
        ClearSuggestions();
        try
        {
            await SearchKeyboard.DismissAsync(_name);
            if (await IndividualQrScanner.ScanAsync(_session, _translate) is { } id)
            {
                await SelectIndividualAsync(id);
            }
        }
        catch (PermissionException)
        {
            ShowStatus(_searchStatus, "IndividualCameraPermission");
        }
        catch (Exception ex) when (ex is InvalidOperationException or Java.Lang.Exception)
        {
            System.Diagnostics.Debug.WriteLine(ex);
            ShowStatus(_searchStatus, "IndividualCameraUnavailable");
        }
        finally
        {
            scan.IsEnabled = true;
        }
    }

    private async Task SelectIndividualAsync(Guid id, IndividualResult? result = null)
    {
        if (_openingIndividual || Window == null || (_route != null && _request != null))
        {
            return;
        }
        _openingIndividual = true;
        try
        {
            ClearSuggestions();
            await SearchKeyboard.DismissAsync(_name);
            if (_route is { } route)
            {
                await AddToRouteAsync(route, id, result);
            }
            else
            {
                var page = new IndividualDetailsPage(_session, id, _culture, _translate);
                await Navigation.PushAsync(page, animated: false);
            }
        }
        finally
        {
            _openingIndividual = false;
        }
    }

    private async Task AddToRouteAsync(RouteSummary route, Guid id, IndividualResult? result)
    {
        string? name = result?.ScientificName;
        string? number = result?.Number;
        string? state = result?.State;
        var isDead = result?.IsDead == true;
        if (result == null)
        {
            if (!await RunRequestAsync(async token =>
            {
                var individual = await _session.IndividualDetailsAsync(id, _culture, token);
                token.ThrowIfCancellationRequested();
                name = individual.ScientificName;
                number = individual.Number;
                state = individual.History.FirstOrDefault()?.State;
                isDead = individual.IsDead;
                ShowStatus(_actionStatus, null);
            }, "IndividualLoadingDetails", _actionStatus)) return;
        }

        if (Window == null || Navigation.NavigationStack.LastOrDefault() != this) return;
        var identity = string.IsNullOrWhiteSpace(name) ? _translate("UnknownScientificName") : name;
        if (!string.IsNullOrWhiteSpace(number)) identity += $" · {number}";
        var message = string.Format(_translate("RouteConfirmAddMessage"), identity, route.Title)
            + $"\n\n{FormatState(state, isDead)}";
        if (await DisplayAlertAsync(_translate("RouteAddIndividual"), message, _translate("RouteAdd"), _translate("Cancel"))
            && Window != null && Navigation.NavigationStack.LastOrDefault() == this)
        {
            await RunRequestAsync(async token =>
            {
                var added = await _session.AddRouteIndividualAsync(route.Id, id, token);
                token.ThrowIfCancellationRequested();
                ShowStatus(_actionStatus, added ? "RouteIndividualAdded" : "RouteIndividualAlreadyPresent");
                SemanticScreenReader.Default.Announce(_actionStatus.Text);
            }, "IndividualSaving", _actionStatus);
        }
    }

    private string FormatState(string? state, bool isDead)
    {
        var value = string.IsNullOrWhiteSpace(state)
            ? _translate(isDead ? "RouteDead" : "IndividualStateUnavailable") : state.Trim();
        return $"{_translate("IndividualState")} · {value}";
    }

    private void SetDetail(Label label, string key, string? value)
    {
        label.IsVisible = !string.IsNullOrWhiteSpace(value);
        label.Text = $"{_translate(key)} · {value}";
    }

    private async void ToggleFiltersAsync(object? sender, EventArgs e)
    {
        ClearSuggestions();
        _filters.IsVisible = !_filters.IsVisible;
        _advanced.Text = _translate(_filters.IsVisible ? "HideAdvancedSearch" : "AdvancedSearch");
        if (!_filters.IsVisible || _filtersLoaded)
        {
            return;
        }

        await RunRequestAsync(async cancellationToken =>
        {
            var filters = await _session.IndividualFiltersAsync(_culture, cancellationToken);
            var any = new IndividualFilter(null, _translate("AllIndividualFilters"));
            _sector.ItemsSource = new[] { any }.Concat(filters.Sectors).ToList();
            _collection.ItemsSource = new[] { any }.Concat(filters.Collections).ToList();
            _sector.SelectedIndex = _collection.SelectedIndex = 0;
            _filtersLoaded = true;
        }, "LoadingIndividualFilters");
    }

    private async void SearchClicked(object? sender, EventArgs e) => await SearchAsync(append: false);

    private async void UpdateSuggestionsAsync(object? sender, TextChangedEventArgs e)
    {
        try
        {
            await RefreshSuggestionsAsync();
        }
        catch (Exception ex)
        {
            // A failed autocomplete must not escape the Android text-change event.
            System.Diagnostics.Debug.WriteLine(ex);
        }
    }

    private async Task RefreshSuggestionsAsync()
    {
        ClearSuggestions();
        var query = CurrentQuery();
        if (_selectingSuggestion || _request != null || _printing || query.Name.Length < 3)
        {
            return;
        }

        using var request = new CancellationTokenSource();
        _suggestionRequest = request;
        try
        {
            await Task.Delay(320, request.Token);
            var results = await _session.SearchIndividualsAsync(
                query.Name, query.Sector, query.Collection, 0, _culture, request.Token);
            if (_suggestionRequest != request || request.IsCancellationRequested
                || Window == null || query != CurrentQuery())
            {
                return;
            }

            var names = (results.Items ?? [])
                .Select(item => item?.ScientificName?.Trim())
                .OfType<string>()
                .Where(name => name.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderByDescending(name => name.StartsWith(query.Name, StringComparison.OrdinalIgnoreCase))
                .ThenBy(name => name, StringComparer.CurrentCultureIgnoreCase)
                .Take(_suggestionButtons.Length)
                .ToArray();
            for (var index = 0; index < names.Length; index++)
            {
                var suggestion = _suggestionButtons[index];
                suggestion.Text = names[index];
                suggestion.IsVisible = true;
            }
            _suggestions.IsVisible = names.Length > 0;
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested)
        {
        }
        finally
        {
            if (_suggestionRequest == request)
            {
                _suggestionRequest = null;
            }
        }
    }

    private async void SelectSuggestionAsync(object? sender, EventArgs e)
    {
        if (sender is not Button { Text: { Length: > 0 } name })
        {
            return;
        }

        _selectingSuggestion = true;
        try
        {
            _name.Text = name;
        }
        finally
        {
            _selectingSuggestion = false;
        }
        await SearchAsync(append: false);
    }

    private void ClearSuggestions()
    {
        _suggestionRequest?.Cancel();
        _suggestionRequest = null;
        _suggestions.IsVisible = false;
        foreach (var button in _suggestionButtons)
        {
            button.IsVisible = false;
        }
    }

    private (string Name, Guid? Sector, Guid? Collection) CurrentQuery() => (
        _name.Text?.Trim() ?? "",
        _filters.IsVisible ? (_sector.SelectedItem as IndividualFilter)?.Id : null,
        _filters.IsVisible ? (_collection.SelectedItem as IndividualFilter)?.Id : null);

    private async Task SearchAsync(bool append)
    {
        if (_request != null || _printing)
        {
            return;
        }

        ClearSuggestions();
        var query = append ? _lastQuery : CurrentQuery();
        if (query.Name.Length == 0 && query.Sector == null && query.Collection == null)
        {
            ShowStatus(_searchStatus, "EnterIndividualSearch");
            return;
        }

        await SearchKeyboard.DismissAsync(_name);
        await RunRequestAsync(async cancellationToken =>
        {
            var results = await _session.SearchIndividualsAsync(
                query.Name, query.Sector, query.Collection, append ? _items.Count : 0, _culture, cancellationToken);
            if (!append)
            {
                _items.Clear();
            }
            foreach (var item in results.Items)
            {
                _items.Add(item);
            }
            _lastQuery = query;
            _hasMore = results.HasMore;
            UpdateFormHeight();
            ShowStatus(_searchStatus, _items.Count == 0 ? "NoIndividualsFound" : null);
        }, "SearchingIndividuals");
    }

    private async Task<bool> RunRequestAsync(Func<CancellationToken, Task> action, string loading, Label? feedback = null)
    {
        if (_request != null)
        {
            return false;
        }
        using var request = new CancellationTokenSource();
        _request = request;
        UpdateButtons();
        var status = feedback ?? _searchStatus;
        ShowStatus(status, loading);
        try
        {
            await action(request.Token);
            if (loading == "LoadingIndividualFilters")
            {
                ShowStatus(status, null);
            }
            return true;
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested)
        {
            return false;
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or OperationCanceledException or ObjectDisposedException)
        {
            var key = (ex as HttpRequestException)?.StatusCode switch
            {
                HttpStatusCode.Unauthorized => "IndividualSessionExpired",
                HttpStatusCode.Forbidden => "IndividualAccessDenied",
                HttpStatusCode.NotFound when loading == "IndividualLoadingDetails" => "IndividualRecordUnavailable",
                HttpStatusCode.NotFound when loading == "IndividualSaving" => "RouteOrIndividualUnavailable",
                HttpStatusCode.NotFound => "IndividualApiUnavailable",
                _ when ex is ObjectDisposedException => "IndividualSessionExpired",
                _ when loading == "IndividualSaving" => "IndividualSaveUnconfirmed",
                _ => "IndividualSearchError"
            };
            ShowStatus(status, key);
            return false;
        }
        finally
        {
            _request = null;
            UpdateButtons();
        }
    }

    private async void PrintClickedAsync(object? sender, EventArgs e)
    {
        if (_printing || _request != null || sender is not Button { BindingContext: IndividualResult { Label: { } label } } button)
        {
            return;
        }

        ClearSuggestions();
        _printing = true;
        UpdateButtons();
        button.IsEnabled = false;
        try
        {
            await SearchKeyboard.DismissAsync(_name);
            var status = await Dymo640Bluetooth.PrintIndividualAsync(label, key => ShowStatus(_actionStatus, key));
            ShowStatus(_actionStatus, status);
            SemanticScreenReader.Default.Announce(_actionStatus.Text);
        }
        catch (Exception ex) when (ex is PermissionException or Java.Lang.SecurityException or Java.Lang.IllegalStateException)
        {
            System.Diagnostics.Debug.WriteLine(ex);
            ShowStatus(_actionStatus, "PrintUnavailable");
        }
        finally
        {
            button.IsEnabled = true;
            _printing = false;
            UpdateButtons();
        }
    }

    private void UpdateButtons()
    {
        _advanced.IsEnabled = _search.IsEnabled = _more.IsEnabled = _request == null && !_printing;
        _more.IsVisible = _hasMore;
    }

    private void ShowStatus(Label label, string? key)
    {
        label.Text = key == null ? "" : _translate(key);
        label.IsVisible = key != null;
    }

    protected override void OnDisappearing()
    {
        ClearSuggestions();
        _request?.Cancel();
        base.OnDisappearing();
    }
}
