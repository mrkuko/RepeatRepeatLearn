using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RepeatRepeatLearn.UI.Services;

namespace RepeatRepeatLearn.UI.ViewModels;

/// <summary>The Account page: who is studying, and the sign-in / create-account form.</summary>
public sealed partial class AccountViewModel(UserSession session, AuthService auth, ProgressSync? sync = null) : ViewModelBase
{
    public UserSession Session { get; } = session;

    /// <summary>Syncing the learning progress with the account; null in the designer.</summary>
    public ProgressSync? Sync { get; } = sync;

    [RelayCommand]
    private Task SyncNowAsync() => Sync?.SyncAsync() ?? Task.CompletedTask;

    /// <summary>Where this device keeps the settings.</summary>
    public string SettingsLocation => SettingsStore.FilePath;

    // ---- Form ---------------------------------------------------------------------------

    /// <summary>False: the form signs in; true: it creates an account.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FormTitle), nameof(SubmitText), nameof(SwitchModeText))]
    public partial bool IsSignUp { get; set; }

    public string FormTitle => IsSignUp ? "Create an account" : "Sign in";
    public string SubmitText => IsSignUp ? "Create account" : "Sign in";
    public string SwitchModeText => IsSignUp ? "Already have an account? Sign in" : "New here? Create an account";

    [ObservableProperty]
    public partial string DisplayName { get; set; } = "";

    [ObservableProperty]
    public partial string Email { get; set; } = "";

    [ObservableProperty]
    public partial string Password { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string? ErrorMessage { get; set; }

    public bool HasError => !string.IsNullOrEmpty(ErrorMessage);

    /// <summary>E.g. "check your inbox" after creating an account that needs confirming.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasInfo))]
    public partial string? InfoMessage { get; set; }

    public bool HasInfo => !string.IsNullOrEmpty(InfoMessage);

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    [RelayCommand]
    private void SwitchMode()
    {
        IsSignUp = !IsSignUp;
        ErrorMessage = null;
        InfoMessage = null;
    }

    [RelayCommand]
    private async Task SubmitAsync()
    {
        ErrorMessage = Validate();
        InfoMessage = null;
        if (ErrorMessage is not null)
            return;

        IsBusy = true;
        try
        {
            if (!IsSignUp)
            {
                await auth.SignInAsync(Email, Password);
            }
            else if (!await auth.SignUpAsync(Email, Password, DisplayName))
            {
                InfoMessage = $"Almost done: open the link we sent to {Email.Trim()}, then sign in here.";
                IsSignUp = false;
            }
            Password = "";
        }
        catch (AuthException ex)
        {
            ErrorMessage = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    private string? Validate()
    {
        if (IsSignUp && string.IsNullOrWhiteSpace(DisplayName))
            return "Enter your name.";
        if (string.IsNullOrWhiteSpace(Email) || !Email.Contains('@'))
            return "Enter your email address.";
        if (string.IsNullOrEmpty(Password))
            return "Enter your password.";
        if (IsSignUp && Password.Length < 6)
            return "Use at least 6 characters for the password.";
        return null;
    }

    [RelayCommand]
    private async Task SignOutAsync()
    {
        IsBusy = true;
        try
        {
            await auth.SignOutAsync();
            ErrorMessage = null;
            InfoMessage = null;
        }
        finally
        {
            IsBusy = false;
        }
    }
}
