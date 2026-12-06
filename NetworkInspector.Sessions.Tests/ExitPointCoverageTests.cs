// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

using FieldInfo = System.Reflection.FieldInfo;

namespace NetworkInspector.Sessions.Tests;

/// <summary>Exit-point coverage for session error paths.</summary>
[NotInParallel(nameof(ExitPointCoverageTests))]
internal sealed class ExitPointCoverageTests
{
    [Test]
    [Category("Slow")]
    public async Task TryGetPacket_ReparseWithMismatchedStack_ThrowsRegistryMismatch()
    {
        using Stack stack = TestHarness.CreateStack();
        using TestFrameSource source = TestFrameSource.WithUdpFrames(3);

        using Session session = new(stack);
        session.TryAddFrameSource(source, out _, out _);
        session.TryStart(out _);
        session.WaitForCompletion();

        Stack wrongStack = TestHarness.CreateStack();
        FieldInfo stackField = typeof(Session).GetField(
            "_Holder",
            BindingFlags.Instance | BindingFlags.NonPublic)!;
        object originalStack = stackField.GetValue(session)!;
        try
        {
            stackField.SetValue(session, new RetirableStack(wrongStack, generation: 0, ownedBySession: false, static (_,
                _) => { }));

            InvalidOperationException? caught = null;
            try
            {
                session.TryGetPacket(0, out Packet? _, out _);
            }
            catch (InvalidOperationException exception)
            {
                caught = exception;
            }

            await Assert.That(caught).IsNotNull();
            await Assert.That(caught!.Message).Contains("RegistryMismatch");
        }
        finally
        {
            stackField.SetValue(session, originalStack);
            wrongStack.Dispose();
        }
    }

    [Test]
    [Category("Slow")]
    public async Task RunSourceLoop_PacketIdExhausted_FailsSourceJob()
    {
        using Stack stack = TestHarness.CreateStack();
        using TestFrameSource source = TestFrameSource.WithUdpFrames(1);

        using Session session = new(stack);
        session.TryAddFrameSource(source, out _, out _);

        int maxPacketId = Array.MaxLength - 1;
        FieldInfo nextPacketIdField = typeof(Session).GetField(
            "_NextPacketId",
            BindingFlags.Instance | BindingFlags.NonPublic)!;
        nextPacketIdField.SetValue(session, maxPacketId + 1);

        session.TryStart(out _);

        JobInfo sourceJob = session.GetJobs().First(j => j.UiName == source.UiName);
        WaitHelper.WaitUntil(() => sourceJob.Status == JobStatus.Failed);

        await Assert.That(sourceJob.FailureException).IsNotNull();
        await Assert.That(sourceJob.FailureException).IsTypeOf<SessionException>();
        SessionException sessionEx = (SessionException)sourceJob.FailureException!;
        await Assert.That(sessionEx.Code).IsEqualTo(SessionErrorCode.PacketIdExhausted);
        await Assert.That(sessionEx.Message)
            .Contains(maxPacketId.ToString(CultureInfo.InvariantCulture));
    }

    [Test]
    public async Task RunSourceLoop_WithoutPacketIndex_UsesNonIndexedParse()
    {
        using Stack stack = TestHarness.CreateStack();
        using BlockingTestFrameSource source = new(3);

        using Session session = new(stack);
        session.TryAddFrameSource(source, out _, out _);
        session.TryStart(out _);

        WaitHelper.WaitUntil(() => session.Phase == SessionPhase.Running);

        _SetPacketIndex(session, null);
        source.Release();

        WaitHelper.WaitUntil(() => session.PacketCount >= 3);

        await Assert.That(((ISessionReader)session).PacketIndex).IsNull();
        await Assert.That(session.PacketCount).IsGreaterThanOrEqualTo(3);
    }

    [Test]
    public async Task AllocateListenerId_AtCapacity_ThrowsSessionException()
    {
        using Stack stack = TestHarness.CreateStack();
        using Session session = new(stack);

        FieldInfo stateField = typeof(Session).GetField(
            "_State",
            BindingFlags.Instance | BindingFlags.NonPublic)!;
        SessionState state = (SessionState)stateField.GetValue(session)!;
        FieldInfo nextListenerIdField = typeof(SessionState).GetField(
            "_NextListenerId",
            BindingFlags.Instance | BindingFlags.NonPublic)!;
        nextListenerIdField.SetValue(state, int.MinValue);

        TestSessionListener listener = new();

        try
        {
            session.TryAddListener(listener, out _, out _);
            throw new InvalidOperationException("Expected SessionException was not thrown.");
        }
        catch (SessionException ex)
        {
            await Assert.That(ex.Code).IsEqualTo(SessionErrorCode.ListenerIdExhausted);
        }
    }

    [Test]
    public async Task ThrowMappingRecordFailed_InvalidPacketId_ThrowsInvalidOperationException()
    {
        try
        {
            Session.ThrowMappingRecordFailed(PacketId.Invalid);
            throw new InvalidOperationException("Expected InvalidOperationException was not thrown.");
        }
        catch (InvalidOperationException exception)
        {
            await Assert.That(exception.Message).Contains("invalid");
        }
    }

    private static void _SetPacketIndex(Session session, PacketIndex? index)
    {
        FieldInfo field = typeof(Session).GetField(
            "_PacketIndex",
            BindingFlags.Instance | BindingFlags.NonPublic)!;
        field.SetValue(session, index);
    }
}
