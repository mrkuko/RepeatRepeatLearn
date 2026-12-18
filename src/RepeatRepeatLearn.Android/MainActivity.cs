using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Avalonia.Android;

namespace RepeatRepeatLearn.Android;

[Activity(
    Label = "RepeatRepeatLearn",
    Theme = "@style/MyTheme.NoActionBar",
    Icon = "@drawable/icon",
    MainLauncher = true,
    // Opening a file from another app must come to the running app, not start a second one over the same data.
    LaunchMode = LaunchMode.SingleTask,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.UiMode)]
// "Open with…" for .rrl subjects. Android has no type for them, so file managers call them plain binary files.
[IntentFilter([Intent.ActionView],
    Categories = [Intent.CategoryDefault],
    DataScheme = "content",
    DataMimeTypes = ["application/zip", "application/x-zip-compressed", "application/octet-stream"])]
public class MainActivity : AvaloniaMainActivity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        // Coming back from the recent apps repeats the old "open this file", which was dealt with last time.
        if (Intent is { } intent && (savedInstanceState is not null || intent.Flags.HasFlag(ActivityFlags.LaunchedFromHistory)))
            intent.SetData(null);
        base.OnCreate(savedInstanceState);
    }
}
