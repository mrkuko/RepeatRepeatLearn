namespace RepeatRepeatLearn.UI.Services;

/// <summary>
/// The Supabase project the app signs in to. Both values are public by design: they ship inside the app, and
/// what a signed-in user may read or change is decided by the database's row-level security rules.
/// Never put the secret (service_role) key or the database password here; those live in the git-ignored .env.
/// </summary>
public static class SupabaseConfig
{
    public const string Url = "https://cpnryudvmdkloqwvqcod.supabase.co";

    public const string PublishableKey = "sb_publishable_uKEdmglI5hmV-bjyUlkZLg_NC9ZxeEb";
}
