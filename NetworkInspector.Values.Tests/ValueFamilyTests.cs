// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Values.Tests;

/// <summary>
/// The obligations every value type shares: width, value semantics, immutability, the zero value, the integer form, and
/// the binary form in network order.
/// </summary>
internal sealed class ValueFamilyTests
{
    #region Delegates

    /// <summary>The non-throwing byte reader of one value type, such as
    /// <see cref="MacAddress.TryFromBytes"/>.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="bytes">The bytes to read in network order.</param>
    /// <param name="value">The value read, or the default on failure.</param>
    /// <returns><see langword="true"/> when enough bytes were given.</returns>
    private delegate bool TryRead<T>(ReadOnlySpan<byte> bytes, out T value);

    /// <summary>The throwing byte reader of one value type, such as <see cref="MacAddress.FromBytes"/>.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="bytes">The bytes to read in network order.</param>
    /// <returns>The value read.</returns>
    private delegate T Read<T>(ReadOnlySpan<byte> bytes);

    /// <summary>The non-throwing byte writer of one value, such as <see cref="MacAddress.TryWrite"/>.</summary>
    /// <param name="destination">The caller buffer.</param>
    /// <param name="bytesWritten">The count of bytes written; 0 on failure.</param>
    /// <returns><see langword="true"/> when the buffer was large enough.</returns>
    private delegate bool TryWriteBytes(Span<byte> destination, out int bytesWritten);

    #endregion

    #region Width

    [Test, Property("Card", "TEST-VALUES-TYPES")]
    public async Task EachTypeKeepsTheWidestIntegerItHolds()
    {
        await Assert.That(new MacAddress(0xFFFF_FFFF_FFFFUL).RawValue).IsEqualTo(0xFFFF_FFFF_FFFFUL);
        await Assert.That(new Eui64(ulong.MaxValue).RawValue).IsEqualTo(ulong.MaxValue);
        await Assert.That(new IPv4Address(uint.MaxValue).RawValue).IsEqualTo(uint.MaxValue);
        await Assert.That(new IPv6Address(UInt128.MaxValue).RawValue).IsEqualTo(UInt128.MaxValue);
        await Assert.That(new Uuid(UInt128.MaxValue).RawValue).IsEqualTo(UInt128.MaxValue);
        await Assert.That(new Timestamp(long.MinValue).AsNanos).IsEqualTo(long.MinValue);
        await Assert.That(new Timestamp(long.MaxValue).AsNanos).IsEqualTo(long.MaxValue);
    }

    #endregion

    #region Value semantics

    [Test, Property("Card", "TEST-VALUES-VALUE-SEMANTICS")]
    public async Task EachTypeComparesHashesAndOrdersByItsValue()
    {
        await _AssertOrderedByValue(new MacAddress(1UL), new MacAddress(1UL), new MacAddress(2UL));
        await _AssertOrderedByValue(new Eui64(1UL), new Eui64(1UL), new Eui64(2UL));
        await _AssertOrderedByValue(new IPv4Address(1u), new IPv4Address(1u), new IPv4Address(2u));
        await _AssertOrderedByValue(new IPv6Address(0UL, 1UL), new IPv6Address(0UL, 1UL), new IPv6Address(0UL, 2UL));
        await _AssertOrderedByValue(new Uuid(0UL, 1UL), new Uuid(0UL, 1UL), new Uuid(0UL, 2UL));
        await _AssertOrderedByValue(new Timestamp(1L), new Timestamp(1L), new Timestamp(2L));

        await Assert.That(new MacAddress(1UL) < new MacAddress(2UL)).IsTrue();
        await Assert.That(new Eui64(1UL) < new Eui64(2UL)).IsTrue();
        await Assert.That(new IPv4Address(1u) < new IPv4Address(2u)).IsTrue();
        await Assert.That(new IPv6Address(0UL, 1UL) < new IPv6Address(0UL, 2UL)).IsTrue();
        await Assert.That(new Uuid(0UL, 1UL) < new Uuid(0UL, 2UL)).IsTrue();
        await Assert.That(new Timestamp(1L) < new Timestamp(2L)).IsTrue();
    }

    [Test, Property("Card", "TEST-VALUES-VALUE-SEMANTICS")]
    public async Task ComparingTwoUnrelatedValueTypesRaisesAnArgumentError()
    {
        IComparable mac = new MacAddress(1UL);

        await Assert.That(() => mac.CompareTo(new IPv4Address(1u))).Throws<ArgumentException>();
    }

    /// <summary>Asserts equality, hash, set membership, and order of three values of one type.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="one">The value of integer 1.</param>
    /// <param name="oneAgain">A second value of integer 1, created apart from <paramref name="one"/>.</param>
    /// <param name="two">The value of integer 2.</param>
    /// <returns>A task that completes when every assertion has run.</returns>
    private static async Task _AssertOrderedByValue<T>(T one, T oneAgain, T two)
        where T : struct, IComparable<T>
    {
        System.Collections.Generic.HashSet<T> set = [one, oneAgain];

        await Assert.That(one.Equals(oneAgain)).IsTrue();
        await Assert.That(one.GetHashCode()).IsEqualTo(oneAgain.GetHashCode());
        await Assert.That(set.Count).IsEqualTo(1);
        await Assert.That(one.CompareTo(two)).IsLessThan(0);
        await Assert.That(two.CompareTo(one)).IsGreaterThan(0);
        await Assert.That(one.CompareTo(oneAgain)).IsEqualTo(0);
    }

    #endregion

    #region Immutability

    /// <summary>The six value types, one row each.</summary>
    /// <returns>A factory per type.</returns>
    public static System.Collections.Generic.IEnumerable<Func<Type>> ValueTypes()
    {
        yield return static () => typeof(MacAddress);
        yield return static () => typeof(Eui64);
        yield return static () => typeof(IPv4Address);
        yield return static () => typeof(IPv6Address);
        yield return static () => typeof(Uuid);
        yield return static () => typeof(Timestamp);
    }

    [Test, Property("Card", "TEST-VALUES-IMMUTABLE")]
    [MethodDataSource(nameof(ValueTypes))]
    public async Task EachTypeIsAReadOnlyValueTypeWithReadOnlyFields(Type type)
    {
        bool readOnlyType = false;
        foreach (System.Reflection.CustomAttributeData attribute in type.CustomAttributes)
        {
            readOnlyType |= attribute.AttributeType.FullName == "System.Runtime.CompilerServices.IsReadOnlyAttribute";
        }

        System.Collections.Generic.List<string> writable = [];
        System.Reflection.FieldInfo[] fields = type.GetFields(
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection
                .BindingFlags.NonPublic);
        foreach (System.Reflection.FieldInfo field in fields)
        {
            if (!field.IsInitOnly)
            {
                writable.Add(field.Name);
            }
        }

        await Assert.That(type.IsValueType).IsTrue();
        await Assert.That(readOnlyType).IsTrue();
        await Assert.That(fields.Length).IsGreaterThan(0);
        await Assert.That(writable).IsEmpty();
    }

    #endregion

    #region Zero value

    [Test, Property("Card", "TEST-VALUES-DEFAULT-ZERO")]
    public async Task EachDefaultIsZeroAndTheValueOfOneIsNot()
    {
        await Assert.That(default(MacAddress).IsZero).IsTrue();
        await Assert.That(new MacAddress(1UL).IsZero).IsFalse();
        await Assert.That(default(Eui64).IsZero).IsTrue();
        await Assert.That(new Eui64(1UL).IsZero).IsFalse();
        await Assert.That(default(IPv4Address).IsZero).IsTrue();
        await Assert.That(new IPv4Address(1u).IsZero).IsFalse();
        await Assert.That(default(IPv6Address).IsZero).IsTrue();
        await Assert.That(new IPv6Address(UInt128.One).IsZero).IsFalse();
        await Assert.That(default(Uuid).IsZero).IsTrue();
        await Assert.That(new Uuid(UInt128.One).IsZero).IsFalse();
        await Assert.That(default(Timestamp).IsZero).IsTrue();
        await Assert.That(new Timestamp(1L).IsZero).IsFalse();
        await Assert.That(default(Timestamp).Format()).IsEqualTo("1970-01-01T00:00:00.000000000Z");
    }

    #endregion

    #region Integer form

    [Test, Property("Card", "TEST-VALUES-INTEGER-FORM")]
    public async Task TheMostSignificantByteOfTheIntegerComesFirst()
    {
        UInt128 ipv6Value = new(0x20010DB8_00000000UL, 1UL);
        UInt128 uuidValue = new(0x01020304_05060708UL, 0x090A0B0C_0D0E0F10UL);

        IPv4Address ipv4 = new(0x0A000001u);
        IPv6Address ipv6 = new(ipv6Value);
        MacAddress mac = new(0x001A2B3C4D5EUL);
        Uuid uuid = new(uuidValue);
        byte[] macBytes = mac.ToBytesArray();
        byte[] uuidBytes = uuid.ToBytesArray();

        await Assert.That(ipv4.Format()).IsEqualTo("10.0.0.1");
        await Assert.That(ipv4.RawValue).IsEqualTo(0x0A000001u);
        await Assert.That(ipv6.Format()).IsEqualTo("2001:DB8::1");
        await Assert.That(ipv6.RawValue).IsEqualTo(ipv6Value);
        await Assert.That(macBytes[0]).IsEqualTo((byte)0x00);
        await Assert.That(macBytes[5]).IsEqualTo((byte)0x5E);
        await Assert.That(mac.RawValue).IsEqualTo(0x001A2B3C4D5EUL);
        await Assert.That(uuidBytes[0]).IsEqualTo((byte)0x01);
        await Assert.That(uuidBytes[15]).IsEqualTo((byte)0x10);
        await Assert.That(uuid.RawValue).IsEqualTo(uuidValue);
    }

    #endregion

    #region Binary form

    [Test, Property("Card", "TEST-VALUES-FROM-BYTES")]
    public async Task EachTypeReadsItsFirstBytesAndRefusesFewer()
    {
        await _AssertReadsFirstBytes<MacAddress>(6, MacAddress.TryFromBytes, MacAddress.FromBytes, new MacAddress(
            0x010203040506UL));
        await _AssertReadsFirstBytes<Eui64>(8, Eui64.TryFromBytes, Eui64.FromBytes, new Eui64(0x0102030405060708UL));
        await _AssertReadsFirstBytes<IPv4Address>(4, IPv4Address.TryFromBytes, IPv4Address.FromBytes, new IPv4Address(
            0x01020304u));
        await _AssertReadsFirstBytes<IPv6Address>(
            16, IPv6Address.TryFromBytes, IPv6Address.FromBytes, new IPv6Address(0x0102030405060708UL,
                0x090A0B0C0D0E0F10UL));
        await _AssertReadsFirstBytes<Uuid>(16, Uuid.TryFromBytes, Uuid.FromBytes, new Uuid(0x0102030405060708UL,
            0x090A0B0C0D0E0F10UL));
        await _AssertReadsFirstBytes<Timestamp>(8, Timestamp.TryFromBytes, Timestamp.FromBytes, new Timestamp(
            0x0102030405060708L));
    }

    [Test, Property("Card", "TEST-VALUES-TO-BYTES")]
    public async Task ATimestampOfMinusOneNanosecondWritesEightFfBytesAndReadsBack()
    {
        byte[] buffer = new byte[8];

        bool ok = new Timestamp(-1L).TryWrite(buffer, out int written);
        bool readOk = Timestamp.TryFromBytes(buffer, out Timestamp back);

        await Assert.That(ok).IsTrue();
        await Assert.That(written).IsEqualTo(8);
        await Assert.That(buffer).IsEquivalentTo(new byte[] { 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF });
        await Assert.That(readOk).IsTrue();
        await Assert.That(back.AsNanos).IsEqualTo(-1L);
    }

    [Test, Property("Card", "TEST-VALUES-TO-BYTES")]
    public async Task ABufferOneByteShortStaysUnchangedAndReportsZero()
    {
        MacAddress mac = new(0x001A2B3C4D5EUL);
        Eui64 eui = new(0x0011223344556677UL);
        IPv4Address ipv4 = new(0x0A000001u);
        IPv6Address ipv6 = new(UInt128.MaxValue);
        Uuid uuid = new(UInt128.MaxValue);
        Timestamp time = new(-1L);

        await _AssertShortBufferUnchanged(6, mac.TryWrite);
        await _AssertShortBufferUnchanged(8, eui.TryWrite);
        await _AssertShortBufferUnchanged(4, ipv4.TryWrite);
        await _AssertShortBufferUnchanged(16, ipv6.TryWrite);
        await _AssertShortBufferUnchanged(16, uuid.TryWrite);
        await _AssertShortBufferUnchanged(8, time.TryWrite);
    }

    [Test, Property("Card", "TEST-VALUES-TO-BYTES")]
    public async Task TheReturnedArrayEqualsTheBytesWrittenIntoABuffer()
    {
        MacAddress mac = new(0x001A2B3C4D5EUL);
        Eui64 eui = new(0x0011223344556677UL);
        IPv4Address ipv4 = new(0xC0A8010Au);
        IPv6Address ipv6 = new(0x20010DB800000000UL, 1UL);
        Uuid uuid = new(0x0102030405060708UL, 0x090A0B0C0D0E0F10UL);

        // SequenceEqual, not IsEquivalentTo: the byte order is the point, and an equivalence check may ignore it.
        await Assert.That(mac.ToBytesArray().AsSpan().SequenceEqual(_Written(6, mac.TryWrite))).IsTrue();
        await Assert.That(eui.ToBytesArray().AsSpan().SequenceEqual(_Written(8, eui.TryWrite))).IsTrue();
        await Assert.That(ipv4.ToBytesArray().AsSpan().SequenceEqual(_Written(4, ipv4.TryWrite))).IsTrue();
        await Assert.That(ipv6.ToBytesArray().AsSpan().SequenceEqual(_Written(16, ipv6.TryWrite))).IsTrue();
        await Assert.That(uuid.ToBytesArray().AsSpan().SequenceEqual(_Written(16, uuid.TryWrite))).IsTrue();
    }

    /// <summary>
    /// Asserts that a reader takes the first <paramref name="count"/> of <paramref name="count"/> + 1 bytes (1, 2, 3,
    /// …) and
    /// refuses <paramref name="count"/> − 1 bytes in both variants.
    /// </summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="count">The byte count of the type.</param>
    /// <param name="tryRead">The non-throwing reader.</param>
    /// <param name="read">The throwing reader.</param>
    /// <param name="expected">The value of the bytes 1 to <paramref name="count"/>.</param>
    /// <returns>A task that completes when every assertion has run.</returns>
    private static async Task _AssertReadsFirstBytes<T>(int count, TryRead<T> tryRead, Read<T> read, T expected)
        where T : struct
    {
        byte[] bytes = new byte[count + 1];
        for (int i = 0; i < bytes.Length; i++)
        {
            bytes[i] = (byte)(i + 1);
        }

        bool longerOk = tryRead(bytes, out T fromLonger);
        bool shorterOk = tryRead(bytes.AsSpan(0, count - 1), out T fromShorter);

        await Assert.That(longerOk).IsTrue();
        await Assert.That(fromLonger).IsEqualTo(expected);
        await Assert.That(shorterOk).IsFalse();
        await Assert.That(fromShorter).IsEqualTo(default(T));
        await Assert.That(() =>
        {
            _ = read(bytes.AsSpan(0, count - 1));
            return Task.CompletedTask;
        }).Throws<ArgumentException>();
    }

    /// <summary>Asserts that a writer refuses a buffer one byte short, writes 0 bytes, and leaves the buffer
    /// unchanged.</summary>
    /// <param name="count">The byte count of the type.</param>
    /// <param name="tryWrite">The writer of one value.</param>
    /// <returns>A task that completes when every assertion has run.</returns>
    private static async Task _AssertShortBufferUnchanged(int count, TryWriteBytes tryWrite)
    {
        byte[] buffer = new byte[count - 1];
        Array.Fill(buffer, (byte)0xA5);
        byte[] untouched = (byte[])buffer.Clone();

        bool ok = tryWrite(buffer, out int written);

        await Assert.That(ok).IsFalse();
        await Assert.That(written).IsEqualTo(0);
        await Assert.That(buffer).IsEquivalentTo(untouched);
    }

    /// <summary>Writes one value into a buffer of exactly <paramref name="count"/> bytes.</summary>
    /// <param name="count">The byte count of the type.</param>
    /// <param name="tryWrite">The writer of one value.</param>
    /// <returns>The buffer; all zero when the write failed, which the comparison then reports.</returns>
    private static byte[] _Written(int count, TryWriteBytes tryWrite)
    {
        byte[] buffer = new byte[count];
        return tryWrite(buffer, out int written) && written == count
            ? buffer
            : new byte[count];
    }

    #endregion
}
