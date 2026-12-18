using CommunityToolkit.Mvvm.ComponentModel;

namespace RepeatRepeatLearn.UI.Services;

/// <summary>A signed-in learner.</summary>
/// <param name="Id">The account's id (keeps the learner's progress apart from other accounts on the same device).</param>
public sealed record UserProfile(string DisplayName, string? Email = null, string? Id = null);

/// <summary>
/// Who is studying: a signed-in <see cref="UserProfile"/>, or a guest when <see cref="User"/> is null.
/// The sidebar's account card and the Account page show this; a sign-in flow only has to call
/// <see cref="SignIn"/> and <see cref="SignOut"/>.
/// </summary>
public sealed partial class UserSession : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSignedIn), nameof(IsGuest), nameof(DisplayName), nameof(FirstName),
        nameof(StatusText), nameof(Initials))]
    public partial UserProfile? User { get; private set; }

    public bool IsSignedIn => User is not null;
    public bool IsGuest => User is null;

    public string DisplayName => User?.DisplayName ?? "Guest";

    /// <summary>For greetings; null for a guest.</summary>
    public string? FirstName => User?.DisplayName.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();

    public string StatusText => User is null ? "Not signed in" : User.Email ?? "Signed in";

    /// <summary>Up to two letters for the avatar, e.g. "Jane Doe" → "JD"; empty for a guest.</summary>
    public string Initials => User is null
        ? ""
        : string.Concat(User.DisplayName.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(w => char.ToUpperInvariant(w[0])));

    public void SignIn(UserProfile user) => User = user;

    public void SignOut() => User = null;
}
