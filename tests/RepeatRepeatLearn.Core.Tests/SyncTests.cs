using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using RepeatRepeatLearn.Core.Loading;
using RepeatRepeatLearn.Core.Model;
using RepeatRepeatLearn.Core.Progress;

namespace RepeatRepeatLearn.Core.Tests;

public class SyncTests
{
    /// <summary>
    /// The two tables of supabase/migrations as the REST API shows them, in memory: rows per user, the newer updated_at
    /// wins, the server stamps synced_at, GET filters on synced_at and pages with limit/offset.
    /// </summary>
    private sealed class FakeServer : HttpMessageHandler
    {
        private readonly Dictionary<string, Dictionary<(string User, string Key), JsonObject>> _tables = new()
        {
            ["question_progress"] = [],
            ["topic_progress"] = [],
        };

        private DateTimeOffset _clock = new(2026, 12, 13, 8, 0, 0, TimeSpan.Zero);

        /// <summary>Access token → user id. A token not in here is refused with 401.</summary>
        public Dictionary<string, string> Tokens { get; } = new() { ["token-ann"] = "ann" };

        public bool TablesExist { get; set; } = true;

        public List<string> Requests { get; } = [];

        public JsonObject? Row(string table, string user, string key) => _tables[table].GetValueOrDefault((user, key));

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add($"{request.Method} {request.RequestUri!.PathAndQuery}");
            Assert.Equal("public-key", request.Headers.GetValues("apikey").Single());
            if (request.Headers.Authorization?.Parameter is not { } token || !Tokens.TryGetValue(token, out var user))
                return new HttpResponseMessage(HttpStatusCode.Unauthorized) { Content = new StringContent("{\"message\":\"JWT expired\"}") };

            var table = request.RequestUri.AbsolutePath.Split('/')[^1];
            if (!TablesExist || !_tables.TryGetValue(table, out var rows))
                return new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("{\"code\":\"PGRST205\"}") };

            var query = request.RequestUri.Query.TrimStart('?').Split('&')
                .Select(p => p.Split('=', 2)).ToDictionary(p => p[0], p => Uri.UnescapeDataString(p[1]));

            if (request.Method == HttpMethod.Post)
            {
                Assert.Contains("resolution=merge-duplicates", request.Headers.GetValues("Prefer").Single());
                foreach (var row in JsonNode.Parse(await request.Content!.ReadAsStringAsync(cancellationToken))!.AsArray().Select(n => n!.AsObject()))
                {
                    Assert.Equal(user, (string?)row["user_id"]); // row-level security: only own rows
                    Assert.Null(row["synced_at"]);              // set by the server only
                    var key = (string)row["key"]!;
                    if (rows.TryGetValue((user, key), out var old)
                        && DateTimeOffset.Parse((string)row["updated_at"]!, CultureInfo.InvariantCulture) <= DateTimeOffset.Parse((string)old["updated_at"]!, CultureInfo.InvariantCulture))
                        continue; // the trigger drops a write that is not newer
                    _clock = _clock.AddMilliseconds(1);
                    var stored = row.DeepClone().AsObject();
                    stored["synced_at"] = _clock.ToString("yyyy-MM-ddTHH:mm:ss.ffffffzzz", CultureInfo.InvariantCulture);
                    rows[(user, key)] = stored;
                }
                return new HttpResponseMessage(HttpStatusCode.Created);
            }

            var since = query.TryGetValue("synced_at", out var gt) ? DateTimeOffset.Parse(gt["gt.".Length..], CultureInfo.InvariantCulture) : (DateTimeOffset?)null;
            var page = rows.Where(r => r.Key.User == user)
                .Select(r => r.Value)
                .Where(r => since is null || DateTimeOffset.Parse((string)r["synced_at"]!, CultureInfo.InvariantCulture) > since)
                .OrderBy(r => DateTimeOffset.Parse((string)r["synced_at"]!, CultureInfo.InvariantCulture)).ThenBy(r => (string)r["key"]!, StringComparer.Ordinal)
                .Skip(int.Parse(query["offset"], CultureInfo.InvariantCulture)).Take(int.Parse(query["limit"], CultureInfo.InvariantCulture))
                .Select(r => r.DeepClone());
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(new JsonArray(page.ToArray()).ToJsonString(), Encoding.UTF8, "application/json"),
            };
        }
    }

    private readonly FakeServer _server = new();

    private ProgressSyncClient Client(string token = "token-ann", Func<string>? refreshed = null) =>
        new(new HttpClient(_server), new Uri("https://example.supabase.co/"), "public-key",
            (refresh, _) => Task.FromResult<SyncAccount?>(new SyncAccount("ann", refresh && refreshed is not null ? refreshed() : token)));

    /// <summary>A device: its own progress and its own clock.</summary>
    private sealed class Device(DateTime start)
    {
        public DateTime Now = start;
        private ProgressBook? _book;
        public ProgressBook Progress => _book ??= new ProgressBook(clock: () => Now);
    }

    private static readonly IReadOnlyList<Question> Questions = PackLoader.Parse("""
        questions:
          - {id: a, question: q, answer: x}
          - {id: b, question: q, answer: x}
        """, "course/01/quiz.yaml").Questions;

    private static readonly Question A = Questions[0];
    private static readonly Question B = Questions[1];

    [Fact]
    public async Task Progress_moves_from_one_device_to_another_and_the_newer_answer_wins()
    {
        var phone = new Device(new DateTime(2026, 12, 13, 9, 0, 0));
        var laptop = new Device(new DateTime(2026, 12, 13, 9, 0, 0));
        var ct = TestContext.Current.CancellationToken;

        phone.Progress.Record(A, correct: true);
        phone.Progress.MarkNotesRead("course/01");
        Assert.Equal(new SyncResult(Sent: 2, Received: 0), await Client().SyncAsync(phone.Progress, pull: true, ct));
        Assert.Empty(phone.Progress.Data.PendingQuestions);
        Assert.Empty(phone.Progress.Data.PendingTopics);

        // The laptop gets it.
        var result = await Client().SyncAsync(laptop.Progress, pull: true, ct);
        Assert.Equal(2, result!.Received);
        Assert.Equal((1, 1), (laptop.Progress.Get(A)!.Box, laptop.Progress.Get(A)!.Right));
        Assert.True(laptop.Progress.NotesRead("course/01"));

        // Later the laptop gets it wrong; the phone learns that on its next sync.
        laptop.Now = laptop.Now.AddHours(2);
        laptop.Progress.Record(A, correct: false);
        await Client().SyncAsync(laptop.Progress, pull: true, ct);
        await Client().SyncAsync(phone.Progress, pull: true, ct);
        Assert.Equal((1, 1, 2), (phone.Progress.Get(A)!.Wrong, phone.Progress.Get(A)!.Right, phone.Progress.Get(A)!.Seen));

        // Nothing goes back and forth once both are in step (times survive the round trip exactly).
        Assert.Equal(new SyncResult(0, 0), await Client().SyncAsync(phone.Progress, pull: true, ct));
        Assert.Equal(new SyncResult(0, 0), await Client().SyncAsync(laptop.Progress, pull: true, ct));
    }

    [Fact]
    public async Task An_older_answer_from_an_offline_device_does_not_overwrite_a_newer_one()
    {
        var phone = new Device(new DateTime(2026, 12, 13, 9, 0, 0));
        var laptop = new Device(new DateTime(2026, 12, 13, 12, 0, 0));
        var ct = TestContext.Current.CancellationToken;

        phone.Progress.Record(B, correct: false);  // 9:00, phone offline
        laptop.Progress.Record(B, correct: true);  // 12:00, synced at once
        await Client().SyncAsync(laptop.Progress, pull: true, ct);

        await Client().SyncAsync(phone.Progress, pull: true, ct); // the phone comes online
        Assert.Equal(0, phone.Progress.Get(B)!.Wrong);              // it took the laptop's newer record
        Assert.Equal(0, (int)_server.Row("question_progress", "ann", B.Key)!["wrong_count"]!);
        Assert.Empty(phone.Progress.Data.PendingQuestions);
    }

    [Fact]
    public async Task A_reset_reaches_the_other_devices()
    {
        var phone = new Device(new DateTime(2026, 12, 13, 9, 0, 0));
        var laptop = new Device(new DateTime(2026, 12, 13, 9, 0, 0));
        var ct = TestContext.Current.CancellationToken;
        phone.Progress.Record(A, true);
        phone.Progress.MarkNotesRead("course/01");
        await Client().SyncAsync(phone.Progress, pull: true, ct);
        await Client().SyncAsync(laptop.Progress, pull: true, ct);
        Assert.NotNull(laptop.Progress.Get(A));

        phone.Now = phone.Now.AddMinutes(5);
        phone.Progress.Reset([A], ["course/01"]);
        Assert.Null(phone.Progress.Get(A));
        await Client().SyncAsync(phone.Progress, pull: true, ct);
        await Client().SyncAsync(laptop.Progress, pull: true, ct);

        Assert.Null(laptop.Progress.Get(A));
        Assert.False(laptop.Progress.NotesRead("course/01"));
        Assert.Equal(0, laptop.Progress.Summarize([A, B]).Seen);
    }

    [Fact]
    public async Task Many_changes_go_in_pages_both_ways()
    {
        var questions = Enumerable.Range(0, 1200)
            .Select(i => A with { Id = $"q{i}", Key = $"course/01/quiz.yaml#q{i}" }).ToList();
        var phone = new Device(new DateTime(2026, 12, 13, 9, 0, 0));
        foreach (var q in questions)
            phone.Progress.Record(q, true);
        var ct = TestContext.Current.CancellationToken;

        await Client().SyncAsync(phone.Progress, pull: false, ct);
        Assert.Equal(3, _server.Requests.Count(r => r.StartsWith("POST", StringComparison.Ordinal))); // 500 + 500 + 200

        var laptop = new Device(new DateTime(2026, 12, 13, 9, 0, 0));
        var result = await Client().SyncAsync(laptop.Progress, pull: true, ct);
        Assert.Equal(1200, result!.Received);
        Assert.Equal(1200, laptop.Progress.Summarize(questions).Seen);

        // The next pull asks only for what is newer than what it has.
        _server.Requests.Clear();
        await Client().SyncAsync(laptop.Progress, pull: true, ct);
        Assert.All(_server.Requests.Where(r => r.Contains("question_progress", StringComparison.Ordinal)), r => Assert.Contains("synced_at=gt.", r));
    }

    [Fact]
    public async Task An_expired_token_is_refreshed_once()
    {
        var phone = new Device(new DateTime(2026, 12, 13, 9, 0, 0));
        phone.Progress.Record(A, true);
        _server.Tokens["token-new"] = "ann";

        var result = await Client(token: "token-old", refreshed: () => "token-new").SyncAsync(phone.Progress, pull: false, TestContext.Current.CancellationToken);
        Assert.Equal(1, result!.Sent);
        Assert.NotNull(_server.Row("question_progress", "ann", A.Key));
    }

    [Fact]
    public async Task Problems_keep_the_changes_for_later()
    {
        var phone = new Device(new DateTime(2026, 12, 13, 9, 0, 0));
        phone.Progress.Record(A, true);
        var ct = TestContext.Current.CancellationToken;

        _server.TablesExist = false;
        var missing = await Assert.ThrowsAsync<SyncException>(() => Client().SyncAsync(phone.Progress, pull: true, ct));
        Assert.Contains("supabase/migrations", missing.Message);
        Assert.Contains(A.Key, phone.Progress.Data.PendingQuestions);

        var offline = new ProgressSyncClient(new HttpClient(new OfflineHandler()), new Uri("https://example.supabase.co/"), "public-key",
            (_, _) => Task.FromResult<SyncAccount?>(new SyncAccount("ann", "token-ann")));
        await Assert.ThrowsAsync<SyncException>(() => offline.SyncAsync(phone.Progress, pull: true, ct));
        Assert.Contains(A.Key, phone.Progress.Data.PendingQuestions);

        var signedOut = new ProgressSyncClient(new HttpClient(_server), new Uri("https://example.supabase.co/"), "public-key",
            (_, _) => Task.FromResult<SyncAccount?>(null));
        Assert.Null(await signedOut.SyncAsync(phone.Progress, pull: true, ct));
    }

    private sealed class OfflineHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new HttpRequestException("No route to host");
    }

    [Fact]
    public void Moving_a_guest_into_an_account_sends_everything()
    {
        var book = new ProgressBook(clock: () => new DateTime(2026, 12, 13, 9, 0, 0));
        book.Record(A, true);
        book.MarkNotesRead("course/01");
        book.Data.PendingQuestions.Clear();
        book.Data.PendingTopics.Clear();
        book.Data.QuestionsPulledUpTo = DateTimeOffset.UnixEpoch;

        book.MarkAllPending();
        Assert.Equal([A.Key], book.Data.PendingQuestions);
        Assert.Equal(["course/01"], book.Data.PendingTopics);
        Assert.Null(book.Data.QuestionsPulledUpTo);
    }

    [Fact]
    public void Progress_saved_before_syncing_existed_gets_a_change_time()
    {
        var data = new ProgressData();
        data.Questions["x#1"] = new QuestionProgress { Seen = 1, Box = 1, LastAnswered = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc) };
        var book = new ProgressBook(data);
        Assert.Equal(new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc), book.Data.Questions["x#1"].UpdatedAt);
    }
}
