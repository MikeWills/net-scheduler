using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NcsScheduler.Services;

namespace NcsScheduler.Tests.Services;

public class QrzLookupServiceTests
{
    // ── Fake QRZ endpoint ───────────────────────────────────────────────────

    /// <summary>Answers each request from a queue of responses and records the query strings.</summary>
    private sealed class FakeQrz : HttpMessageHandler
    {
        private readonly Queue<Func<HttpResponseMessage>> _responses = new();
        public List<string> Queries { get; } = [];

        public FakeQrz Reply(string xml)
        {
            _responses.Enqueue(() => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(xml, Encoding.UTF8, "text/xml"),
            });
            return this;
        }

        public FakeQrz ReplyStatus(HttpStatusCode status)
        {
            _responses.Enqueue(() => new HttpResponseMessage(status));
            return this;
        }

        public int Logins => Queries.Count(q => q.Contains("username="));
        public int Lookups => Queries.Count(q => q.Contains("callsign="));

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Queries.Add(request.RequestUri!.Query);
            if (_responses.Count == 0)
                throw new InvalidOperationException($"Unexpected QRZ request: {request.RequestUri.Query}");
            return Task.FromResult(_responses.Dequeue()());
        }
    }

    private sealed class FakeFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private static QrzLookupService Service(FakeQrz qrz, string user = "wx0mik", string pass = "secret") =>
        new(new FakeFactory(qrz),
            Options.Create(new QrzSettings { Username = user, Password = pass }),
            NullLogger<QrzLookupService>.Instance);

    // QRZ replies use a default XML namespace; the service matches on local names.
    private static string Xml(string body) =>
        $"""<?xml version="1.0" encoding="utf-8"?><QRZDatabase version="1.34" xmlns="http://xmldata.qrz.com">{body}</QRZDatabase>""";

    private static string LoginOk(string key = "KEY1") => Xml($"<Session><Key>{key}</Key><SubExp>Wed Jan 1 00:00:00 2027</SubExp></Session>");

    private static string Record(string call, string? fname, string? name, string? email, string key = "KEY1") =>
        Xml($"<Callsign><call>{call}</call>" +
            (fname is null ? "" : $"<fname>{fname}</fname>") +
            (name is null ? "" : $"<name>{name}</name>") +
            (email is null ? "" : $"<email>{email}</email>") +
            $"</Callsign><Session><Key>{key}</Key></Session>");

    // ── Tests ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task Not_configured_returns_message_without_calling_QRZ()
    {
        var qrz = new FakeQrz();
        var svc = Service(qrz, user: "", pass: "");

        var r = await svc.LookupAsync("KD4K");

        Assert.False(svc.IsConfigured);
        Assert.False(r.Found);
        Assert.Equal("QRZ lookup is not configured.", r.Message);
        Assert.Empty(qrz.Queries);
    }

    [Fact]
    public async Task Found_record_returns_full_name_and_email()
    {
        var qrz = new FakeQrz().Reply(LoginOk()).Reply(Record("KD4K", "John Q", "Public", "kd4k@example.com"));

        var r = await Service(qrz).LookupAsync("KD4K");

        Assert.True(r.Found);
        Assert.Equal("KD4K", r.Callsign);
        Assert.Equal("John Q Public", r.Name);
        Assert.Equal("kd4k@example.com", r.Email);
    }

    [Fact]
    public async Task Missing_email_and_first_name_are_handled()
    {
        var qrz = new FakeQrz().Reply(LoginOk()).Reply(Record("KD4K", null, "Public", null));

        var r = await Service(qrz).LookupAsync("KD4K");

        Assert.True(r.Found);
        Assert.Equal("Public", r.Name);
        Assert.Null(r.Email);
    }

    [Fact]
    public async Task Session_key_is_reused_across_lookups()
    {
        var qrz = new FakeQrz()
            .Reply(LoginOk())
            .Reply(Record("KD4K", "A", "B", null))
            .Reply(Record("W9VOF", "C", "D", null));
        var svc = Service(qrz);

        await svc.LookupAsync("KD4K");
        await svc.LookupAsync("W9VOF");

        Assert.Equal(1, qrz.Logins);
        Assert.Equal(2, qrz.Lookups);
        Assert.All(qrz.Queries.Where(q => q.Contains("callsign=")), q => Assert.Contains("s=KEY1", q));
    }

    [Fact]
    public async Task Expired_session_logs_in_again_and_retries_once()
    {
        var qrz = new FakeQrz()
            .Reply(LoginOk("OLD"))
            .Reply(Xml("<Session><Error>Session Timeout</Error></Session>"))
            .Reply(LoginOk("NEW"))
            .Reply(Record("KD4K", "A", "B", null, key: "NEW"));

        var r = await Service(qrz).LookupAsync("KD4K");

        Assert.True(r.Found);
        Assert.Equal(2, qrz.Logins);
        Assert.Contains("s=NEW", qrz.Queries.Last());
    }

    [Fact]
    public async Task Not_found_callsign_returns_message()
    {
        var qrz = new FakeQrz()
            .Reply(LoginOk())
            .Reply(Xml("<Session><Error>Not found: ZZ9ZZZ</Error><Key>KEY1</Key></Session>"));

        var r = await Service(qrz).LookupAsync("ZZ9ZZZ");

        Assert.False(r.Found);
        Assert.Equal("ZZ9ZZZ was not found on QRZ.", r.Message);
        Assert.Equal(1, qrz.Logins); // a valid session is not re-logged-in
    }

    [Fact]
    public async Task Failed_login_returns_credentials_message()
    {
        var qrz = new FakeQrz().Reply(Xml("<Session><Error>Username/password incorrect</Error></Session>"));

        var r = await Service(qrz).LookupAsync("KD4K");

        Assert.False(r.Found);
        Assert.Equal("QRZ login failed. Check the QRZ credentials.", r.Message);
        Assert.Equal(0, qrz.Lookups);
    }

    [Fact]
    public async Task Http_error_returns_unreachable_message()
    {
        var qrz = new FakeQrz().ReplyStatus(HttpStatusCode.ServiceUnavailable);

        var r = await Service(qrz).LookupAsync("KD4K");

        Assert.False(r.Found);
        Assert.Equal("QRZ could not be reached. Try again later.", r.Message);
    }

    [Fact]
    public async Task Malformed_xml_returns_unreachable_message()
    {
        var qrz = new FakeQrz().Reply("<html>Service down</htm");

        var r = await Service(qrz).LookupAsync("KD4K");

        Assert.False(r.Found);
        Assert.Equal("QRZ could not be reached. Try again later.", r.Message);
    }

    [Fact]
    public async Task Credentials_and_callsign_are_url_encoded()
    {
        var qrz = new FakeQrz().Reply(LoginOk()).Reply(Record("KD4K/P", "A", "B", null));

        await Service(qrz, pass: "p&ss=word").LookupAsync("KD4K/P");

        Assert.Contains("password=p%26ss%3Dword", qrz.Queries[0]);
        Assert.Contains("callsign=KD4K%2FP", qrz.Queries[1]);
    }
}
