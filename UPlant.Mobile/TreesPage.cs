using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.Maui.Controls.Shapes;

namespace UPlant.Mobile;

internal abstract class TreePage : ContentPage
{
    protected static readonly Color Ink = Color.FromArgb("#20362D");
    protected static readonly Color Green = Color.FromArgb("#1C4836");
    protected readonly MobileSession Session;
    protected readonly Func<string, string> Translate;
    protected readonly CultureInfo Culture;
    protected readonly VerticalStackLayout Body = new() { Padding = new Thickness(18, 8, 18, 24), Spacing = 12 };
    protected readonly ScrollView Scroller;
    private readonly Label _feedback = new() { TextColor = Ink, IsVisible = false };
    private CancellationTokenSource? _request;
    protected bool Busy => _request != null;

    protected TreePage(MobileSession session, string culture, Func<string, string> translate, string back)
    {
        Session = session;
        Translate = translate;
        Culture = CultureInfo.GetCultureInfo(culture);
        NavigationPage.SetHasNavigationBar(this, false);
        SafeAreaEdges = SafeAreaEdges.All;
        BackgroundColor = Colors.White;
        var backButton = Button(back, async () =>
        {
            if (Navigation.NavigationStack.Count > 1)
            {
                await Navigation.PopAsync(animated: false);
            }
        }, secondary: true);
        backButton.HorizontalOptions = LayoutOptions.Start;
        var layout = new Grid
        {
            RowDefinitions =
            {
                new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star)
            }
        };
        backButton.Margin = new Thickness(18, 8, 18, 0);
        _feedback.Margin = new Thickness(18, 8, 18, 0);
        Scroller = new ScrollView { Content = Body };
        layout.Add(backButton, 0, 0);
        layout.Add(_feedback, 0, 1);
        layout.Add(Scroller, 0, 2);
        Content = layout;
    }

    protected Button Button(string key, Func<Task> click, bool secondary = false)
    {
        var button = new Button
        {
            Text = Translate(key), BackgroundColor = secondary ? Colors.White : Green,
            TextColor = secondary ? Green : Colors.White, BorderColor = Green, BorderWidth = 1,
            CornerRadius = 10, MinimumHeightRequest = 46
        };
        button.Clicked += async (_, _) => await click();
        return button;
    }

    protected static Label Text(string text, int size = 15, bool bold = false) => new()
    {
        Text = text, TextColor = Ink, FontSize = size, FontAttributes = bold ? FontAttributes.Bold : FontAttributes.None
    };

    protected static Border Card(View content) => new()
    {
        Content = content, Stroke = Color.FromArgb("#92B69E"), Padding = 10,
        StrokeShape = new RoundRectangle { CornerRadius = 10 }, BackgroundColor = Color.FromArgb("#F5FAF6")
    };

    protected void AddDetail(VerticalStackLayout layout, string label, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value)) layout.Children.Add(Text($"{Translate(label)} · {value.Trim()}"));
    }

    protected void Status(string? key)
    {
        _feedback.Text = key == null ? "" : Translate(key);
        _feedback.IsVisible = key != null;
    }

    protected async Task<bool> RunAsync(string loading, Func<CancellationToken, Task> action)
    {
        if (Busy) return false;
        using var request = new CancellationTokenSource();
        _request = request;
        Status(loading);
        try
        {
            await action(request.Token);
            Status(null);
            return true;
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested)
        {
            return false;
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or OperationCanceledException or ObjectDisposedException)
        {
            Status((ex as HttpRequestException)?.StatusCode switch
            {
                HttpStatusCode.Unauthorized => "IndividualSessionExpired",
                HttpStatusCode.Forbidden => "IndividualAccessDenied",
                HttpStatusCode.NotFound => "TreeUnavailable",
                HttpStatusCode.BadRequest => "TreeInvalidFields",
                HttpStatusCode.Conflict => "TreeConflict",
                _ when ex is ObjectDisposedException => "IndividualSessionExpired",
                _ when loading == "IndividualSaving" => "IndividualSaveUnconfirmed",
                _ => "IndividualSearchError"
            });
            return false;
        }
        finally
        {
            _request = null;
        }
    }

    protected override void OnDisappearing()
    {
        _request?.Cancel();
        base.OnDisappearing();
    }
}

internal sealed class TreeSearchPage : TreePage
{
    private readonly Entry _query;
    private readonly VerticalStackLayout _results = new() { Spacing = 10 };
    private readonly Button _more;
    private string _lastTerm = "";
    private int _offset;
    private bool _initialLoad;
    private bool _reloadOnReturn;
    private bool _opening;

    public TreeSearchPage(MobileSession session, string culture, Func<string, string> translate)
        : base(session, culture, translate, "BackToMenu")
    {
        Title = translate("Trees");
        _query = new Entry
        {
            Placeholder = translate("TreeSearchHint"), TextColor = Ink,
            PlaceholderColor = Color.FromArgb("#56655D"), MaxLength = 160, ReturnType = ReturnType.Search
        };
        SemanticProperties.SetDescription(_query, _query.Placeholder);
        _query.Completed += async (_, _) => await SearchAsync(append: false);
        var heading = Text(Title, 24, bold: true);
        SemanticProperties.SetHeadingLevel(heading, SemanticHeadingLevel.Level1);
        Body.Children.Add(heading);
        Body.Children.Add(Button("IndividualScanQr", ScanAsync));
        Body.Children.Add(Card(_query));
        Body.Children.Add(Button("SearchIndividuals", () => SearchAsync(append: false)));
        Body.Children.Add(_results);
        _more = Button("MoreIndividuals", () => SearchAsync(append: true), secondary: true);
        _more.IsVisible = false;
        Body.Children.Add(_more);
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (!_initialLoad || _reloadOnReturn)
        {
            _reloadOnReturn = false;
            await SearchAsync(append: false);
        }
    }

    private async Task SearchAsync(bool append)
    {
        if (Busy || _opening) return;
        await SearchKeyboard.DismissAsync(_query);
        var term = append ? _lastTerm : _query.Text?.Trim() ?? "";
        await RunAsync("SearchingIndividuals", async token =>
        {
            var result = await Session.TreesAsync(term, append ? _offset : 0, Culture.Name, token);
            if (!append)
            {
                _results.Children.Clear();
                _offset = 0;
            }
            _lastTerm = term;
            _initialLoad = true;
            _offset += result.Items.Length;
            _more.IsVisible = result.HasMore;
            foreach (var row in result.Items)
            {
                var fields = new VerticalStackLayout { Spacing = 4 };
                fields.Children.Add(Text(row.ScientificName ?? Translate("UnknownScientificName"), 18, bold: true));
                AddDetail(fields, "IndividualNumber", row.Number);
                AddDetail(fields, "IndividualSector", row.Sector);
                if (row.Closed.HasValue) fields.Children.Add(Text(Translate(row.Closed.Value ? "TreeClosed" : "TreeOpen"), bold: true));
                AddDetail(fields, "TreePriority", row.Priority);
                fields.Children.Add(Button("TreeOpenInterventions", () => OpenAsync(row.Id), secondary: true));
                _results.Children.Add(Card(fields));
            }
            if (_offset == 0) _results.Children.Add(Text(Translate("TreeNoResults")));
        });
    }

    private async Task ScanAsync()
    {
        if (Busy || _opening) return;
        _opening = true;
        Guid? id = null;
        try
        {
            await SearchKeyboard.DismissAsync(_query);
            id = await IndividualQrScanner.ScanAsync(Session, Translate);
        }
        catch (PermissionException) { Status("IndividualCameraPermission"); }
        catch (Exception ex) when (ex is InvalidOperationException or Java.Lang.Exception)
        {
            System.Diagnostics.Debug.WriteLine(ex);
            Status("IndividualCameraUnavailable");
        }
        finally { _opening = false; }
        if (id.HasValue) await OpenAsync(id.Value);
    }

    private async Task OpenAsync(Guid id)
    {
        if (_opening || Busy || Window == null) return;
        _opening = true;
        try
        {
            await SearchKeyboard.DismissAsync(_query);
            await Navigation.PushAsync(new TreeDetailsPage(Session, id, Culture.Name, Translate), animated: false);
            _reloadOnReturn = true;
        }
        finally { _opening = false; }
    }
}

internal sealed class TreeDetailsPage : TreePage
{
    private readonly Guid _id;
    private readonly VerticalStackLayout _summary = new() { Spacing = 5 };
    private readonly VerticalStackLayout _form = new() { Spacing = 8, IsVisible = false };
    private readonly VerticalStackLayout _interventions = new() { Spacing = 10 };
    private TreeDetails? _details;
    private TreeChoices? _choices;

    public TreeDetailsPage(MobileSession session, Guid id, string culture, Func<string, string> translate)
        : base(session, culture, translate, "IndividualBackToSearch")
    {
        _id = id;
        Title = translate("TreeOpenInterventions");
        Body.Children.Add(_summary);
        Body.Children.Add(Button("TreeReload", LoadAsync, secondary: true));
        Body.Children.Add(_form);
        Body.Children.Add(_interventions);
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (_details == null) await LoadAsync();
    }

    private async Task LoadAsync()
    {
        if (await RunAsync("IndividualLoadingDetails", ReloadAsync))
        {
            CloseForm();
        }
    }

    private async Task ReloadAsync(CancellationToken token)
    {
        var detail = await Session.TreeAsync(_id, Culture.Name, token);
        _details = detail;
        _summary.Children.Clear();
        _summary.Children.Add(Text(detail.ScientificName ?? Translate("UnknownScientificName"), 24, bold: true));
        AddDetail(_summary, "IndividualNumber", detail.Number);
        AddDetail(_summary, "IndividualSector", detail.Sector);
        AddDetail(_summary, "IndividualCollection", detail.Collection);
        if (detail.CanWrite) _summary.Children.Add(Button("TreeAddIntervention", () => OpenFormAsync(null)));
        _interventions.Children.Clear();
        _interventions.Children.Add(Text(Translate("TreeOpenInterventions"), 18, bold: true));
        if (detail.Interventions.Length == 0) _interventions.Children.Add(Text(Translate("TreeNoInterventions")));
        foreach (var row in detail.Interventions)
        {
            var item = new VerticalStackLayout { Spacing = 4 };
            item.Children.Add(Text(row.TypeName ?? Translate("TreeType"), 18, bold: true));
            item.Children.Add(Text(Translate(row.Closed ? "TreeClosed" : "TreeOpen"), bold: true));
            AddDetail(item, "TreeOpenedAt", row.OpenedAt.ToString("d", Culture));
            AddDetail(item, "TreePriority", row.PriorityName);
            AddDetail(item, "TreeProvider", row.ProviderName);
            AddDetail(item, "TreeReason", row.Reason);
            AddDetail(item, "TreeOutcome", row.Outcome);
            if (detail.CanWrite && (!row.Closed || detail.CanEditClosed))
                item.Children.Add(Button("TreeEditIntervention", () => OpenFormAsync(row), secondary: true));
            _interventions.Children.Add(Card(item));
        }
    }

    private async Task OpenFormAsync(InterventionRow? row)
    {
        if (Busy || _details is not { CanWrite: true } detail) return;
        if (_choices == null && !await RunAsync("LoadingIndividualFilters", async token =>
                _choices = await Session.TreeChoicesAsync(Culture.Name, token))) return;
        var choices = _choices!;
        var priority = Picker(choices.Priorities, row?.Priority);
        var type = Picker(choices.Types, row?.Type);
        var provider = Picker(choices.Providers.Where(option => option.Active || option.Id == row?.Provider).ToArray(), row?.Provider);
        var state = Picker(choices.States, row?.State ?? detail.State);
        var condition = Picker(choices.Conditions, row?.Condition ?? detail.Condition);
        var reason = Editor(row?.Reason, 500);
        var outcome = Editor(row?.Outcome, 4000);
        var stateFields = new VerticalStackLayout { Spacing = 8 };
        stateFields.Children.Add(Field("IndividualState", state));
        stateFields.Children.Add(Field("IndividualCondition", condition));
        var closed = new CheckBox { IsChecked = row?.Closed == true, IsEnabled = row?.Closed != true, Color = Green };
        SemanticProperties.SetDescription(closed, Translate("TreeMarkClosed"));
        closed.CheckedChanged += (_, e) => stateFields.IsVisible = e.Value;
        stateFields.IsVisible = closed.IsChecked ||
            (row == null && (Selected(state) == Guid.Empty || Selected(condition) == Guid.Empty));

        _form.Children.Clear();
        _form.Children.Add(Text(Translate(row == null ? "TreeAddIntervention" : "TreeEditIntervention"), 18, bold: true));
        _form.Children.Add(Field("TreePriority", priority));
        _form.Children.Add(Field("TreeType", type));
        _form.Children.Add(Field("TreeProvider", provider));
        _form.Children.Add(Field("TreeReason", reason));
        if (row != null)
        {
            _form.Children.Add(Field("TreeOutcome", outcome));
            _form.Children.Add(new HorizontalStackLayout { Spacing = 4, Children = { closed, Text(Translate("TreeMarkClosed")) } });
        }
        _form.Children.Add(stateFields);
        var operation = row?.Id ?? Guid.NewGuid();
        _form.Children.Add(Button("IndividualSave", async () =>
        {
            if (Busy) return;
            if (string.IsNullOrWhiteSpace(reason.Text) || (closed.IsChecked && string.IsNullOrWhiteSpace(outcome.Text))
                || Selected(priority) == Guid.Empty
                || Selected(type) == Guid.Empty || Selected(provider) == Guid.Empty
                || ((row == null || closed.IsChecked) && (Selected(state) == Guid.Empty || Selected(condition) == Guid.Empty)))
            {
                Status("TreeInvalidFields");
                return;
            }
            var input = new TreeInput(row == null, row?.ChangedAt, Selected(priority), Selected(type), Selected(provider),
                Selected(state), Selected(condition), closed.IsChecked, reason.Text?.Trim() ?? "", outcome.Text?.Trim() ?? "");
            if (!await RunAsync("IndividualSaving", token => Session.SaveInterventionAsync(_id, operation, input, token))) return;
            CloseForm();
            Status(await RunAsync("IndividualLoadingDetails", ReloadAsync) ? "IndividualSaved" : "IndividualSavedRefreshFailed");
        }));
        _form.Children.Add(Button("Cancel", () => { CloseForm(); return Task.CompletedTask; }, secondary: true));
        Status(null);
        _form.IsVisible = true;
        await Scroller.ScrollToAsync(_form, ScrollToPosition.Start, animated: false);
    }

    private void CloseForm()
    {
        _form.IsVisible = false;
        _form.Children.Clear();
    }

    private View Field(string key, View input)
    {
        SemanticProperties.SetDescription(input, Translate(key));
        return new VerticalStackLayout { Spacing = 4, Children = { Text(Translate(key), bold: true), Card(input) } };
    }

    private static Guid Selected(Picker picker) => (picker.SelectedItem as TreeChoice)?.Id ?? Guid.Empty;

    private static Picker Picker(TreeChoice[] choices, Guid? selected)
    {
        var picker = new Picker { ItemsSource = choices, TextColor = Ink, MinimumHeightRequest = 42 };
        picker.ItemDisplayBinding = Binding.Create(static (TreeChoice choice) => choice.Name);
        picker.SelectedIndex = selected.HasValue ? Array.FindIndex(choices, option => option.Id == selected) : -1;
        return picker;
    }

    private static Editor Editor(string? value, int length) => new()
    {
        Text = value, TextColor = Ink, MaxLength = length,
        AutoSize = EditorAutoSizeOption.TextChanges, MinimumHeightRequest = 64
    };
}
