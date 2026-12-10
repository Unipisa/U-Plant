using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Devices.Sensors;

namespace UPlant.Mobile;

internal sealed class IndividualDetailsPage : ContentPage
{
    private static readonly Color Ink = Color.FromArgb("#20362D");
    private static readonly Color Green = Color.FromArgb("#1C4836");
    private static readonly Color Line = Color.FromArgb("#CCE2D3");
    private readonly MobileSession _session;
    private readonly Guid _id;
    private readonly CultureInfo _culture;
    private readonly Func<string, string> _translate;
    private readonly VerticalStackLayout _summary = new() { Spacing = 6 };
    private readonly VerticalStackLayout _actions = new() { IsVisible = false, Spacing = 8 };
    private readonly VerticalStackLayout _form = new() { IsVisible = false, Spacing = 8 };
    private readonly VerticalStackLayout _lists = new() { Spacing = 12 };
    private readonly Label _feedback = new() { TextColor = Ink, IsVisible = false };
    private readonly ScrollView _scroll;
    private readonly Button _gps;
    private readonly Button _retry;
    private IndividualDetails? _details;
    private bool _busy;
    private bool _openingAttachment;
    private CancellationTokenSource? _activeRequest;

    public IndividualDetailsPage(MobileSession session, Guid id, string culture, Func<string, string> translate)
    {
        _session = session;
        _id = id;
        _culture = CultureInfo.GetCultureInfo(culture);
        _translate = translate;
        Title = translate("IndividualOpenDetails");
        NavigationPage.SetHasNavigationBar(this, false);
        SafeAreaEdges = SafeAreaEdges.All;
        BackgroundColor = Colors.White;

        var back = Button("IndividualBackToSearch", async () =>
        {
            if (Navigation.NavigationStack.Count > 1)
            {
                await Navigation.PopAsync(animated: false);
            }
        }, secondary: true);
        back.HorizontalOptions = LayoutOptions.Start;
        _gps = Button("IndividualUseGps", EditCoordinatesAsync);
        _gps.IsVisible = false;
        _actions.Children.Add(_gps);
        _actions.Children.Add(Button("IndividualAddHistory", EditHistoryAsync));
        _actions.Children.Add(Button("IndividualAddImage", () => EditAttachmentAsync(image: true)));
        _actions.Children.Add(Button("IndividualAddDocument", () => EditAttachmentAsync(image: false)));
        _retry = Button("IndividualRetry", LoadAsync, secondary: true);
        _retry.IsVisible = false;
        _scroll = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = new Thickness(18, 8, 18, 24), Spacing = 16,
                Children = { back, _summary, _feedback, _retry, _actions, _form, _lists }
            }
        };
        Content = _scroll;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (_details == null)
        {
            await LoadAsync();
        }
    }

    protected override void OnDisappearing()
    {
        _activeRequest?.Cancel();
        base.OnDisappearing();
    }

    private async Task LoadAsync()
    {
        _retry.IsVisible = false;
        if (!await RunAsync("IndividualLoadingDetails", ReloadAsync))
        {
            _retry.IsVisible = true;
        }
    }

    private async Task ReloadAsync(CancellationToken token)
    {
        _details = await _session.IndividualDetailsAsync(_id, _culture.Name, token);
        RenderDetails(_details);
    }

    private void RenderDetails(IndividualDetails detail)
    {
        _summary.Children.Clear();
        _summary.Children.Add(Heading(string.IsNullOrWhiteSpace(detail.ScientificName)
            ? _translate("UnknownScientificName") : detail.ScientificName, major: true));
        var currentState = detail.History.FirstOrDefault()?.State;
        AddValue(_summary, "IndividualState", string.IsNullOrWhiteSpace(currentState)
            ? _translate(detail.IsDead ? "RouteDead" : "IndividualStateUnavailable") : currentState);
        AddValue(_summary, "IndividualNumber", detail.Number);
        AddValue(_summary, "IndividualIpen", detail.Ipen);
        AddValue(_summary, "IndividualSector", detail.Sector);
        AddValue(_summary, "IndividualCollection", detail.Collection);
        AddValue(_summary, "IndividualPropagationDate", detail.PropagationDate.ToString("d", _culture));
        AddValue(_summary, "IndividualLatitude", detail.Latitude);
        AddValue(_summary, "IndividualLongitude", detail.Longitude);
        AddValue(_summary, "IndividualNotes", detail.Notes);
        _actions.IsVisible = detail.CanEdit;
        _gps.IsVisible = detail.CanEditCoordinates;

        _lists.Children.Clear();
        var history = new VerticalStackLayout { Spacing = 7 };
        foreach (var row in detail.History)
        {
            var summary = new VerticalStackLayout { Spacing = 3 };
            summary.Children.Add(Text(row.Date.ToString("g", _culture), bold: true));
            AddValue(summary, "IndividualState", row.State);
            AddValue(summary, "IndividualCondition", row.Condition);
            AddValue(summary, "IndividualAuthor", row.User);
            AddValue(summary, "IndividualCultivation", row.Notes);
            history.Children.Add(Card(summary));
        }
        AddList("IndividualHistory", history);
        RenderAttachments("IndividualImages", detail.Images, image: true);
        RenderAttachments("IndividualDocuments", detail.Documents, image: false);
    }

    private void RenderAttachments(string key, IEnumerable<IndividualAttachment> attachments, bool image)
    {
        var list = new VerticalStackLayout { Spacing = 7 };
        foreach (var attachment in attachments)
        {
            View name = Text(attachment.Name, bold: true);
            if (attachment.Id != Guid.Empty)
            {
                var open = new Button
                {
                    Text = attachment.Name, TextColor = Green, BackgroundColor = Colors.Transparent,
                    Padding = 0, MinimumHeightRequest = 44, HorizontalOptions = LayoutOptions.Start,
                    LineBreakMode = LineBreakMode.WordWrap
                };
                open.Clicked += async (_, _) => await OpenAttachmentAsync(attachment, image);
                name = open;
            }
            var row = new VerticalStackLayout { Spacing = 3, Children =
            {
                name, Text(attachment.Date.ToString("d", _culture))
            } };
            AddValue(row, "IndividualDescription", attachment.Description);
            list.Children.Add(Card(row));
        }
        AddList(key, list);
    }

    private async Task OpenAttachmentAsync(IndividualAttachment attachment, bool image)
    {
        if (_busy || _openingAttachment) return;
        _openingAttachment = true;
        string? path = null;
        string? contentType = null;
        var keepFile = false;
        try
        {
            if (!await RunAsync("IndividualLoadingAttachment", async token =>
            {
                path = AttachmentCache.PrepareFile(attachment.Name, image);
                await using var target = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, useAsync: true);
                contentType = await _session.DownloadAttachmentAsync(_id, attachment.Id, image, target, token);
            }))
            {
                if (_feedback.IsVisible && Window != null) await _scroll.ScrollToAsync(_feedback, ScrollToPosition.MakeVisible, animated: true);
                return;
            }

            if (image)
            {
                await Navigation.PushAsync(new IndividualImagePage(attachment.Name, path!, _translate), animated: false);
                keepFile = true;
                return;
            }

            var file = contentType is null or "application/octet-stream" ? new ReadOnlyFile(path!) : new ReadOnlyFile(path!, contentType);
            keepFile = await Launcher.Default.OpenAsync(new OpenFileRequest(attachment.Name, file));
            if (!keepFile) await ShowViewerUnavailableAsync(attachment.Name);
        }
        catch (Exception ex) when (ex is FeatureNotSupportedException or PermissionException
            or Android.Content.ActivityNotFoundException or Java.Lang.SecurityException)
        {
            await ShowViewerUnavailableAsync(attachment.Name);
        }
        finally
        {
            if (!keepFile && path != null) AttachmentCache.Delete(path);
            _openingAttachment = false;
        }
    }

    private Task ShowViewerUnavailableAsync(string name) =>
        DisplayAlertAsync(name, _translate("IndividualAttachmentViewerUnavailable"), _translate("IndividualCloseAttachment"));

    private void AddList(string key, VerticalStackLayout list)
    {
        _lists.Children.Add(Heading(_translate(key)));
        if (list.Children.Count == 0)
        {
            list.Children.Add(Text(_translate("IndividualEmptyList")));
        }
        _lists.Children.Add(list);
    }

    private async Task EditCoordinatesAsync()
    {
        Location? location = null;
        try
        {
            if (!await RunAsync("IndividualLocating", async token =>
            {
                var request = new GeolocationRequest(GeolocationAccuracy.Best, TimeSpan.FromSeconds(25));
                location = await Geolocation.Default.GetLocationAsync(request, token);
                token.ThrowIfCancellationRequested();
            }))
            {
                return;
            }
        }
        catch (Exception ex) when (ex is PermissionException or Java.Lang.SecurityException
            or FeatureNotEnabledException or FeatureNotSupportedException)
        {
            ShowFeedback(ex switch
            {
                PermissionException or Java.Lang.SecurityException => "IndividualLocationPermission",
                FeatureNotEnabledException => "IndividualLocationDisabled",
                _ => "IndividualLocationUnsupported"
            });
            return;
        }

        // Android may return a cached fix when the location request times out.
        if (location == null || DateTimeOffset.UtcNow - location.Timestamp > TimeSpan.FromSeconds(30)
            || location.Latitude is not (>= -90 and <= 90) || location.Longitude is not (>= -180 and <= 180))
        {
            ShowFeedback("IndividualLocationUnavailable");
            return;
        }

        var coordinates = new CoordinatesInput((decimal)location.Latitude, (decimal)location.Longitude);
        var message = $"{_translate("IndividualLatitude")} · {coordinates.Latitude.ToString("0.######", _culture)}\n"
            + $"{_translate("IndividualLongitude")} · {coordinates.Longitude.ToString("0.######", _culture)}";
        if (location.Accuracy is > 0 and < double.PositiveInfinity)
        {
            message += "\n" + string.Format(_culture, _translate("IndividualLocationAccuracy"), location.Accuracy.Value);
        }

        if (await DisplayAlertAsync(_translate("IndividualConfirmLocation"), message,
            _translate("IndividualSave"), _translate("Cancel")))
        {
            await SaveAsync(token => _session.UpdateCoordinatesAsync(_id, coordinates, token));
        }
    }

    private async Task EditHistoryAsync()
    {
        if (_busy)
        {
            return;
        }
        CloseForm();
        await RunAsync("IndividualLoadingDetails", async token =>
        {
            var options = await _session.HistoryChoicesAsync(_id, _culture.Name, token);
            var latest = _details?.History.FirstOrDefault();
            var state = Picker("IndividualState", options.States, latest?.StateId);
            var condition = Picker("IndividualCondition", options.Conditions, latest?.ConditionId);
            var notes = Editor("IndividualCultivation", 4000);
            var operationId = Guid.NewGuid();
            ShowForm("IndividualAddHistory", Field("IndividualState", state), Field("IndividualCondition", condition),
                Field("IndividualCultivation", notes), Button("IndividualSave", async () =>
                {
                    if (state.SelectedItem is not IndividualFilter { Id: { } stateId }
                        || condition.SelectedItem is not IndividualFilter { Id: { } conditionId })
                    {
                        ShowFeedback("IndividualHistoryRequired");
                        return;
                    }
                    await SaveAsync(token => _session.AddHistoryAsync(_id,
                        new HistoryInput(operationId, stateId, conditionId, notes.Text?.Trim() ?? ""), token));
                }));
        });
    }

    private async Task EditAttachmentAsync(bool image)
    {
        if (_busy)
        {
            return;
        }
        FileResult? file;
        _busy = true;
        try
        {
            file = await FilePicker.Default.PickAsync(new PickOptions
            {
                PickerTitle = _translate(image ? "IndividualAddImage" : "IndividualAddDocument"),
                FileTypes = image ? FilePickerFileType.Images : null
            });
        }
        catch (Exception ex) when (ex is FeatureNotSupportedException or IOException or PermissionException or OperationCanceledException)
        {
            ShowFeedback("IndividualFileUnavailable");
            return;
        }
        finally
        {
            _busy = false;
        }
        if (file == null || Window == null)
        {
            return;
        }
        var description = Editor("IndividualDescription", 500);
        var credits = Editor("IndividualImageCredits", 200);
        var fields = new List<View> { Text(file.FileName, bold: true), Field("IndividualDescription", description) };
        if (image)
        {
            fields.Add(Field("IndividualImageCredits", credits));
        }
        fields.Add(Button("IndividualSave", () => SaveAsync(token => _session.AddAttachmentAsync(
            _id, image, file, description.Text?.Trim() ?? "", credits.Text?.Trim() ?? "", token))));
        ShowForm(image ? "IndividualAddImage" : "IndividualAddDocument", fields.ToArray());
    }

    private void ShowForm(string key, params View[] inputs)
    {
        CloseForm();
        _form.Children.Add(Heading(_translate(key)));
        foreach (var input in inputs)
        {
            _form.Children.Add(input);
        }
        _form.Children.Add(Button("Cancel", () => { CloseForm(); return Task.CompletedTask; }, secondary: true));
        _form.IsVisible = true;
        ShowFeedback(null);
    }

    private void CloseForm()
    {
        _form.IsVisible = false;
        _form.Children.Clear();
    }

    private async Task SaveAsync(Func<CancellationToken, Task> save)
    {
        if (!await RunAsync("IndividualSaving", save))
        {
            return;
        }
        CloseForm();
        if (await RunAsync("IndividualLoadingDetails", ReloadAsync))
        {
            ShowFeedback("IndividualSaved");
        }
        else
        {
            _retry.IsVisible = true;
            ShowFeedback("IndividualSavedRefreshFailed");
        }
    }

    private async Task<bool> RunAsync(string loading, Func<CancellationToken, Task> action)
    {
        if (_busy)
        {
            return false;
        }
        using var request = new CancellationTokenSource();
        _activeRequest = request;
        _busy = true;
        _actions.IsEnabled = _form.IsEnabled = _retry.IsEnabled = false;
        ShowFeedback(loading);
        try
        {
            await action(request.Token);
            ShowFeedback(null);
            return true;
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested)
        {
            return false;
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or IOException or OperationCanceledException or ObjectDisposedException)
        {
            ShowFeedback((ex as HttpRequestException)?.StatusCode switch
            {
                HttpStatusCode.Unauthorized => "IndividualSessionExpired",
                HttpStatusCode.Forbidden => "IndividualAccessDenied",
                HttpStatusCode.NotFound when loading == "IndividualLoadingAttachment" => "IndividualAttachmentUnavailable",
                HttpStatusCode.NotFound => "IndividualRecordUnavailable",
                HttpStatusCode.BadRequest or HttpStatusCode.RequestEntityTooLarge =>
                    loading == "IndividualSaving" ? "IndividualSaveRejected" : "IndividualSearchError",
                HttpStatusCode.NotImplemented => "IndividualImagesUnavailable",
                _ when ex is ObjectDisposedException => "IndividualSessionExpired",
                _ when loading == "IndividualLoadingAttachment" => "IndividualAttachmentUnavailable",
                _ when loading == "IndividualLocating" => "IndividualLocationUnavailable",
                _ when loading == "IndividualSaving" => "IndividualSaveUnconfirmed",
                _ => "IndividualSearchError"
            });
            return false;
        }
        finally
        {
            _activeRequest = null;
            _busy = false;
            _actions.IsEnabled = _form.IsEnabled = _retry.IsEnabled = true;
        }
    }

    private Button Button(string key, Func<Task> click, bool secondary = false)
    {
        var button = new Button
        {
            Text = _translate(key), TextColor = secondary ? Green : Colors.White,
            BackgroundColor = secondary ? Colors.White : Green, BorderWidth = 1, BorderColor = Green,
            CornerRadius = 10, MinimumHeightRequest = 46
        };
        button.Clicked += async (_, _) => await click();
        return button;
    }

    private Picker Picker(string key, IndividualFilter[] choices, Guid? selected)
    {
        var picker = new Picker { Title = _translate(key), TextColor = Ink, TitleColor = Ink, ItemsSource = choices };
        picker.ItemDisplayBinding = Binding.Create(static (IndividualFilter item) => item.Name);
        picker.SelectedIndex = selected.HasValue ? Array.FindIndex(choices, option => option.Id == selected) : -1;
        SemanticProperties.SetDescription(picker, _translate(key));
        return picker;
    }

    private Editor Editor(string key, int length) => new()
    {
        Placeholder = _translate(key), TextColor = Ink, MaxLength = length,
        MinimumHeightRequest = 78, AutoSize = EditorAutoSizeOption.TextChanges
    };

    private View Field(string key, View input) => new VerticalStackLayout
    {
        Spacing = 4, Children = { Text(_translate(key), bold: true), Card(input) }
    };

    private static Border Card(View content) => new()
    {
        Content = content, Stroke = Line, StrokeShape = new RoundRectangle { CornerRadius = 10 },
        BackgroundColor = Color.FromArgb("#F5FAF6"), Padding = 10
    };

    private static Label Text(string text, bool bold = false) => new()
    {
        Text = text, TextColor = Ink, FontAttributes = bold ? FontAttributes.Bold : FontAttributes.None
    };

    private static Label Heading(string text, bool major = false)
    {
        var heading = Text(text, bold: true);
        heading.FontSize = major ? 24 : 18;
        SemanticProperties.SetHeadingLevel(heading, major ? SemanticHeadingLevel.Level1 : SemanticHeadingLevel.Level2);
        return heading;
    }

    private void AddValue(VerticalStackLayout layout, string key, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            layout.Children.Add(Text($"{_translate(key)} · {value.Trim()}"));
        }
    }

    private void ShowFeedback(string? key)
    {
        _feedback.Text = key == null ? "" : _translate(key);
        _feedback.IsVisible = key != null;
    }
}
