// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Access;

/// <summary>The in-memory access token: off at first, one line per switch-on and rotation, exact matching, redaction,
/// no file.</summary>
public sealed class AccessTokenTests
{
    /// <summary>A token over a string writer.</summary>
    /// <param name="output">The writer.</param>
    /// <param name="redactor">The redactor.</param>
    /// <returns>The token.</returns>
    private static AccessToken _Token(TextWriter output, SecretRedactor redactor) => new(output, redactor,
        new RecordingSink());

    /// <summary>The non-empty lines of a writer.</summary>
    /// <param name="output">The writer.</param>
    /// <returns>The lines.</returns>
    private static string[] _Lines(StringWriter output) =>
        output.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    [Test]
    public async Task OffAtFirst()
    {
        using StringWriter output = new();
        AccessToken token = _Token(output, new());

        await Assert.That(token.IsOn).IsFalse();
        await Assert.That(token.Matches("anything")).IsFalse();
        await Assert.That(token.TryRead(out _)).IsFalse();
        await Assert.That(token.TryRotate()).IsFalse();
        await Assert.That(output.ToString()).IsEmpty();
    }

    [Test]
    public async Task SwitchOnWritesOneLineOnce()
    {
        using StringWriter output = new();
        AccessToken token = _Token(output, new());

        token.SwitchOn();
        token.SwitchOn();

        string[] lines = _Lines(output);
        _ = token.TryRead(out string? value);
        await Assert.That(lines.Length).IsEqualTo(1);
        await Assert.That(lines[0]).IsEqualTo("Access token: " + value);
        await Assert.That(value!.Length).IsEqualTo(43);
        await Assert.That(value.All(static c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_')).IsTrue();
        await Assert.That(token.Matches(value)).IsTrue();
    }

    [Test]
    public async Task RotateReplacesTheTokenAndSaysSo()
    {
        using StringWriter output = new();
        SecretRedactor redactor = new();
        AccessToken token = _Token(output, redactor);
        List<bool> replaced = [];
        token.Replaced += replaced.Add;
        token.SwitchOn();
        _ = token.TryRead(out string? first);

        await Assert.That(token.TryRotate()).IsTrue();
        _ = token.TryRead(out string? second);
        token.SwitchOff();

        await Assert.That(_Lines(output)[1]).IsEqualTo("Access token rotated: " + second);
        await Assert.That(second).IsNotEqualTo(first);
        await Assert.That(token.Matches(first)).IsFalse();
        await Assert.That(replaced).IsEquivalentTo([true, false]);
        await Assert.That(token.IsOn).IsFalse();
        await Assert.That(token.Matches(second)).IsFalse();
        await Assert.That(redactor.Redact(first!)).IsEqualTo(first);
        await Assert.That(redactor.Redact(second!)).IsEqualTo(second);
    }

    [Test]
    public async Task RedactorKnowsTheLiveTokenOnly()
    {
        using StringWriter output = new();
        SecretRedactor redactor = new();
        AccessToken token = _Token(output, redactor);
        token.SwitchOn();
        _ = token.TryRead(out string? value);

        await Assert.That(redactor.Redact("Bearer " + value)).IsEqualTo("Bearer ***");
    }

    [Test]
    [Arguments(0)]
    [Arguments(42)]
    [Arguments(44)]
    [Arguments(65)]
    public async Task WrongLengthsNeverMatch(int length)
    {
        using StringWriter output = new();
        AccessToken token = _Token(output, new());
        token.SwitchOn();
        _ = token.TryRead(out string? value);
        string presented = length <= 43
            ? value![..length]
            : value + new string('A', length - 43);

        await Assert.That(token.Matches(presented)).IsFalse();
    }

    [Test]
    public async Task ConcurrentSwitchOnMakesOneTokenAndOneLine()
    {
        using StringWriter output = new();
        AccessToken token = _Token(TextWriter.Synchronized(output), new());
        using Barrier start = new(16);

        Task[] calls = [.. Enumerable.Range(0, 16).Select(worker => Task.Run(() =>
        {
            start.SignalAndWait();
            token.SwitchOn();
        }))];
        await Task.WhenAll(calls);

        await Assert.That(_Lines(output).Length).IsEqualTo(1);
    }

    [Test]
    public async Task RotationsDuringMatchesStayConsistent()
    {
        using StringWriter output = new();
        AccessToken token = _Token(TextWriter.Synchronized(output), new());
        token.SwitchOn();
        int malformedReads = 0;
        int validReads = 0;
        using CancellationTokenSource stop = new();
        Task[] readers = [.. Enumerable.Range(0, 4).Select(worker => Task.Run(() =>
        {
            while (!stop.IsCancellationRequested)
            {
                if (token.TryRead(out string? live))
                {
                    if (!_IsValidBase64UrlToken(live))
                    {
                        _ = Interlocked.Increment(ref malformedReads);
                    }
                    else
                    {
                        _ = Interlocked.Increment(ref validReads);
                    }

                    _ = token.Matches(live);
                }
            }
        }))];
        Task[] rotators = [.. Enumerable.Range(0, 8).Select(worker => Task.Run(() =>
        {
            for (int round = 0; round < 50; round++)
            {
                _ = token.TryRotate();
            }
        }))];

        await Task.WhenAll(rotators);
        await stop.CancelAsync();
        await Task.WhenAll(readers);

        _ = token.TryRead(out string? final);
        await Assert.That(malformedReads).IsEqualTo(0);
        await Assert.That(validReads).IsGreaterThan(0);
        await Assert.That(_Lines(output)[^1]).EndsWith(": " + final);
        await Assert.That(token.Matches(final)).IsTrue();
    }

    /// <summary>Whether <paramref name="value"/> is a complete 43-character base64url token with no zeroed
    /// bytes.</summary>
    /// <param name="value">The token text.</param>
    /// <returns><see langword="true"/> when well formed.</returns>
    private static bool _IsValidBase64UrlToken(string value)
    {
        if (value.Length != AccessToken.Length)
        {
            return false;
        }

        foreach (char c in value)
        {
            if (!char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_'))
            {
                return false;
            }
        }

        return true;
    }

    [Test]
    public async Task ThrowingWriterGivesOneWarningWithoutTheToken()
    {
        using ThrowingWriter output = new();
        RecordingSink sink = new();
        AccessToken token = new(output, new(), sink);

        token.SwitchOn();
        _ = token.TryRotate();
        _ = token.TryRead(out string? value);

        await Assert.That(sink.Entries.Count).IsEqualTo(1);
        await Assert.That(sink.Entries.Single().Type).IsEqualTo(MessageType.Warning);
        await Assert.That(sink.Entries.Single().Text).DoesNotContain(value!);
        await Assert.That(token.IsOn).IsTrue();
    }

    [Test]
    public async Task NoMemberWritesAFile()
    {
        using TempFolder temp = new();
        string before = Environment.CurrentDirectory;
        using StringWriter output = new();
        AccessToken token = _Token(output, new());

        token.SwitchOn();
        _ = token.TryRotate();
        _ = token.Matches("x");
        token.SwitchOff();

        await Assert.That(Directory.EnumerateFileSystemEntries(temp.Path).Any()).IsFalse();
        await Assert.That(Environment.CurrentDirectory).IsEqualTo(before);
    }
}

/// <summary>The browser sessions: random ids, a bound of 64, end all, end all but one, and the keep
/// reservation.</summary>
public sealed class AccessSessionsTests
{
    [Test]
    public async Task OpenGivesDistinctValidIds()
    {
        AccessSessions sessions = new();

        string first = sessions.Open();
        string second = sessions.Open();

        await Assert.That(first).IsNotEqualTo(second);
        await Assert.That(first.Length).IsEqualTo(43);
        await Assert.That(sessions.IsValid(first)).IsTrue();
        await Assert.That(sessions.IsValid(second)).IsTrue();
    }

    [Test]
    public async Task UnknownAndMalformedIdsAreRefused()
    {
        AccessSessions sessions = new();
        _ = sessions.Open();

        await Assert.That(sessions.IsValid(null)).IsFalse();
        await Assert.That(sessions.IsValid(string.Empty)).IsFalse();
        await Assert.That(sessions.IsValid(new string('a', 43))).IsFalse();
        await Assert.That(sessions.IsValid(new string('a', 65))).IsFalse();
    }

    [Test]
    public async Task EndAllEndsEveryId()
    {
        AccessSessions sessions = new();
        string first = sessions.Open();
        string second = sessions.Open();

        sessions.EndAll();

        await Assert.That(sessions.IsValid(first)).IsFalse();
        await Assert.That(sessions.IsValid(second)).IsFalse();
    }

    [Test]
    public async Task The65thOpenEndsTheOldest()
    {
        AccessSessions sessions = new();
        string[] ids = [.. Enumerable.Range(0, 65).Select(index => sessions.Open())];

        await Assert.That(sessions.IsValid(ids[0])).IsFalse();
        await Assert.That(ids[1..].All(sessions.IsValid)).IsTrue();
    }

    [Test]
    public async Task ConcurrentOpensKeepTheBound()
    {
        AccessSessions sessions = new();
        System.Collections.Concurrent.ConcurrentBag<string> opened = [];
        using Barrier start = new(8);

        Task[] openers = [.. Enumerable.Range(0, 8).Select(worker => Task.Run(() =>
        {
            start.SignalAndWait();
            for (int index = 0; index < 4; index++)
            {
                opened.Add(sessions.Open());
            }
        }))];
        await Task.WhenAll(openers);

        // 32 ids fit under the bound: none may be lost to a lost update.
        await Assert.That(opened.Count(sessions.IsValid)).IsEqualTo(32);
    }

    [Test]
    public async Task EndAllExceptKeepsExactlyOne()
    {
        AccessSessions sessions = new();
        string keep = sessions.Open();
        string other = sessions.Open();

        sessions.EndAllExcept(keep);

        await Assert.That(sessions.IsValid(keep)).IsTrue();
        await Assert.That(sessions.IsValid(other)).IsFalse();
    }

    [Test]
    public async Task EndAllExceptUnknownOrNullEndsAll()
    {
        AccessSessions sessions = new();
        string first = sessions.Open();
        sessions.EndAllExcept("unknown");
        string second = sessions.Open();
        sessions.EndAllExcept(null);

        await Assert.That(sessions.IsValid(first)).IsFalse();
        await Assert.That(sessions.IsValid(second)).IsFalse();
    }

    [Test]
    public async Task ReservationIsTakenOnceAndClearedByTheLease()
    {
        AccessSessions sessions = new();

        using (sessions.ReserveKeep("a"))
        {
            await Assert.That(sessions.TakeKeep()).IsEqualTo("a");
            await Assert.That(sessions.TakeKeep()).IsNull();
        }

        IDisposable lease = sessions.ReserveKeep("b");
        lease.Dispose();
        await Assert.That(sessions.TakeKeep()).IsNull();

        using (sessions.ReserveKeep("c"))
        {
            using (sessions.ReserveKeep("d"))
            {
                await Assert.That(sessions.TakeKeep()).IsEqualTo("d");
            }
        }
    }
}

/// <summary>A window's rotation keeps its own session through the reservation.</summary>
public sealed class WindowSessionTests
{
    /// <summary>Registrations with a token wired to the sessions as the run wires them.</summary>
    /// <param name="output">The token's output.</param>
    /// <returns>The registrations.</returns>
    private static WebRegistrations _Wired(StringWriter output)
    {
        WebRegistrations web = new();
        AccessSessions sessions = new();
        StartLinks links = new(TimeProvider.System, new LimitWriter(BaseAppLimits.AccessStartLinkLifetime).Limit, web
            .Redactor);
        AccessToken token = new(output, web.Redactor, new RecordingSink());
        token.Replaced += WebSessionParts.OnTokenReplaced(sessions, links);
        web.Token = token;
        web.Sessions = sessions;
        web.StartLinks = links;
        token.SwitchOn();
        return web;
    }

    [Test]
    public async Task ReservationHoldsOnlyDuringTheCall()
    {
        WebRegistrations web = new() { Sessions = new() };
        WindowSession window = new(web) { SessionId = "w" };

        string? during = await window.RunKeepingSessionAsync(() => ValueTask.FromResult(web.Sessions.TakeKeep()));
        await Assert.That(during).IsEqualTo("w");

        await Assert.That(async () => await window.RunKeepingSessionAsync<int>(static () =>
            throw new InvalidOperationException("x")))
            .Throws<InvalidOperationException>();
        await Assert.That(web.Sessions.TakeKeep()).IsNull();
    }

    [Test]
    public async Task WithoutSessionsTheCallJustRuns()
    {
        WindowSession window = new(new WebRegistrations());

        int value = await window.RunKeepingSessionAsync(static () => ValueTask.FromResult(7));

        await Assert.That(value).IsEqualTo(7);
    }

    [Test]
    public async Task RotationInsideKeepsTheWindowAndOutsideEndsAll()
    {
        using StringWriter output = new();
        WebRegistrations web = _Wired(output);
        AccessSessions sessions = web.Sessions!;
        string mine = sessions.Open();
        string other = sessions.Open();
        WindowSession window = new(web) { SessionId = mine };

        _ = await window.RunKeepingSessionAsync(() => ValueTask.FromResult(web.Token!.TryRotate()));
        bool mineAfterInside = sessions.IsValid(mine);
        bool otherAfterInside = sessions.IsValid(other);
        _ = web.Token!.TryRotate();

        await Assert.That(mineAfterInside).IsTrue();
        await Assert.That(otherAfterInside).IsFalse();
        await Assert.That(sessions.IsValid(mine)).IsFalse();
    }

    [Test]
    public async Task SwitchOffEndsAll()
    {
        using StringWriter output = new();
        WebRegistrations web = _Wired(output);
        string mine = web.Sessions!.Open();
        WindowSession window = new(web) { SessionId = mine };

        _ = await window.RunKeepingSessionAsync(() =>
        {
            web.Token!.SwitchOff();
            return ValueTask.FromResult(0);
        });

        await Assert.That(web.Sessions.IsValid(mine)).IsFalse();
    }
}

/// <summary>Start links: one use, a lifetime, and a clear.</summary>
public sealed class StartLinksTests
{
    /// <summary>Start links over a manual clock with the default lifetime.</summary>
    /// <param name="time">The clock.</param>
    /// <param name="redactor">The redactor.</param>
    /// <returns>The links.</returns>
    private static StartLinks _Links(ManualTime time, SecretRedactor redactor) =>
        new(time, new LimitWriter(BaseAppLimits.AccessStartLinkLifetime).Limit, redactor);

    [Test]
    public async Task UnknownUsedExpiredValid()
    {
        ManualTime time = new();
        SecretRedactor redactor = new();
        StartLinks links = _Links(time, redactor);
        string used = links.Issue();
        string old = links.Issue();

        StartLinkResult first = links.TryConsume(used);
        StartLinkResult second = links.TryConsume(used);
        StartLinkResult unknown = links.TryConsume("nope");
        StartLinkResult none = links.TryConsume(null);
        time.Advance(TimeSpan.FromSeconds(61));
        StartLinkResult expired = links.TryConsume(old);

        await Assert.That(first.Outcome).IsEqualTo(StartLinkOutcome.Valid);
        await Assert.That(second.Outcome).IsEqualTo(StartLinkOutcome.Used);
        await Assert.That(unknown.Outcome).IsEqualTo(StartLinkOutcome.Unknown);
        await Assert.That(none.Outcome).IsEqualTo(StartLinkOutcome.Unknown);
        await Assert.That(expired.Outcome).IsEqualTo(StartLinkOutcome.Expired);
        await Assert.That(expired.Sentence).Contains("access.startLinkLifetime");
        await Assert.That(redactor.Redact(used)).IsEqualTo("***");
        await Assert.That(redactor.Redact(old)).IsEqualTo("***");
    }

    [Test]
    public async Task OnlyTheLastSixteenRetiredKeysStayRedacted()
    {
        ManualTime time = new();
        SecretRedactor redactor = new();
        StartLinks links = _Links(time, redactor);
        string[] keys = [.. Enumerable.Range(0, 18).Select(index => links.Issue())];
        time.Advance(TimeSpan.FromSeconds(61));

        _ = links.TryConsume(null);

        await Assert.That(redactor.Redact(keys[0])).IsEqualTo(keys[0]);
        await Assert.That(redactor.Redact(keys[1])).IsEqualTo(keys[1]);
        await Assert.That(keys[2..].All(key => redactor.Redact(key) == "***")).IsTrue();
    }

    [Test]
    public async Task ConcurrentConsumeHasOneWinner()
    {
        StartLinks links = _Links(new(), new());
        string key = links.Issue();
        using Barrier start = new(8);

        StartLinkOutcome[] outcomes = await Task.WhenAll(Enumerable.Range(0, 8).Select(worker => Task.Run(() =>
        {
            start.SignalAndWait();
            return links.TryConsume(key).Outcome;
        })));

        await Assert.That(outcomes.Count(static outcome => outcome == StartLinkOutcome.Valid)).IsEqualTo(1);
    }

    [Test]
    public async Task ClearMakesAnUnusedKeyUnknown()
    {
        SecretRedactor redactor = new();
        StartLinks links = _Links(new(), redactor);
        string key = links.Issue();

        await Assert.That(redactor.Redact(key)).IsEqualTo("***");
        links.Clear();

        await Assert.That(links.TryConsume(key).Outcome).IsEqualTo(StartLinkOutcome.Unknown);
        await Assert.That(redactor.Redact(key)).IsEqualTo(key);
    }
}

/// <summary>The secret redactor.</summary>
public sealed class SecretRedactorTests
{
    [Test]
    public async Task CleanTextIsTheSameInstance()
    {
        SecretRedactor redactor = new();
        redactor.Add("secret");
        string text = "nothing to hide";

        await Assert.That(redactor.Redact(text)).IsSameReferenceAs(text);
    }

    [Test]
    public async Task EverySecretIsReplaced()
    {
        SecretRedactor redactor = new();
        redactor.Add("alpha");
        redactor.Add("beta");
        redactor.Add(string.Empty);

        await Assert.That(redactor.Redact("alpha and beta and alpha")).IsEqualTo("*** and *** and ***");
    }

    [Test]
    public async Task RemovedSecretIsKept()
    {
        SecretRedactor redactor = new();
        redactor.Add("alpha");
        redactor.Remove("alpha");
        redactor.Remove("never added");

        await Assert.That(redactor.Redact("alpha")).IsEqualTo("alpha");
    }
}
