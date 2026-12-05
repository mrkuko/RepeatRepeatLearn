using CommunityToolkit.Mvvm.Input;
using RepeatRepeatLearn.UI.Services;

namespace RepeatRepeatLearn.UI.ViewModels;

/// <summary>The Account page: who is studying, and signing in or out.</summary>
public sealed partial class AccountViewModel(UserSession session) : ViewModelBase
{
    public UserSession Session { get; } = session;

    /// <summary>Where this device keeps the settings.</summary>
    public string SettingsLocation => SettingsStore.FilePath;

    /// <summary>False until there is a sign-in flow; the Sign in / Create account buttons stay disabled until then.</summary>
    public bool CanSignIn => false;

    [RelayCommand(CanExecute = nameof(CanSignIn))]
    private void SignIn()
    {
        // The sign-in flow goes here; on success: Session.SignIn(new UserProfile(name, email)).
    }

    [RelayCommand(CanExecute = nameof(CanSignIn))]
    private void CreateAccount()
    {
        // The sign-up flow goes here.
    }

    [RelayCommand]
    private void SignOut() => Session.SignOut();
}
