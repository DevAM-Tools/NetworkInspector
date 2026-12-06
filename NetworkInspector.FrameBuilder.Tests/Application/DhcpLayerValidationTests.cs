// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder.Tests;

/// <summary>
/// Boundary and validation tests for <see cref="DhcpV4Layer"/> and
/// <see cref="DhcpV6Layer"/> constructors.
/// </summary>
internal sealed class DhcpLayerValidationTests
{
    #region DhcpV4Layer — null options

    /// <summary>A <c>null</c> option list passed to the DHCPv4 constructor throws
    /// <see cref="ArgumentNullException"/>.</summary>
    [Test]
    public async Task DhcpV4LayerNullOptionsThrows() =>
        await Assert.That(() => new DhcpV4Layer(1, 0x12345678, null!)).Throws<ArgumentNullException>();

    #endregion

    #region DhcpV4Layer — option data length

    /// <summary>A DHCPv4 option with 256 data bytes (one above the 8-bit length field) throws
    /// <see cref="ArgumentOutOfRangeException"/>.</summary>
    [Test]
    public async Task DhcpV4LayerOptionDataExceeds255Throws()
    {
        DhcpV4Option oversized = new(53, new byte[256]);
        await Assert.That(() => new DhcpV4Layer(1, 0, [oversized])).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>A DHCPv4 option with exactly 255 data bytes (the 8-bit length maximum) constructs a layer with a
    /// header.</summary>
    [Test]
    public async Task DhcpV4LayerOptionDataMax255Succeeds()
    {
        DhcpV4Option opt = new(43, new byte[255]);
        DhcpV4Layer layer = new(1, 0, [opt]);
        await Assert.That(layer.HeaderSize).IsGreaterThan(0);
    }

    #endregion

    #region DhcpV6Layer — null options

    /// <summary>A <c>null</c> option list passed to the DHCPv6 constructor throws
    /// <see cref="ArgumentNullException"/>.</summary>
    [Test]
    public async Task DhcpV6LayerNullOptionsThrows() =>
        await Assert.That(() => new DhcpV6Layer(1, 0, null!)).Throws<ArgumentNullException>();

    #endregion

    #region DhcpV6Layer — option data length

    /// <summary>A DHCPv6 option with 65,536 data bytes (one above the 16-bit length field) throws
    /// <see cref="ArgumentOutOfRangeException"/>.</summary>
    [Test]
    public async Task DhcpV6LayerOptionDataExceeds65535Throws()
    {
        DhcpV6Option oversized = new(1, new byte[65536]);
        await Assert.That(() => new DhcpV6Layer(1, 0, [oversized])).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>A DHCPv6 option with exactly 65,535 data bytes (the 16-bit length maximum) constructs a layer with a
    /// header.</summary>
    [Test]
    public async Task DhcpV6LayerOptionDataMax65535Succeeds()
    {
        DhcpV6Option opt = new(1, new byte[65535]);
        DhcpV6Layer layer = new(1, 0, [opt]);
        await Assert.That(layer.HeaderSize).IsGreaterThan(0);
    }

    #endregion

    #region DhcpV4Layer — Pad and End

    /// <summary>Returns the option area (bytes 240 and later) of a DHCPv4 message as hex.</summary>
    /// <param name="options">Options to encode.</param>
    /// <returns>The encoded options and the End octet.</returns>
    private static string _V4Options(params DhcpV4Option[] options)
    {
        DhcpV4Layer layer = new(1, 0x12345678, options);
        byte[] message = new byte[layer.HeaderSize];
        layer.WriteHeader(message);
        return Convert.ToHexString(message.AsSpan(240));
    }

    /// <summary>Pad (0) and End (255) are single octets (RFC 2132 §3.1, §3.2); an explicit End is not
    /// repeated.</summary>
    [Test]
    [Arguments(new byte[] { 0 }, "00FF")]
    [Arguments(new byte[] { 0, 53, 0 }, "0035010100FF")]
    [Arguments(new byte[] { 53, 255 }, "350101FF")]
    [Arguments(new byte[] { 53, 255, 0 }, "350101FF00")]
    [Arguments(new byte[0], "FF")]
    public async Task DhcpV4PadAndEndAreSingleOctets(byte[] codes, string expectedHex)
    {
        DhcpV4Option[] options = [.. codes.Select(static code => code is 0 or 255
            ? new DhcpV4Option(code, ReadOnlyMemory<byte>.Empty)
            : new DhcpV4Option(code, new byte[] { 1 }))];

        string optionsHex = _V4Options(options);

        await Assert.That(optionsHex).IsEqualTo(expectedHex);
    }

    /// <summary>Pad or End with data is rejected with the option list named.</summary>
    [Test]
    [Arguments((byte)0)]
    [Arguments((byte)255)]
    public async Task DhcpV4PadOrEndWithDataIsRejected(byte code)
    {
        DhcpV4Option option = new(code, new byte[] { 1 });

        ArgumentException? error = await Assert.That(() => new DhcpV4Layer(1, 0, [option])).Throws<ArgumentException>();

        await Assert.That(error?.ParamName).IsEqualTo("options");
        await Assert.That(error?.Message).Contains(Invariant($"DHCPv4 single-octet option {code} cannot carry data."));
    }

    #endregion

    #region Length overflow

    /// <summary>A read-only list that returns the same item <paramref name="count"/> times without storing
    /// them.</summary>
    /// <typeparam name="T">Item type.</typeparam>
    /// <param name="item">The item at every index.</param>
    /// <param name="count">The list length.</param>
    /// <remarks>Lets an overflow test reach a sum above <see cref="int.MaxValue"/> without gigabytes of
    /// options.</remarks>
    private sealed class RepeatedList<T>(T item, int count) : IList<T>
    {
        /// <inheritdoc />
        public T this[int index]
        {
            get => item;
            set => throw new NotSupportedException();
        }

        /// <inheritdoc />
        public int Count => count;

        /// <inheritdoc />
        public bool IsReadOnly => true;

        /// <inheritdoc />
        public void Add(T value) => throw new NotSupportedException();

        /// <inheritdoc />
        public void Clear() => throw new NotSupportedException();

        /// <inheritdoc />
        public bool Contains(T value) => throw new NotSupportedException();

        /// <inheritdoc />
        public void CopyTo(T[] array, int arrayIndex) => throw new NotSupportedException();

        /// <inheritdoc />
        public IEnumerator<T> GetEnumerator() => throw new NotSupportedException();

        /// <inheritdoc />
        public int IndexOf(T value) => throw new NotSupportedException();

        /// <inheritdoc />
        public void Insert(int index, T value) => throw new NotSupportedException();

        /// <inheritdoc />
        public bool Remove(T value) => throw new NotSupportedException();

        /// <inheritdoc />
        public void RemoveAt(int index) => throw new NotSupportedException();

        /// <inheritdoc />
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() =>
            throw new NotSupportedException();
    }

    /// <summary>A DHCPv6 option list whose encoded length exceeds <see cref="int.MaxValue"/> throws instead of
    /// wrapping.</summary>
    [Test]
    public async Task DhcpV6OptionLengthSumOverflowThrows()
    {
        // 32,768 options of 4 + 65,535 bytes need 2,147,614,720 bytes: one option more than an int holds.
        RepeatedList<DhcpV6Option> options = new(new DhcpV6Option(1, new byte[65535]), 32_768);

        await Assert.That(() => new DhcpV6Layer(1, 0, options)).Throws<OverflowException>();
    }

    #endregion

    #region Writer twins

    /// <summary>The DHCPv4 writer emits the constructor bytes, also into a writer whose buffer holds old
    /// bytes.</summary>
    [Test]
    public async Task DhcpV4WriteMessageMatchesTheLayerBytesInADirtyBuffer()
    {
        DhcpV4Option[] options = [new(53, new byte[] { 1 }), new(0, ReadOnlyMemory<byte>.Empty)];
        DhcpV4Layer layer = new(2, 7, options, 0x8000, IPv4Address.FromBytes([10, 0, 0, 1]));
        byte[] expected = new byte[layer.HeaderSize];
        layer.WriteHeader(expected);
        ArrayBufferWriter<byte> writer = new(512);
        writer.GetSpan(512).Fill(0xAA);
        writer.Advance(512);
        writer.ResetWrittenCount();

        DhcpV4Layer.WriteMessage(writer, 2, 7, options, 0x8000, IPv4Address.FromBytes([10, 0, 0, 1]));

        await Assert.That(Convert.ToHexString(writer.WrittenSpan)).IsEqualTo(Convert.ToHexString(expected));
    }

    /// <summary>The DHCPv6 writer emits the constructor bytes.</summary>
    [Test]
    public async Task DhcpV6WriteMessageMatchesTheLayerBytes()
    {
        DhcpV6Option[] options = [new(1, new byte[] { 0xAB, 0xCD }), new(8, ReadOnlyMemory<byte>.Empty)];
        DhcpV6Layer layer = new(1, 0x00ABCDEF, options);
        byte[] expected = new byte[layer.HeaderSize];
        layer.WriteHeader(expected);
        ArrayBufferWriter<byte> writer = new();

        DhcpV6Layer.WriteMessage(writer, 1, 0x00ABCDEF, options);

        await Assert.That(Convert.ToHexString(writer.WrittenSpan)).IsEqualTo(Convert.ToHexString(expected));
    }

    /// <summary>A rejected writer call names the bad argument and leaves the writer unchanged.</summary>
    [Test]
    public async Task DhcpWritersRejectBadInputWithoutWriting()
    {
        ArrayBufferWriter<byte> writer = new();
        DhcpV4Option[] padWithData = [new(0, new byte[] { 1 })];

        await Assert.That(() => DhcpV4Layer.WriteMessage(writer, 1, 0, padWithData)).Throws<ArgumentException>();
        await Assert.That(() => DhcpV4Layer.WriteMessage(writer, 1, 0, null!)).Throws<ArgumentNullException>();
        await Assert.That(() => DhcpV6Layer.WriteMessage(writer, 1, 0x01000000, []))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => DhcpV6Layer.WriteMessage(writer, 1, 0, null!)).Throws<ArgumentNullException>();
        await Assert.That(writer.WrittenCount).IsEqualTo(0);
    }

    #endregion
}
