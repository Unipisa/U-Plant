using System.Globalization;
using System.Net;
using System.Reflection;
using System.Resources;
using System.Text.Json;

namespace UPlant.Mobile;

public partial class MainPage : ContentPage
{
    private static readonly ResourceManager Strings = new("UPlant.Mobile.Resources.Strings", typeof(MainPage).Assembly);
    private static readonly Uri PrivacyPolicyUrl = new("https://pietropicconi.github.io/uplant-mobile-privacy/");
    private const string LanguagePreference = "language";
    private const string ServerPreference = "server";
    private CultureInfo _culture;
    private MobileSession? _session;
    private MobileProfile? _profile;
    private CancellationTokenSource? _login;
    private string? _statusKey;
    private bool _refreshing;

    public MainPage()
    {
        InitializeComponent();
        var savedCulture = Preferences.Default.Get(LanguagePreference, "en-US");
        _culture = CultureInfo.GetCultureInfo(savedCulture == "it-IT" ? "it-IT" : "en-US");

        var configuredServer = typeof(MainPage).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(attribute => attribute.Key == "UPlantServerUrl")?.Value;
        ServerEntry.Text = Preferences.Default.Get(ServerPreference, configuredServer ?? "");
        Render();
    }

    private string Translate(string key) => Strings.GetString(key, _culture) ?? key;

    private void OnItalianClicked(object? sender, EventArgs e) => SetLanguage("it-IT");
    private void OnEnglishClicked(object? sender, EventArgs e) => SetLanguage("en-US");

    private void SetLanguage(string name)
    {
        _culture = CultureInfo.GetCultureInfo(name);
        Preferences.Default.Set(LanguagePreference, name);
        Render();
    }

    private void SetStatus(string? key)
    {
        _statusKey = key;
        Render();
    }

    private void Render()
    {
        LoginPanel.IsVisible = _profile == null;
        ProfilePanel.IsVisible = _profile != null;
        LoginTitle.Text = Translate("LoginTitle");
        ServerLabel.Text = Translate("Server");
        SemanticProperties.SetDescription(ServerEntry, ServerLabel.Text);
        ServerEntry.Placeholder = "https://…";
        ServerEntry.IsEnabled = _login == null;
        LoginButton.Text = Translate("SignIn");
        LoginButton.IsEnabled = _login == null;
        CancelButton.Text = Translate("Cancel");
        CancelButton.IsVisible = _login != null;
        PrivacyPolicyButton.Text = Translate("PrivacyPolicy");
        ItalianButton.IsEnabled = _culture.Name != "it-IT";
        EnglishButton.IsEnabled = _culture.Name != "en-US";

        DisplayNameLabel.Text = string.IsNullOrWhiteSpace(_profile?.DisplayName) ? "UPlant" : _profile.DisplayName;
        IndividualButton.Text = Translate("Individual");
        IndividualButton.IsVisible = _profile?.CanViewIndividual == true;
        LabelsButton.Text = Translate("Labels");
        LabelsButton.IsVisible = _profile?.CanUseLabels == true;
        TreesButton.Text = Translate("Trees");
        TreesButton.IsVisible = _profile?.CanViewTrees == true;
        RoutesButton.Text = Translate("Routes");
        RoutesButton.IsVisible = _profile?.CanViewRoutes == true;
        SignOutButton.Text = Translate("SignOut");

        var status = _statusKey;
        if (status == null && _profile != null
            && !IndividualButton.IsVisible && !LabelsButton.IsVisible && !TreesButton.IsVisible && !RoutesButton.IsVisible)
        {
            status = "NoPermissions";
        }

        StatusLabel.IsVisible = status != null;
        StatusLabel.Text = status == null ? "" : Translate(status);
        ApprovalCodeLabel.IsVisible = _login != null && !string.IsNullOrEmpty(ApprovalCodeLabel.Text);
    }

    private async void OnPrivacyPolicyClicked(object? sender, EventArgs e)
    {
        try
        {
            if (!await Browser.Default.OpenAsync(PrivacyPolicyUrl, BrowserLaunchMode.External))
            {
                SetStatus("BrowserError");
            }
        }
        catch (Exception ex) when (ex is FeatureNotSupportedException or Android.Content.ActivityNotFoundException)
        {
            SetStatus("BrowserError");
        }
    }

    private async void OnLoginClicked(object? sender, EventArgs e)
    {
        if (_login != null)
        {
            return;
        }

        if (!MobileSession.TryGetServer(ServerEntry.Text, out var server))
        {
            SetStatus("InvalidServer");
            ServerEntry.Focus();
            return;
        }

        Preferences.Default.Set(ServerPreference, server.AbsoluteUri);
        using var login = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        _login = login;
        var session = new MobileSession(server);
        var (verifier, challenge) = MobileSession.CreateLogin();
        ApprovalCodeLabel.Text = challenge[..8];
        SetStatus("ConfirmInBrowser");
        SemanticScreenReader.Default.Announce($"{StatusLabel.Text} {ApprovalCodeLabel.Text}");

        try
        {
            // Give the user a chance to read the matching code before opening the browser.
            await DisplayAlertAsync(Translate("MatchCode"), challenge[..8], Translate("OpenBrowser"));
            login.Token.ThrowIfCancellationRequested();
            if (!await Browser.Default.OpenAsync(
                    session.Page($"mobile/auth/approve?challenge={challenge}&returnToApp=true", _culture.Name),
                    BrowserLaunchMode.SystemPreferred))
            {
                SetStatus("BrowserError");
                return;
            }

            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(3));
            while (await timer.WaitForNextTickAsync(login.Token))
            {
                var profile = await session.ExchangeAsync(verifier, login.Token);
                if (profile == null)
                {
                    continue;
                }

                _session = session;
                _profile = profile;
                SetStatus(null);
                break;
            }
        }
        catch (OperationCanceledException)
        {
            if (_statusKey != "Cancelled")
            {
                SetStatus(login.IsCancellationRequested ? "ApprovalExpired" : "ConnectionError");
            }
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.Forbidden)
        {
            SetStatus("AccessDenied");
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or FeatureNotSupportedException)
        {
            SetStatus("ConnectionError");
        }
        finally
        {
            if (_session != session)
            {
                session.Dispose();
            }

            _login = null;
            ApprovalCodeLabel.Text = "";
            Render();
        }
    }

    private void OnCancelClicked(object? sender, EventArgs e)
    {
        SetStatus("Cancelled");
        _login?.Cancel();
    }

    internal async Task RefreshProfileAsync()
    {
        var session = _session;
        if (session == null || _refreshing)
        {
            return;
        }

        _refreshing = true;
        try
        {
            var profile = await session.ProfileAsync();
            if (_session == session)
            {
                _profile = profile;
                SetStatus(null);
            }
        }
        catch (HttpRequestException ex) when (ex.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            if (_session == session)
            {
                EndSession("SessionEnded");
                session.Dispose();
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException)
        {
            if (_session == session)
            {
                SetStatus("ConnectionError");
            }
        }
        catch (ObjectDisposedException) when (_session != session)
        {
            // Signing out discarded the HTTP client while the refresh was in flight.
        }
        finally
        {
            _refreshing = false;
        }
    }

    private async void OnSignOutClicked(object? sender, EventArgs e)
    {
        using var session = _session;
        EndSession(null);
        if (session == null)
        {
            return;
        }

        try
        {
            await session.SignOutAsync();
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
        {
            // The session cookie lives only in this client and is discarded on exit.
        }
    }

    private void EndSession(string? status)
    {
        _session = null;
        _profile = null;
        SetStatus(status);
    }

    private async void OnIndividualClicked(object? sender, EventArgs e)
    {
        if (_profile?.CanViewIndividual == true)
        {
            await OpenIndividualSearchAsync(showPrint: false);
        }
    }

    private async void OnTreesClicked(object? sender, EventArgs e)
    {
        if (_session is { } session && _profile?.CanViewTrees == true && Navigation.NavigationStack.Count == 1)
        {
            await Navigation.PushAsync(new TreeSearchPage(session, _culture.Name, Translate), animated: false);
        }
    }

    private async void OnRoutesClicked(object? sender, EventArgs e)
    {
        if (_session is { } session && _profile?.CanViewRoutes == true && Navigation.NavigationStack.Count == 1)
        {
            await Navigation.PushAsync(new RoutesPage(session, _culture.Name, Translate), animated: false);
        }
    }

    private async void OnLabelsClicked(object? sender, EventArgs e)
    {
        if (_profile?.CanUseLabels == true)
        {
            await OpenIndividualSearchAsync(showPrint: true);
        }
    }

    private async Task OpenIndividualSearchAsync(bool showPrint)
    {
        if (_session is { } session && Navigation.NavigationStack.Count == 1)
        {
            await Navigation.PushAsync(new IndividualSearchPage(session, _culture.Name, Translate, showPrint), animated: false);
        }
    }
}
