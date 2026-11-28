// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information.

namespace NetworkInspector.Generators.Tests;

/// <summary>NIGEN015: a prebuilt <c>LazyString</c> as last argument of a MutField custom-text append.</summary>
internal sealed class LazyAppendDiagnosticsTests
{
    #region NIGEN015

    [Test]
    public async Task FormatLazyAsLastArgumentEmitsNigen015()
    {
        const string source = """
            using NetworkInspector.Core.Fields;
            class C
            {
                void M(MutField m, FieldId id, FieldValue v)
                {
                    m.AppendWithCustomText(id, v, LazyString.FormatLazy(1, static x => ""));
                }
            }
            """;

        GeneratorDriverRunResult result = RunLazyAppendDiagnostics(source);
        await Assert.That(HasDiagnostic(result, "NIGEN015")).IsTrue();
    }

    [Test]
    public async Task LazyAsLastArgumentEmitsNigen015()
    {
        const string source = """
            using NetworkInspector.Core.Fields;
            class C
            {
                void M(MutField m, FieldId id, FieldValue v)
                {
                    m.AppendWithCustomText(id, v, LazyString.Lazy(() => ""));
                }
            }
            """;

        GeneratorDriverRunResult result = RunLazyAppendDiagnostics(source);
        await Assert.That(HasDiagnostic(result, "NIGEN015")).IsTrue();
    }

    [Test]
    public async Task QualifiedFormatLazyAsLastArgumentEmitsNigen015()
    {
        const string source = """
            class C
            {
                void M(NetworkInspector.Core.Fields.MutField m, NetworkInspector.Core.Fields.FieldId id,
                    NetworkInspector.Core.Fields.FieldValue v)
                {
                    m.AppendWithCustomText(id, v, NetworkInspector.Core.Fields.LazyString.FormatLazy(1, static x => ""));
                }
            }
            """;

        GeneratorDriverRunResult result = RunLazyAppendDiagnostics(source);
        await Assert.That(HasDiagnostic(result, "NIGEN015")).IsTrue();
    }

    [Test]
    public async Task PlainFragmentsEmitNoNigen015()
    {
        const string source = """
            using NetworkInspector.Core.Fields;
            class C
            {
                void M(MutField m, FieldId id, FieldValue v)
                {
                    m.AppendWithCustomText(id, v, "x", 1);
                }
            }
            """;

        GeneratorDriverRunResult result = RunLazyAppendDiagnostics(source);
        await Assert.That(HasDiagnostic(result, "NIGEN015")).IsFalse();
    }

    [Test]
    public async Task LazyTextPassedToSetPacketInfoEmitsNoNigen015()
    {
        const string source = """
            using NetworkInspector.Core.Fields;
            class C
            {
                void M(MutField m)
                {
                    m.SetPacketInfo(LazyString.Lazy(() => ""));
                }
            }
            """;

        GeneratorDriverRunResult result = RunLazyAppendDiagnostics(source);
        await Assert.That(HasDiagnostic(result, "NIGEN015")).IsFalse();
    }

    [Test]
    public async Task PlainLazyStringAsLastArgumentEmitsNoNigen015()
    {
        const string source = """
            using NetworkInspector.Core.Fields;
            class C
            {
                void M(MutField m, FieldId id, FieldValue v)
                {
                    m.AppendWithCustomText(id, v, new LazyString("x"));
                }
            }
            """;

        GeneratorDriverRunResult result = RunLazyAppendDiagnostics(source);
        await Assert.That(HasDiagnostic(result, "NIGEN015")).IsFalse();
    }

    #endregion

    #region NIGEN016

    [Test]
    [Arguments("(in LazyContext ctx) => number", true)]
    [Arguments("delegate (in LazyContext ctx) { return local; }", true)]
    [Arguments("static (in LazyContext ctx) => 0", false)]
    [Arguments("Fill", false)]
    [Arguments("(in LazyContext ctx) => _Value", false)]
    [Arguments("static (in LazyContext ctx) => { int inner = 1; return inner; }", false)]
    public async Task LazyCallbackCaptureDiagnostic(string callback, bool expected)
    {
        string source = """
            using NetworkInspector.Core.Fields;
            using NetworkInspector.Core.Protocols;
            class Protocol
            {
                private int _Value = 7;
                private int Fill(in LazyContext ctx) => _Value;
                void Parse(MutField parent, FieldId id, int number)
                {
                    int local = number;
                    parent.AppendLazy(id, FieldValue.None, CALLBACK);
                }
            }
            """.Replace("CALLBACK", callback, StringComparison.Ordinal);

        GeneratorDriverRunResult result = RunLazyAppendDiagnostics(source);
        await Assert.That(HasDiagnostic(result, "NIGEN016")).IsEqualTo(expected);
    }

    #endregion
}
