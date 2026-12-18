using System.Text.Json;
using Avalonia.Threading;
using Supabase;
using Supabase.Gotrue;
using Supabase.Gotrue.Exceptions;
using static Supabase.Gotrue.Constants;
using RepeatRepeatLearn.Core.Progress;
using Client = Supabase.Client;

namespace RepeatRepeatLearn.UI.Services;

/// <summary>A sign-in or sign-up that did not work, with a message for the learner.</summary>
public sealed class AuthException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// Signing in and out with Supabase Auth. Whoever is signed in is mirrored into <see cref="UserSession"/>,
/// which the views show; the session is kept in a file so the learner stays signed in between runs.
/// </summary>
public sealed class AuthService
{
    private const string DisplayNameKey = "display_name";

    private readonly UserSession _session;
    private readonly Client _client;

    public AuthService(UserSession session, string sessionFilePath)
    {
        _session = session;
        _client = new Client(SupabaseConfig.Url, SupabaseConfig.PublishableKey, new SupabaseOptions
        {
            AutoRefreshToken = true,
            AutoConnectRealtime = false,
            SessionHandler = new FileSessionPersistence(sessionFilePath),
        });
        // Also fires from the background token refresh, e.g. when the account was deleted meanwhile.
        _client.Auth.AddStateChangedListener((_, _) => Dispatcher.UIThread.Post(SyncSession));
    }

    /// <summary>The Supabase client, for reading and writing the learner's data later on.</summary>
    public Client Client => _client;

    /// <summary>At start-up: sign the learner back in from the saved session. Works offline too.</summary>
    public async Task RestoreAsync()
    {
        try
        {
            await _client.InitializeAsync();
        }
        catch (Exception ex) when (IsNetworkError(ex) || ex is GotrueException)
        {
            // Offline or the server hiccuped: the saved session is kept and tried again next time.
        }
        SyncSession();
    }

    /// <summary>
    /// The signed-in account and its access token, for syncing progress; with <paramref name="refresh"/> after the server
    /// refused the token, a new one. Null when nobody is signed in (or the token cannot be renewed now).
    /// </summary>
    public async Task<SyncAccount?> GetSyncAccountAsync(bool refresh, CancellationToken cancellationToken = default)
    {
        if (refresh)
        {
            try
            {
                await _client.Auth.RefreshSession();
            }
            catch (Exception ex) when (ex is GotrueException || IsNetworkError(ex))
            {
                return null;
            }
        }
        return _client.Auth.CurrentSession is { AccessToken: { Length: > 0 } token } && _client.Auth.CurrentUser?.Id is { } id
            ? new SyncAccount(id, token)
            : null;
    }

    public async Task SignInAsync(string email, string password)
    {
        try
        {
            await _client.Auth.SignInWithPassword(email.Trim(), password);
        }
        catch (Exception ex) when (ex is GotrueException || IsNetworkError(ex))
        {
            throw new AuthException(Explain(ex, signingUp: false), ex);
        }
        SyncSession();
    }

    /// <summary>Creates an account. Returns false when it must be confirmed by email before signing in.</summary>
    public async Task<bool> SignUpAsync(string email, string password, string displayName)
    {
        User? created;
        try
        {
            var state = await _client.Auth.SignUpAsync(SignUpType.Email, email.Trim(), password, new SignUpOptions
            {
                Data = new Dictionary<string, object> { [DisplayNameKey] = displayName.Trim() },
            });
            created = state.User;
        }
        catch (Exception ex) when (ex is GotrueException || IsNetworkError(ex))
        {
            throw new AuthException(Explain(ex, signingUp: true), ex);
        }

        // For an email that is already taken, Supabase answers with a made-up user without identities.
        if (created is { Identities.Count: 0 })
            throw new AuthException("An account with this email already exists. Sign in instead.");

        SyncSession();
        return _client.Auth.CurrentUser is not null;
    }

    public async Task SignOutAsync()
    {
        try
        {
            // Local: this device is signed out even when the server cannot be reached.
            await _client.Auth.SignOut(SignOutScope.Local);
        }
        catch (Exception ex) when (ex is GotrueException || IsNetworkError(ex))
        {
        }
        SyncSession();
    }

    private void SyncSession()
    {
        if (_client.Auth.CurrentUser is { } user)
            _session.SignIn(new UserProfile(DisplayName(user), user.Email, user.Id));
        else
            _session.SignOut();
    }

    private static string DisplayName(User user)
    {
        var name = user.UserMetadata?.GetValueOrDefault(DisplayNameKey) switch
        {
            JsonElement { ValueKind: JsonValueKind.String } json => json.GetString(),
            string text => text,
            _ => null,
        };
        if (!string.IsNullOrWhiteSpace(name))
            return name.Trim();
        // No name given: the part of the email before the @.
        return user.Email?.Split('@')[0] is { Length: > 0 } local ? local : "Learner";
    }

    private static bool IsNetworkError(Exception ex) =>
        ex is HttpRequestException or TaskCanceledException or GotrueException
        {
            Reason: FailureHint.Reason.Offline or FailureHint.Reason.NetworkError or FailureHint.Reason.CloudflareNetworkError,
        };

    private static string Explain(Exception ex, bool signingUp)
    {
        if (IsNetworkError(ex))
            return "Can't reach the server. Check your internet connection and try again.";

        return (ex as GotrueException)?.Reason switch
        {
            FailureHint.Reason.UserBadLogin or FailureHint.Reason.UserBadPassword when !signingUp => "Wrong email or password.",
            FailureHint.Reason.UserBadPassword => "That password is too weak. Use at least 6 characters.",
            FailureHint.Reason.UserBadEmailAddress => "That email address doesn't look right.",
            FailureHint.Reason.UserMissingInformation => "Enter your email and password.",
            FailureHint.Reason.UserAlreadyRegistered => "An account with this email already exists. Sign in instead.",
            FailureHint.Reason.UserEmailNotConfirmed => "Confirm your email first: open the link we sent to your inbox.",
            FailureHint.Reason.UserTooManyRequests => "Too many attempts. Wait a minute and try again.",
            _ => $"Something went wrong: {ex.Message}",
        };
    }
}
