// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Jobs.Tests;

/// <summary>The instance a job belongs to: the jobs library checks only its form <c>kind:instance</c>, never what the
/// instance is.</summary>
internal sealed class JobInstanceTests
{
    /// <summary>The sentence of a malformed instance.</summary>
    private const string _FormRule = "The job instance must have the form kind:instance: a lower-case letter and up to 63 lower-case letters "
        + "and digits, a colon, and 1 to 128 letters, digits, dots, dashes, or underscores.";

    /// <summary>A request with an instance.</summary>
    /// <param name="instance">The instance text, or null for none.</param>
    /// <returns>The request.</returns>
    private static JobRequest _Request(string? instance) => new("Count", "Counts", "test.count", "Tests") { Instance = instance };

    /// <summary>A manager with the default of jobs.endedKept.</summary>
    /// <returns>The manager; the caller disposes it.</returns>
    private static JobManager _Manager() => new(TimeProvider.System, new LimitWriter(JobsLimits.EndedKept).Limit);

    /// <summary>The malformed instance texts of the card.</summary>
    /// <returns>The texts.</returns>
    public static IEnumerable<string> MalformedInstances() => ["counter 1", "counter:", ":1", new string('c', 300), "a:b:c"];

    [Test, Property("Card", "TEST-INSTANCE-ENTRIES-FORM")]
    [MethodDataSource(nameof(MalformedInstances))]
    public async Task AMalformedInstanceIsRefusedNamingTheFormAndStartsNoJob(string instance)
    {
        await using JobManager jobs = _Manager();

        bool started = jobs.TryStart(_Request(instance), static _ => ValueTask.CompletedTask, out JobHandle? job,
            out JobFailure? failure);

        await Assert.That(started).IsFalse();
        await Assert.That(job).IsNull();
        await Assert.That(failure).IsEqualTo(new JobFailure(JobFailureCode.InvalidRequest, _FormRule));
        await Assert.That(jobs.Read()).IsEmpty();
    }

    [Test, Property("Card", "TEST-INSTANCE-ENTRIES-FORM")]
    [Arguments("counter:1")]
    [Arguments(null)]
    public async Task AWellFormedInstanceAndNoInstanceAreAccepted(string? instance)
    {
        await using JobManager jobs = _Manager();

        bool started = jobs.TryStart(_Request(instance), static _ => ValueTask.CompletedTask, out JobHandle? job,
            out JobFailure? failure);
        await job!.Completion; // True above: the job started.

        await Assert.That(started).IsTrue().Because(failure?.Message ?? string.Empty);
        await Assert.That(job.Read().Request.Instance).IsEqualTo(instance);
    }

    /// <summary>Code tests of the form's bounds and character classes.</summary>
    /// <returns>The instance texts with whether the form accepts them.</returns>
    public static IEnumerable<(string Instance, bool Accepted)> FormBounds() =>
    [
        ("k" + new string('a', 63) + ":1", true),
        ("k" + new string('a', 64) + ":1", false),
        ("counter:" + new string('i', 128), true),
        ("counter:" + new string('i', 129), false),
        ("counter:A.b-c_9", true),
        ("c0unter2:1", true),
        ("1counter:1", false),
        ("Counter:1", false),
        ("coun-ter:1", false),
        ("counter:a/b", false),
        ("counter:é", false),
    ];

    [Test]
    [MethodDataSource(nameof(FormBounds))]
    public async Task TheFormHoldsItsLengthsAndCharacters(string instance, bool accepted)
    {
        await using JobManager jobs = _Manager();

        bool started = jobs.TryStart(_Request(instance), static _ => ValueTask.CompletedTask, out JobHandle? job,
            out JobFailure? failure);
        if (job is not null)
        {
            await job.Completion;
        }

        await Assert.That(started).IsEqualTo(accepted).Because(failure?.Message ?? string.Empty);
    }

    [Test, Property("Card", "TEST-INSTANCE-ENTRIES-FORM")]
    public async Task TheJobsAssemblyStillReferencesOnlyTheRuntimeAndTheLimitsLibrary()
    {
        string[] names = [.. typeof(JobManager).Assembly.GetReferencedAssemblies().Select(static reference => reference
            .Name ?? string.Empty)];

        string[] foreign = [.. names.Where(static name => name != "System" && !name.StartsWith("System.", StringComparison.Ordinal)
            && !name.StartsWith("Microsoft.", StringComparison.Ordinal) && name is not ("netstandard" or "mscorlib" or "NetworkInspector.Limits"))];

        await Assert.That(foreign).IsEmpty();
    }
}
