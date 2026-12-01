using Android.App;
using Android.Content;
using Android.OS;

namespace UPlant.Mobile;

[Activity(Exported = true, NoHistory = true, Theme = "@android:style/Theme.NoDisplay")]
[IntentFilter(
    [Intent.ActionView],
    Categories = [Intent.CategoryDefault, Intent.CategoryBrowsable],
    DataScheme = ReturnScheme,
    DataHost = ReturnHost,
    DataPath = "/")]
public sealed class LoginReturnActivity : Activity
{
    private const string ReturnScheme = "it.unipi.uplant.mobile";
    private const string ReturnHost = "login-complete";

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        // The link only resumes the app. The pending login still needs server approval.
        if (Intent is { Action: Android.Content.Intent.ActionView, Data: { } data }
            && data.Scheme == ReturnScheme && data.Host == ReturnHost && data.Path == "/")
        {
            using var resume = new Intent(this, typeof(MainActivity))
                .AddFlags(ActivityFlags.NewTask | ActivityFlags.ClearTop | ActivityFlags.SingleTop);
            StartActivity(resume);
        }

        Finish();
    }
}
