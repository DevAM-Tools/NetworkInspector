// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Agents;

/// <summary>The REST answer shape: status per error code, body, and caching.</summary>
public sealed class RestAnswersTests
{
    /// <summary>The expected status of every error code.</summary>
    private static readonly Dictionary<CommandErrorCode, int> _Statuses = new()
    {
        [CommandErrorCode.UnknownCommand] = 404,
        [CommandErrorCode.InvalidParameters] = 400,
        [CommandErrorCode.InvalidState] = 409,
        [CommandErrorCode.NotFound] = 404,
        [CommandErrorCode.NotAllowed] = 403,
        [CommandErrorCode.LicenseNotAccepted] = 403,
        [CommandErrorCode.LimitExceeded] = 429,
        [CommandErrorCode.Cancelled] = 409,
    };

    /// <summary>Writes an answer into a fresh context and returns it with its body text.</summary>
    /// <param name="answer">The answer.</param>
    /// <returns>The context and the body.</returns>
    private static async Task<(HttpContext Context, string Body)> _WriteAsync(JsonCommandAnswer answer)
    {
        DefaultHttpContext context = new();
        using MemoryStream body = new();
        context.Response.Body = body;
        await RestAnswers.WriteAsync(context, answer);
        await context.Response.BodyWriter.FlushAsync();
        return (context, Encoding.UTF8.GetString(body.ToArray()));
    }

    [Test]
    public async Task EveryErrorCodeHasItsStatus()
    {
        foreach (CommandErrorCode code in Enum.GetValues<CommandErrorCode>())
        {
            int expected = _Statuses.GetValueOrDefault(code, 500);
            await Assert.That(RestAnswers.StatusOf(code)).IsEqualTo(expected);
            await Assert.That(RestAnswers.CodeText(code)).IsEqualTo(expected == 500 ? "Failed" : code.ToString());
        }
    }

    [Test]
    public async Task OkBodyShapeAndNoStore()
    {
        (HttpContext context, string body) = await _WriteAsync(new JsonCommandAnswer(true, "{\"value\":3}", null, 7));

        await Assert.That(context.Response.StatusCode).IsEqualTo(200);
        await Assert.That(body).IsEqualTo("{\"ok\":true,\"result\":{\"value\":3},\"sequence\":7}");
        await Assert.That(context.Response.Headers.CacheControl.ToString()).IsEqualTo("no-store");
        await Assert.That(context.Response.ContentType).IsEqualTo("application/json; charset=utf-8");
    }

    [Test]
    public async Task ErrorBodyNamesCodeMessageAndParameter()
    {
        (HttpContext context, string body) = await _WriteAsync(new JsonCommandAnswer(false, null,
            new CommandError(CommandErrorCode.InvalidParameters, "Amount is missing.", "amount"), 0));

        await Assert.That(context.Response.StatusCode).IsEqualTo(400);
        await Assert.That(body).IsEqualTo("{\"ok\":false,\"error\":{\"code\":\"InvalidParameters\",\"message\":\"Amount is missing.\",\"parameter\":\"amount\"}}");
    }
}

/// <summary>The request checks of <c>POST /api/commands/{name}</c> and the <c>app.exit</c> command, through the
/// host.</summary>
[Category("Slow")] // Slow by design: starts the web host in process.
public sealed class RestCommandsTests
{
    /// <summary>Posts a raw body with a content type.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="path">The path and query.</param>
    /// <param name="body">The body, or null for none.</param>
    /// <param name="mediaType">The media type of the body.</param>
    /// <returns>The status and the body text.</returns>
    private static async Task<(int Status, string Body)> _PostAsync(InProcessSample sample, string path, string? body,
        string mediaType)
    {
        using HttpRequestMessage request = new(HttpMethod.Post, new Uri(path, UriKind.Relative));
        if (body is not null)
        {
            request.Content = new StringContent(body, Encoding.UTF8, mediaType);
        }

        using HttpResponseMessage response = await sample.Http.SendAsync(request);
        return ((int)response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    [Test]
    public async Task FlagsBodiesAndMediaTypes()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();

        (int Status, string Body) badFlag = await _PostAsync(sample, "/api/commands/app.status?dryRun=yes", "{}", "application/json");
        (int Status, string Body) empty = await _PostAsync(sample, "/api/commands/app.status", null, "application/json");
        (int Status, string Body) plain = await _PostAsync(sample, "/api/commands/app.status", "{}", "text/plain");

        await Assert.That(badFlag.Status).IsEqualTo(400);
        await Assert.That(badFlag.Body).Contains("\"parameter\":\"dryRun\"");
        await Assert.That(empty.Status).IsEqualTo(200);
        await Assert.That(plain.Status).IsEqualTo(415);
    }
}

/// <summary>The <c>app.exit</c> command: what it lists, the dry run, and the exit.</summary>
[Category("Slow")] // Slow by design: starts the web host in process.
public sealed class AppExitCommandTests
{
    /// <summary>The texts of the affected lines of an <c>app.exit</c> answer.</summary>
    /// <param name="answer">The answer.</param>
    /// <returns>The texts.</returns>
    private static string[] _Lines(JsonDocument answer) =>
        [.. answer.RootElement.GetProperty("result").GetProperty("affected").EnumerateArray().Select(static line => line.GetProperty(
            "text").GetString()!)];

    [Test]
    public async Task DryRunListsSingularAndPluralAndKeepsRunning()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();
        WebRegistrations web = sample.App.Services.GetRequiredService<WebRegistrations>();

        (_, JsonDocument none) = await sample.PostCommandAsync("app.exit", "{}", "dryRun=true");
        web.Windows.Opened();
        (_, JsonDocument one) = await sample.PostCommandAsync("app.exit", "{}", "dryRun=true");
        web.Windows.Opened();
        (_, JsonDocument two) = await sample.PostCommandAsync("app.exit", "{}", "dryRun=true");
        web.Windows.Closed("test");
        web.Windows.Closed("test");

        await Assert.That(_Lines(none)).Contains("0 windows");
        await Assert.That(_Lines(one)).Contains("1 window");
        await Assert.That(_Lines(two)).Contains("2 windows");
        await Assert.That(none.RootElement.GetProperty("result").GetProperty("exiting").GetBoolean()).IsFalse();
        await Assert.That(sample.Run.IsCompleted).IsFalse();
        none.Dispose();
        one.Dispose();
        two.Dispose();
    }

    [Test]
    public async Task ConfirmedExitEndsTheRunWithZero()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();

        (int status, JsonDocument answer) = await sample.PostCommandAsync("app.exit", "{}", "confirm=true");
        answer.Dispose();

        await Assert.That(status).IsEqualTo(200);
        await Assert.That(await sample.Run.WaitAsync(TimeSpan.FromSeconds(30))).IsEqualTo(0);
    }
}
