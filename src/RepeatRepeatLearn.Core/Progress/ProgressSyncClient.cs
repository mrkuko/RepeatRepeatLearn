using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace RepeatRepeatLearn.Core.Progress;

/// <summary>Who is syncing: the account's id and a current access token.</summary>
public sealed record SyncAccount(string UserId, string AccessToken);

/// <summary>What one sync did.</summary>
public sealed record SyncResult(int Sent, int Received);

/// <summary>The account could not be reached or refused the data; the message is for the learner.</summary>
public sealed class SyncException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// Sends a <see cref="ProgressBook"/>'s changes to the account and takes in changes made on other devices, through the
/// database's REST API (Supabase/PostgREST; tables in supabase/migrations). The server keeps the newer record of each
/// question, so the order of devices does not matter.
/// </summary>
/// <param name="account">The signed-in account; with true, after the server refused the token, a refreshed one. Null: signed out.</param>
/// <remarks>
/// Awaits continue on the caller's thread (no ConfigureAwait(false)): the book is changed while syncing, and the app
/// records answers into it on the UI thread, so both must happen there.
/// </remarks>
public sealed class ProgressSyncClient(
    HttpClient http, Uri baseUrl, string apiKey, Func<bool, CancellationToken, Task<SyncAccount?>> account)
{
    /// <summary>Rows per request, both ways (the server returns at most 1000 at a time).</summary>
    public const int PageSize = 500;

    private const string Questions = "question_progress";
    private const string Topics = "topic_progress";

    /// <summary>
    /// Sends what changed here, then (with <paramref name="pull"/>) downloads what changed elsewhere since the last time.
    /// Returns null when nobody is signed in.
    /// </summary>
    /// <exception cref="SyncException">Offline, or the server refused (e.g. the tables are missing).</exception>
    public async Task<SyncResult?> SyncAsync(ProgressBook book, bool pull, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(book);
        if (await account(false, cancellationToken) is not { } who)
            return null;

        var data = book.Data;
        var sent = 0;

        // ---- Send ----
        foreach (var chunk in data.PendingQuestions.ToList().Chunk(PageSize))
        {
            var rows = chunk.Where(data.Questions.ContainsKey).Select(key => QuestionRow.From(who.UserId, key, data.Questions[key])).ToList();
            var stamps = rows.ToDictionary(r => r.Key, r => r.UpdatedAt);
            await SendAsync(Questions, JsonSerializer.Serialize(rows, SyncJson.Default.ListQuestionRow), cancellationToken);
            // Only what was sent counts as sent: a question answered again meanwhile stays pending.
            foreach (var key in chunk)
                if (!data.Questions.TryGetValue(key, out var p) || stamps.GetValueOrDefault(key) == ToOffset(p.UpdatedAt))
                    data.PendingQuestions.Remove(key);
            sent += rows.Count;
        }
        foreach (var chunk in data.PendingTopics.ToList().Chunk(PageSize))
        {
            var rows = chunk.Where(data.Topics.ContainsKey).Select(key => TopicRow.From(who.UserId, key, data.Topics[key])).ToList();
            var stamps = rows.ToDictionary(r => r.Key, r => r.UpdatedAt);
            await SendAsync(Topics, JsonSerializer.Serialize(rows, SyncJson.Default.ListTopicRow), cancellationToken);
            foreach (var key in chunk)
                if (!data.Topics.TryGetValue(key, out var t) || stamps.GetValueOrDefault(key) == ToOffset(t.UpdatedAt))
                    data.PendingTopics.Remove(key);
            sent += rows.Count;
        }

        if (!pull)
            return new SyncResult(sent, 0);

        // ---- Receive ----
        var received = 0;
        data.QuestionsPulledUpTo = await PullAsync(Questions, data.QuestionsPulledUpTo, SyncJson.Default.ListQuestionRow,
            row => { if (book.MergeRemote(row.Key, row.ToProgress())) received++; }, r => r.SyncedAt, cancellationToken);
        data.TopicsPulledUpTo = await PullAsync(Topics, data.TopicsPulledUpTo, SyncJson.Default.ListTopicRow,
            row => { if (book.MergeRemote(row.Key, row.ToProgress())) received++; }, r => r.SyncedAt, cancellationToken);
        return new SyncResult(sent, received);
    }

    private Task SendAsync(string table, string json, CancellationToken cancellationToken) =>
        RequestAsync(() =>
        {
            var request = new HttpRequestMessage(HttpMethod.Post, new Uri(baseUrl, $"rest/v1/{table}?on_conflict=user_id,key"))
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json"),
            };
            request.Headers.TryAddWithoutValidation("Prefer", "resolution=merge-duplicates,return=minimal");
            return request;
        }, cancellationToken);

    private async Task<DateTimeOffset?> PullAsync<TRow>(string table, DateTimeOffset? since,
        System.Text.Json.Serialization.Metadata.JsonTypeInfo<List<TRow>> type, Action<TRow> merge, Func<TRow, DateTimeOffset> syncedAt,
        CancellationToken cancellationToken)
    {
        var newest = since;
        for (var offset = 0; ; offset += PageSize)
        {
            var filter = since is { } s ? "&synced_at=gt." + Uri.EscapeDataString(s.ToString("O", CultureInfo.InvariantCulture)) : "";
            var url = new Uri(baseUrl, $"rest/v1/{table}?select=*{filter}&order=synced_at.asc,key.asc&limit={PageSize}&offset={offset}");
            using var response = await RequestAsync(() => new HttpRequestMessage(HttpMethod.Get, url), cancellationToken);
            var rows = await JsonSerializer.DeserializeAsync(
                await response.Content.ReadAsStreamAsync(cancellationToken), type, cancellationToken) ?? [];
            foreach (var row in rows)
            {
                merge(row);
                if (newest is null || syncedAt(row) > newest)
                    newest = syncedAt(row);
            }
            if (rows.Count < PageSize)
                return newest;
        }
    }

    /// <summary>Sends a request with the account's token; once more with a refreshed token when the server refuses it.</summary>
    private async Task<HttpResponseMessage> RequestAsync(Func<HttpRequestMessage> create, CancellationToken cancellationToken)
    {
        for (var attempt = 0; ; attempt++)
        {
            var who = await account(attempt > 0, cancellationToken)
                ?? throw new SyncException("Not signed in any more.");
            using var request = create();
            request.Headers.Add("apikey", apiKey);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", who.AccessToken);

            HttpResponseMessage response;
            try
            {
                response = await http.SendAsync(request, cancellationToken);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
            {
                throw new SyncException("Can't reach the server; your progress is kept here and sent later.", ex);
            }

            if (response.IsSuccessStatusCode)
                return response;
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            response.Dispose();
            if (response.StatusCode == HttpStatusCode.Unauthorized && attempt == 0)
                continue;
            throw new SyncException(response.StatusCode == HttpStatusCode.NotFound || body.Contains("PGRST205", StringComparison.Ordinal)
                ? "The account's progress tables are missing (supabase/migrations has the SQL to create them)."
                : $"The server refused the progress ({(int)response.StatusCode}): {Shorten(body)}");
        }
    }

    private static string Shorten(string text) => text.Length <= 200 ? text : text[..200] + "…";

    internal static DateTimeOffset ToOffset(DateTime utc) => new(DateTime.SpecifyKind(utc, DateTimeKind.Utc));
}

internal sealed class QuestionRow
{
    [JsonPropertyName("user_id")] public string? UserId { get; set; }
    [JsonPropertyName("key")] public string Key { get; set; } = "";
    [JsonPropertyName("seen")] public int Seen { get; set; }
    [JsonPropertyName("right_count")] public int Right { get; set; }
    [JsonPropertyName("wrong_count")] public int Wrong { get; set; }
    [JsonPropertyName("box")] public int Box { get; set; }
    [JsonPropertyName("due")] public DateOnly? Due { get; set; }
    [JsonPropertyName("last_answered")] public DateTimeOffset? LastAnswered { get; set; }
    [JsonPropertyName("updated_at")] public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>Set by the server; never sent.</summary>
    [JsonPropertyName("synced_at")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public DateTimeOffset SyncedAt { get; set; }

    public static QuestionRow From(string userId, string key, QuestionProgress p) => new()
    {
        UserId = userId,
        Key = key,
        Seen = p.Seen,
        Right = p.Right,
        Wrong = p.Wrong,
        Box = p.Box,
        Due = p.Due,
        LastAnswered = p.LastAnswered is { } last ? ProgressSyncClient.ToOffset(last) : null,
        UpdatedAt = ProgressSyncClient.ToOffset(p.UpdatedAt),
    };

    public QuestionProgress ToProgress() => new()
    {
        Seen = Seen,
        Right = Right,
        Wrong = Wrong,
        Box = Box,
        Due = Due,
        LastAnswered = LastAnswered?.UtcDateTime,
        UpdatedAt = UpdatedAt.UtcDateTime,
    };
}

internal sealed class TopicRow
{
    [JsonPropertyName("user_id")] public string? UserId { get; set; }
    [JsonPropertyName("key")] public string Key { get; set; } = "";
    [JsonPropertyName("notes_read")] public bool NotesRead { get; set; }
    [JsonPropertyName("updated_at")] public DateTimeOffset UpdatedAt { get; set; }

    [JsonPropertyName("synced_at")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public DateTimeOffset SyncedAt { get; set; }

    public static TopicRow From(string userId, string key, TopicProgress t) => new()
    {
        UserId = userId,
        Key = key,
        NotesRead = t.NotesRead,
        UpdatedAt = ProgressSyncClient.ToOffset(t.UpdatedAt),
    };

    public TopicProgress ToProgress() => new() { NotesRead = NotesRead, UpdatedAt = UpdatedAt.UtcDateTime };
}

[JsonSourceGenerationOptions(DefaultIgnoreCondition = JsonIgnoreCondition.Never)]
[JsonSerializable(typeof(List<QuestionRow>))]
[JsonSerializable(typeof(List<TopicRow>))]
internal sealed partial class SyncJson : JsonSerializerContext;
