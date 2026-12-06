// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Commands;

/// <summary>Strict reading of parameters: hostile bodies, unknown, duplicate, and missing members, and the parameters
/// log.</summary>
internal sealed class StrictParametersTests
{
    #region Helpers

    /// <summary>The shape of the counter parameters.</summary>
    private static readonly ParameterShape<CounterAddParameters> _Shape = new();

    /// <summary>Reads a body with the counter shape.</summary>
    /// <param name="json">The body.</param>
    /// <returns>The outcome.</returns>
    private static (bool Read, CounterAddParameters? Value, CommandError Error) _Read(string json)
    {
        bool read = StrictParameters.TryRead(Encoding.UTF8.GetBytes(json), _Shape, "sample.counter.add", out CounterAddParameters? value,
            out CommandError error);
        return (read, value, error);
    }

    #endregion

    #region Card

    [Test, Property("Card", "TEST-CMD-STRICT-HOSTILE")]
    public async Task HostileBodiesAreRefusedWithoutInternals()
    {
        await using CoreHarness harness = new();
        TestCommands commands = new();
        commands.RegisterBase(harness.Commands);
        CommandPipeline pipeline = harness.BuildPipeline();
        CommandCallOptions options = new();
        string[] bodies = ["amount=1", "[1]", "{\"amount\":null}", "{\"amount\":1e400}", "{\"amount\":9223372036854775808}"];

        foreach (string body in bodies)
        {
            JsonCommandAnswer answer = await pipeline.RunJsonAsync("sample.counter.add", Encoding.UTF8.GetBytes(body), CommandOrigin.Mcp,
                options, CancellationToken.None);
            CommandError error = Expect.Error(answer);

            await Assert.That(error.Code).IsEqualTo(CommandErrorCode.InvalidParameters);
            await Assert.That(error.Parameter is "amount" or "parameters").IsTrue();
            await Assert.That(error.Message).DoesNotContain("System.");
            await Assert.That(error.Message).DoesNotContain("Int64");
            await Assert.That(error.Message).DoesNotContain("Path:");
            await Assert.That(error.Message).DoesNotContain("LineNumber");
        }

        await Assert.That(commands.Counter).IsEqualTo(0);
    }

    #endregion

    #region Members

    [Test]
    public async Task UnknownMemberNamedWithTheKnownMembers()
    {
        (bool read, _, CommandError error) = _Read("{\"amount\":1,\"colour\":\"red\"}");

        await Assert.That(read).IsFalse();
        await Assert.That(error.Message).IsEqualTo("Unknown parameter 'colour'; sample.counter.add takes: amount.");
        await Assert.That(error.Parameter).IsEqualTo("colour");
    }

    [Test]
    public async Task UnknownMemberOfAnEmptyShape()
    {
        ParameterShape<NoParameters> shape = new();

        bool read = StrictParameters.TryRead("{\"x\":1}"u8, shape, "test.app.silent", out NoParameters? _, out CommandError error);

        await Assert.That(read).IsFalse();
        await Assert.That(error.Message).IsEqualTo("Unknown parameter 'x'; test.app.silent takes no parameters.");
    }

    [Test]
    public async Task DuplicateMemberNamed()
    {
        (bool read, _, CommandError error) = _Read("{\"amount\":1,\"amount\":2}");

        await Assert.That(read).IsFalse();
        await Assert.That(error.Message).IsEqualTo("Parameter 'amount' appears twice.");
    }

    [Test]
    public async Task MissingRequiredNamed()
    {
        (bool read, _, CommandError error) = _Read("{}");

        await Assert.That(read).IsFalse();
        await Assert.That(error.Message).IsEqualTo("Missing required parameter 'amount'.");
        await Assert.That(error.Parameter).IsEqualTo("amount");
    }

    [Test]
    public async Task EmptyBodyIsEmptyObject()
    {
        ParameterShape<NoParameters> shape = new();

        bool read = StrictParameters.TryRead(ReadOnlySpan<byte>.Empty, shape, "test.app.silent", out NoParameters? value, out _);

        await Assert.That(read).IsTrue();
        await Assert.That(value).IsNotNull();
    }

    [Test]
    public async Task TrailingContentRefused()
    {
        (bool read, _, CommandError error) = _Read("{\"amount\":1} {}");
        (bool notObject, _, CommandError arrayError) = _Read("[]");
        (bool broken, _, CommandError brokenError) = _Read("{\"amount\":");

        await Assert.That(read).IsFalse();
        await Assert.That(error.Message).IsEqualTo("Parameters must be one JSON object.");
        await Assert.That(notObject).IsFalse();
        await Assert.That(arrayError.Message).IsEqualTo("Parameters must be a JSON object.");
        await Assert.That(broken).IsFalse();
        await Assert.That(brokenError.Message).IsEqualTo("Parameters are not valid JSON.");
    }

    [Test]
    public async Task WrongKindNamesTheExpectedKind()
    {
        (bool read, _, CommandError error) = _Read("{\"amount\":\"one\"}");

        await Assert.That(read).IsFalse();
        await Assert.That(error.Message).IsEqualTo("Parameter 'amount' expects a whole number.");
    }

    [Test]
    public async Task ConverterExceptionIsFailed()
    {
        ParameterShape<ThrowingParameters> shape = new();

        bool read = StrictParameters.TryRead("{\"value\":\"x\"}"u8, shape, "test.throwing", out ThrowingParameters? _, out CommandError error,
            out Exception? fault);

        await Assert.That(read).IsFalse();
        await Assert.That(error.Code).IsEqualTo(CommandErrorCode.Failed);
        await Assert.That(fault).IsTypeOf<InvalidOperationException>();
        await Assert.That(error.Message).DoesNotContain("converter boom");
    }

    [Test]
    public async Task KindWordsCoverTheMemberTypes()
    {
        await Assert.That(ParameterShape.KindWord(typeof(int?))).IsEqualTo("a whole number");
        await Assert.That(ParameterShape.KindWord(typeof(double))).IsEqualTo("a number");
        await Assert.That(ParameterShape.KindWord(typeof(bool))).IsEqualTo("true or false");
        await Assert.That(ParameterShape.KindWord(typeof(string[]))).IsEqualTo("a list");
        await Assert.That(ParameterShape.KindWord(typeof(CommandKind))).IsEqualTo("text");
        await Assert.That(ParameterShape.KindWord(typeof(CounterValue))).IsEqualTo("an object");
    }

    [Test]
    public async Task ChoiceWordsNameTheJsonValuesOfEnumsAndEnumLists()
    {
        await Assert.That(ParameterShape.ChoiceWord(typeof(MessageType))).IsEqualTo("one of: error, warning, info");
        await Assert.That(ParameterShape.ChoiceWord(typeof(MessageType?))).IsEqualTo("one of: error, warning, info");
        await Assert.That(ParameterShape.ChoiceWord(typeof(IReadOnlyList<JobState>))).IsEqualTo("a list of: pending, running, completed, cancelled, failed");
        await Assert.That(ParameterShape.ChoiceWord(typeof(CommandOutcome[]))).IsEqualTo("a list of: ok, refused, failed, cancelled");
        await Assert.That(ParameterShape.ChoiceWord(typeof(List<MessageType?>))).IsEqualTo("a list of: error, warning, info");
        await Assert.That(ParameterShape.ChoiceWord(typeof(string))).IsNull();
        await Assert.That(ParameterShape.ChoiceWord(typeof(string[]))).IsNull();
        await Assert.That(ParameterShape.ChoiceWord(typeof(int))).IsNull();
        await Assert.That(ParameterShape.ChoiceWord(typeof(CounterValue))).IsNull();
    }

    [Test]
    public async Task AnUnknownEnumValueNamesTheAllowedValues()
    {
        ParameterShape<ChoiceParameters> shape = new();

        bool single = StrictParameters.TryRead("{\"type\":\"fatal\"}"u8, shape, "test.choice", out ChoiceParameters? _, out CommandError singleError);
        bool list = StrictParameters.TryRead("{\"types\":[\"info\",\"fatal\"]}"u8, shape, "test.choice", out ChoiceParameters? _,
            out CommandError listError);
        bool number = StrictParameters.TryRead("{\"type\":1}"u8, shape, "test.choice", out ChoiceParameters? _, out CommandError numberError);

        await Assert.That(single).IsFalse();
        await Assert.That(singleError).IsEqualTo(new CommandError(CommandErrorCode.InvalidParameters,
            "Parameter 'type' expects one of: error, warning, info.", "type"));
        await Assert.That(list).IsFalse();
        await Assert.That(listError).IsEqualTo(new CommandError(CommandErrorCode.InvalidParameters,
            "Parameter 'types' expects a list of: error, warning, info.", "types"));
        await Assert.That(number).IsFalse();
        await Assert.That(numberError.Message).IsEqualTo("Parameter 'type' expects one of: error, warning, info.");
    }

    #endregion

    #region Parameters log

    [Test]
    public async Task SecretsMaskedTypedAndRaw()
    {
        ParameterShape<LoginParameters> shape = new();
        Limit size = TestLimits.Live(BaseAppLimits.CommandsLogEntrySize);

        string typed = ParameterLog.FromTyped(new LoginParameters("ada", "hunter2"), shape, size).Json;
        string raw = ParameterLog.FromRaw("{ \"user\": \"ada\", \"password\": {\"deep\": \"hunter2\"} }"u8, shape.SecretNames, size).Json;

        await Assert.That(typed).IsEqualTo("{\"user\":\"ada\",\"password\":\"***\"}");
        await Assert.That(raw).IsEqualTo("{\"user\":\"ada\",\"password\":\"***\"}");
    }

    [Test]
    public async Task NotJsonIsDescribed()
    {
        Limit size = TestLimits.Live(BaseAppLimits.CommandsLogEntrySize);

        string raw = ParameterLog.FromRaw("amount=1"u8, _NoSecrets(), size).Json;

        await Assert.That(raw).IsEqualTo("\"(not JSON: 8 B)\"");
        await Assert.That(ParameterLog.NotRead(2_048)).IsEqualTo("\"(not read: 2048 B)\"");
        await Assert.That(ParameterLog.FromRaw(ReadOnlySpan<byte>.Empty, _NoSecrets(), size).Json).IsEqualTo("{}");
    }

    [Test]
    public async Task CutAtCharacterBoundaryWithMark()
    {
        Limit size = TestLimits.Live(BaseAppLimits.CommandsLogEntrySize, "256 B");
        string text = "{\"note\":\"" + new string('a', 245) + "ääää\"}";

        string cut = ParameterLog.FromRaw(Encoding.UTF8.GetBytes(text), _NoSecrets(), size).Json;

        string kept = cut[..cut.IndexOf('…', StringComparison.Ordinal)];
        await Assert.That(Encoding.UTF8.GetByteCount(kept)).IsLessThanOrEqualTo(256);
        await Assert.That(kept).EndsWith("ä");
        await Assert.That(cut).Contains("… The parameters of ");
        await Assert.That(cut).Contains("(setting commands.logEntrySize)");
    }

    [Test]
    public async Task TheMarkKeepsTheCeilingWholeAndCutsOneByteAbove()
    {
        Limit size = TestLimits.Live(BaseAppLimits.CommandsLogEntrySize, "4 KiB");
        ParameterShape<LoginParameters> shape = new();

        // {"user":"…","password":"***"} is 28 bytes around the user name.
        ParameterLogText typedAt = ParameterLog.FromTyped(new LoginParameters(new string('a', 4_096 - 28), "x"), shape,
            size);
        ParameterLogText typedAbove = ParameterLog.FromTyped(new LoginParameters(new string('a', 4_097 - 28), "x"), shape,
            size);
        ParameterLogText rawAt = ParameterLog.FromRaw(Encoding.UTF8.GetBytes("[\"" + new string('b', 4_096 - 4) + "\"]"),
            _NoSecrets(), size);
        ParameterLogText rawAbove = ParameterLog.FromRaw(Encoding.UTF8.GetBytes("[\"" + new string('b', 10_240 - 4) + "\"]"),
            _NoSecrets(), size);

        await Assert.That((typedAt.Shortened, typedAt.Bytes, Encoding.UTF8.GetByteCount(typedAt.Json))).IsEqualTo((
            false, 4_096L, 4_096));
        await Assert.That((typedAbove.Shortened, typedAbove.Bytes)).IsEqualTo((true, 4_097L));
        await Assert.That(typedAbove.Json).Contains("… The parameters of ");
        await Assert.That((rawAt.Shortened, rawAt.Bytes)).IsEqualTo((false, 4_096L));
        await Assert.That((rawAbove.Shortened, rawAbove.Bytes)).IsEqualTo((true, 10_240L));
    }

    [Test]
    public async Task StandInTextsAreWholeWithTheirOwnSize()
    {
        Limit size = TestLimits.Live(BaseAppLimits.CommandsLogEntrySize, "256 B");

        ParameterLogText notJson = ParameterLog.FromRaw("amount=1"u8, _NoSecrets(), size);
        ParameterLogText empty = ParameterLog.FromRaw(ReadOnlySpan<byte>.Empty, _NoSecrets(), size);
        ParameterLogText notRead = ParameterLog.Whole(ParameterLog.NotRead(2_048));
        ParameterLogText letters = ParameterLog.Whole("\"ä\"");

        await Assert.That(notJson).IsEqualTo(new ParameterLogText("\"(not JSON: 8 B)\"", 17, false));
        await Assert.That(empty).IsEqualTo(new ParameterLogText("{}", 2, false));
        await Assert.That(notRead).IsEqualTo(new ParameterLogText("\"(not read: 2048 B)\"", 20, false));
        await Assert.That(letters.Bytes).IsEqualTo(4);
    }

    /// <summary>An empty set of secret names.</summary>
    /// <returns>The set.</returns>
    private static FrozenSet<string> _NoSecrets() => FrozenSet<string>.Empty;

    #endregion

    #region Fixtures

    /// <summary>Parameters with an enum and an enum list.</summary>
    /// <param name="Type">One type.</param>
    /// <param name="Types">Several types.</param>
    public sealed record ChoiceParameters(MessageType? Type = null, IReadOnlyList<MessageType>? Types = null);

    /// <summary>Parameters whose converter throws.</summary>
    /// <param name="Value">A value read by the throwing converter.</param>
    public sealed record ThrowingParameters([property: JsonConverter(typeof(ThrowingConverter))] string Value);

    /// <summary>A converter that throws an exception that is no JSON exception.</summary>
    public sealed class ThrowingConverter : JsonConverter<string>
    {
        /// <inheritdoc/>
        public override string Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            throw new InvalidOperationException("converter boom");

        /// <inheritdoc/>
        public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) => writer
            .WriteStringValue(value);
    }

    #endregion
}
