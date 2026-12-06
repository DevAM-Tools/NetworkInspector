// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Core.Tests;

/// <summary>Exit-point coverage for internal <see cref="FieldBody"/>.</summary>
internal sealed class FieldBodyTests
{
    [Test]
    public async Task FieldBody_InitialValueAndLinks_Roundtrip()
    {
        FieldId fieldId = new(7);
        FieldBody body = new(fieldId, FieldValue.NewU64(42));

        body.PrevIndex = 3;
        body.ChildCount = 2;

        await Assert.That(body.FieldId).IsEqualTo(fieldId);
        await Assert.That(body.Value.Data.TryGetAsU64(out ulong value)).IsTrue();
        await Assert.That(value).IsEqualTo(42UL);
        await Assert.That(body.PrevIndex).IsEqualTo((ushort)3);
        await Assert.That(body.ChildCount).IsEqualTo((ushort)2);
    }

    [Test]
    public async Task FieldBodyCustomTextIsEvaluatedOnlyWhenTheStringIsReadAndOnlyOnce()
    {
        int calls = 0;
        FieldBody body = default;
        body.InitializeChild(new FieldId(3), FieldValue.None, LazyString.Lazy(() =>
        {
            calls++;
            return "built";
        }), 0);

        // Looking at the text (absence, laziness) must not build it.
        bool isNull = body.CustomText.IsNull;
        bool lazyBefore = body.CustomText.IsLazy;
        int callsBeforeRead = calls;

        string first = body.CustomText.AsString;
        string second = body.CustomText.AsString;

        await Assert.That(isNull).IsFalse();
        await Assert.That(lazyBefore).IsTrue();
        await Assert.That(callsBeforeRead).IsEqualTo(0);
        await Assert.That(calls).IsEqualTo(1);
        await Assert.That(ReferenceEquals(first, second)).IsTrue();
        await Assert.That(body.CustomText.IsEvaluated).IsTrue();
    }

    [Test]
    public async Task FieldBody_IncrementChildCount_SaturatesAtLimit()
    {
        FieldBody body = new(new FieldId(3))
        {
            ChildCount = ushort.MaxValue,
        };

        body.IncrementChildCount();

        await Assert.That(body.ChildCount).IsEqualTo(ushort.MaxValue);
    }

    [Test]
    public async Task FieldBody_LazyIndex_GetSet_Roundtrip()
    {
        FieldBody body = new(new FieldId(4))
        {
            LazyIndex = 7,
        };

        await Assert.That(body.LazyIndex).IsEqualTo((ushort)7);
    }
}
