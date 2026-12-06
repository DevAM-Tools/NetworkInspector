// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

using DtdProcessing = System.Xml.DtdProcessing;
using XmlException = System.Xml.XmlException;
using XmlNodeType = System.Xml.XmlNodeType;
using XmlReader = System.Xml.XmlReader;
using XmlReaderSettings = System.Xml.XmlReaderSettings;

namespace NetworkInspector.BaseApp.Components.Shared;

/// <summary>Checks an application's SVG icon and keeps only drawing markup: the one gate between the SVG text an
/// application passes to
/// <see cref="ShellBuilder.AddIcon"/> and the <see cref="IconDrawing"/> that <see cref="IconView"/> places into every
/// page.</summary>
/// <remarks>Security: the markup reaches every page as raw HTML. Threats: script (script element, on* attribute) runs
/// in the shell's
/// origin; a remote href (use, image) leaks that the page was opened and loads foreign content; foreignObject embeds
/// HTML; a fixed
/// colour breaks the themes. Mitigation: parse with XmlReader (DtdProcessing.Prohibit, XmlResolver null), allow list of
/// elements and
/// attributes, colours none or currentColor only, re-serialize only what passed. Rejected: escaping or sanitising by
/// regex (markup
/// variants slip through). Residual risk: none known; the SVG text is the application's code (no size limit).
/// <para>Allowed elements: <c>svg</c> (the root only), <c>g</c>, <c>path</c>, <c>circle</c>, <c>ellipse</c>,
/// <c>line</c>,
/// <c>polyline</c>, <c>polygon</c>, <c>rect</c>, <c>title</c>, in no namespace or the SVG namespace. Allowed
/// attributes:
/// <c>viewBox</c> (the root only), <c>d</c>, <c>cx</c>, <c>cy</c>, <c>r</c>, <c>rx</c>, <c>ry</c>, <c>x</c>, <c>y</c>,
/// <c>x1</c>,
/// <c>y1</c>, <c>x2</c>, <c>y2</c>, <c>points</c>, <c>width</c>, <c>height</c>, <c>transform</c>, <c>opacity</c>,
/// <c>fill</c> and
/// <c>stroke</c> (values <c>none</c> or <c>currentColor</c>), <c>stroke-width</c>, <c>stroke-linecap</c>,
/// <c>stroke-linejoin</c>,
/// <c>fill-rule</c>, <c>clip-rule</c>, and <c>xmlns</c> with the SVG namespace. Comments and the XML declaration are
/// dropped.</para>
/// <para>Stateless; thread-safe. Cost: one parse per icon at build, not on the render path.
/// Sync: NetworkInspector.BaseApp/README.md § Application icons (the allowed SVG and the reasons).</para></remarks>
/// <seealso cref="IconCatalog"/>
/// <seealso cref="IconView"/>
internal static class ApplicationIconCheck
{
    #region Allow list

    /// <summary>The SVG namespace: the only namespace an icon's elements and its <c>xmlns</c> may name.</summary>
    private const string _SvgNamespace = "http://www.w3.org/2000/svg";

    /// <summary>The drawing elements below the root (ordinal: XML names are case-sensitive, and SVG's are
    /// lower-case).</summary>
    private static readonly FrozenSet<string> _Elements =
        new[] { "g", "path", "circle", "ellipse", "line", "polyline", "polygon", "rect", "title" }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>The attributes of any element; <c>viewBox</c> and <c>xmlns</c> are handled apart.</summary>
    private static readonly FrozenSet<string> _Attributes = new[]
    {
        "d", "cx", "cy", "r", "rx", "ry", "x", "y", "x1", "y1", "x2", "y2", "points", "width", "height", "transform", "opacity", "fill",
        "stroke", "stroke-width", "stroke-linecap", "stroke-linejoin", "fill-rule", "clip-rule",
    }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>The elements that embed a document, matched ignoring case so a variant still gets the precise
    /// reason.</summary>
    private static readonly FrozenSet<string> _Documents =
        new[] { "foreignObject", "iframe", "object", "embed" }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>The reasons of a refusal in the order they are checked: a lower rank wins over a higher one wherever it
    /// appears.</summary>
    private enum Rank
    {
        /// <summary>No problem.</summary>
        None,

        /// <summary>A script element.</summary>
        Script,

        /// <summary>An event attribute (<c>on…</c>).</summary>
        Event,

        /// <summary>An <c>href</c> in any namespace.</summary>
        Link,

        /// <summary>An element that embeds a document.</summary>
        Document,

        /// <summary>Any other element, attribute, text, or processing instruction outside the allow list.</summary>
        Other,

        /// <summary>A fill or stroke other than <c>none</c> or <c>currentColor</c>.</summary>
        Colour,
    }

    #endregion

    #region Check

    /// <summary>Checks an application's SVG icon and re-serializes what passed the allow list.</summary>
    /// <param name="name">The icon name, for the sentence (checked by the caller).</param>
    /// <param name="svg">The SVG text: one <c>svg</c> root element.</param>
    /// <param name="drawing">The drawing when the method returns <see langword="true"/>: the root's <c>viewBox</c> (or
    /// <see cref="IconCatalog.DefaultViewBox"/>) and the re-serialized inner markup; the root's other allowed
    /// attributes but
    /// <c>width</c> and <c>height</c> (the shell sizes the icon) move onto a <c>g</c> around it.</param>
    /// <param name="problem">The sentence when the method returns <see langword="false"/>:
    /// <c>The icon {name} {reason}.</c>, with the
    /// reasons checked in this order: not one SVG image, a script element, an event attribute, an external reference,
    /// an embedded
    /// document, another element, attribute, text, or processing instruction, a colour other than none or
    /// currentColor.</param>
    /// <returns><see langword="true"/> when the icon is one plain SVG image.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> or <paramref name="svg"/> is null.</exception>
    internal static bool TryClean(string name, string svg, [NotNullWhen(true)] out IconDrawing? drawing, [NotNullWhen(
        false)] out string? problem)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(svg);
        drawing = null;

        // Security: no DTD (no entity expansion, no external entity) and no resolver (nothing is fetched); a malformed
        // document, a
        // DOCTYPE, or a second root throws and is not one SVG image.
        XmlReaderSettings settings = new()
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            IgnoreComments = true,
            IgnoreWhitespace = true,
        };
        Scan scan = new(svg.Length);
        try
        {
            using StringReader text = new(svg);
            using XmlReader reader = XmlReader.Create(text, settings);
            scan.Run(reader);
        }
        catch (XmlException)
        {
            problem = _Sentence(name, "is not one SVG image");
            return false;
        }

        if (!scan.IsSvg)
        {
            problem = _Sentence(name, "is not one SVG image");
            return false;
        }

        if (scan.Problem is { } found)
        {
            problem = _Sentence(name, found);
            return false;
        }

        problem = null;
        drawing = new IconDrawing(scan.ViewBox ?? IconCatalog.DefaultViewBox, scan.Inner());
        return true;
    }

    /// <summary>The refusal sentence.</summary>
    /// <param name="name">The icon name.</param>
    /// <param name="reason">The reason without the final period.</param>
    /// <returns><c>The icon {name} {reason}.</c></returns>
    private static string _Sentence(string name, string reason) => Invariant($"The icon {name} {reason}.");

    #endregion

    #region Scan

    /// <summary>One walk over the parsed SVG: the best-ranked problem and the re-serialized markup of what
    /// passed.</summary>
    /// <param name="capacity">The length of the SVG text, the first size of the output.</param>
    /// <remarks>Not thread-safe; one per check. Invariant: once a problem is found nothing more is written, and the
    /// output is used
    /// only without a problem, so every written element and attribute passed the allow list.</remarks>
    private sealed class Scan(int capacity)
    {
        /// <summary>The re-serialized inner markup.</summary>
        private readonly StringBuilder _Inner = new(capacity);

        /// <summary>The rank of <see cref="Problem"/>.</summary>
        private Rank _Rank;

        /// <summary>The open elements below the root that were written; <c>title</c> takes text.</summary>
        private readonly Stack<string> _Open = new();

        /// <summary>The root's attributes that go onto a wrapping <c>g</c>, or empty for none.</summary>
        private string _Wrapper = string.Empty;

        /// <summary>Whether the root element is <c>svg</c>.</summary>
        internal bool IsSvg { get; private set; }

        /// <summary>The root's <c>viewBox</c>, or null for none.</summary>
        internal string? ViewBox { get; private set; }

        /// <summary>The reason of the best-ranked problem, or null for none.</summary>
        internal string? Problem { get; private set; }

        /// <summary>The inner markup, wrapped in a <c>g</c> with the root's presentation attributes when it has
        /// any.</summary>
        /// <returns>The markup.</returns>
        internal string Inner() => _Wrapper.Length == 0
            ? _Inner.ToString()
            : string.Concat("<g", _Wrapper, ">", _Inner.ToString(), "</g>");

        /// <summary>Reads the whole document: a later part can hold a problem of a better rank, or break the
        /// XML.</summary>
        /// <param name="reader">The reader on the SVG text.</param>
        /// <exception cref="XmlException">The text is not well-formed XML or holds a DOCTYPE.</exception>
        internal void Run(XmlReader reader)
        {
            while (reader.Read())
            {
                switch (reader.NodeType)
                {
                    case XmlNodeType.Element when !IsSvg:
                        // The root decides "one SVG image": anything but svg in no or the SVG namespace stops the scan.
                        if (!string.Equals(reader.LocalName, "svg", StringComparison.Ordinal) || !_IsSvgNamespace(reader
                            .NamespaceURI))
                        {
                            return;
                        }

                        IsSvg = true;
                        _Root(reader);
                        break;
                    case XmlNodeType.Element:
                        _Element(reader);
                        break;
                    case XmlNodeType.EndElement when _Open.Count == 0:
                        // The root's end: its children were written without it (IconView draws the svg element).
                        break;
                    case XmlNodeType.EndElement:
                        _Write("</", _Open.Pop(), ">");
                        break;
                    case XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.SignificantWhitespace:
                        _Text(reader.Value);
                        break;
                    case XmlNodeType.ProcessingInstruction:
                        _Report(Rank.Other, Invariant($"holds processing instruction {WebMessages.Clip(reader.Name)}, which an icon may not use"));
                        break;
                    default:
                        // The XML declaration and insignificant white space carry nothing to draw.
                        break;
                }
            }
        }

        /// <summary>Checks the root's attributes: <c>viewBox</c> kept apart, <c>width</c> and <c>height</c> dropped,
        /// every other allowed
        /// attribute kept for the wrapping <c>g</c>.</summary>
        /// <param name="reader">The reader on the root element.</param>
        private void _Root(XmlReader reader)
        {
            StringBuilder wrapper = new();
            while (reader.MoveToNextAttribute())
            {
                if (string.Equals(reader.Name, "viewBox", StringComparison.Ordinal))
                {
                    ViewBox = reader.Value;
                }
                else if (_CheckAttribute(reader) && reader.LocalName is not ("width" or "height"))
                {
                    _AppendAttribute(wrapper, reader.LocalName, reader.Value);
                }
            }

            _ = reader.MoveToElement();
            _Wrapper = wrapper.ToString();
        }

        /// <summary>Checks one element below the root and writes it when it and its attributes pass.</summary>
        /// <param name="reader">The reader on the element.</param>
        private void _Element(XmlReader reader)
        {
            // Security: a script runs in the shell's origin; an embedded document brings HTML along. Both get their
            // precise reason
            // in any case, every other element outside the list its own.
            string local = reader.LocalName;
            if (string.Equals(local, "script", StringComparison.OrdinalIgnoreCase))
            {
                _Report(Rank.Script, "holds a script element; an icon may hold drawing elements only");
            }
            else if (_Documents.Contains(local))
            {
                _Report(Rank.Document, Invariant($"embeds a document ({WebMessages.Clip(local)})"));
            }
            else if (!_IsSvgNamespace(reader.NamespaceURI) || !_Elements.Contains(local))
            {
                _Report(Rank.Other, Invariant($"holds element {WebMessages.Clip(reader.Name)}, which an icon may not use"));
            }

            // The attributes are checked on every element, refused or not, so a better-ranked problem among them still
            // wins.
            bool empty = reader.IsEmptyElement;
            StringBuilder attributes = new();
            while (reader.MoveToNextAttribute())
            {
                if (_CheckAttribute(reader))
                {
                    _AppendAttribute(attributes, reader.LocalName, reader.Value);
                }
            }

            _ = reader.MoveToElement();
            // A refused element or attribute set a problem above, so the writes below write nothing (the class
            // invariant).
            _Write("<", local, attributes.ToString());
            _Write(empty ? "/>" : ">", string.Empty, string.Empty);
            if (!empty)
            {
                _Open.Push(local);
            }
        }

        /// <summary>Checks the attribute the reader is on.</summary>
        /// <param name="reader">The reader on an attribute.</param>
        /// <returns><see langword="true"/> when the attribute passed and is written (an <c>xmlns</c> of the SVG
        /// namespace passes and is
        /// not written).</returns>
        private bool _CheckAttribute(XmlReader reader)
        {
            string name = reader.Name;
            string local = reader.LocalName;
            string value = reader.Value;

            // Namespace declarations: only the SVG namespace; the re-serialized markup lives in the page's SVG context
            // and needs none.
            if (string.Equals(reader.Prefix, "xmlns", StringComparison.Ordinal) || string.Equals(name, "xmlns", StringComparison
                .Ordinal))
            {
                if (!string.Equals(value, _SvgNamespace, StringComparison.Ordinal))
                {
                    _Report(Rank.Other, Invariant($"holds attribute {WebMessages.Clip(name)}, which an icon may not use"));
                }

                return false;
            }

            // Security: an event attribute runs script; an href in any namespace (xlink:href too) fetches or points
            // somewhere, so even a
            // local #reference is refused (no use element is allowed anyway).
            if (local.StartsWith("on", StringComparison.OrdinalIgnoreCase))
            {
                _Report(Rank.Event, Invariant($"holds the event attribute {WebMessages.Clip(name)}"));
                return false;
            }

            if (string.Equals(local, "href", StringComparison.OrdinalIgnoreCase))
            {
                _Report(Rank.Link, Invariant($"links an external reference {WebMessages.Clip(value)}"));
                return false;
            }

            if (reader.NamespaceURI.Length != 0 || !_Attributes.Contains(local))
            {
                _Report(Rank.Other, Invariant($"holds attribute {WebMessages.Clip(name)}, which an icon may not use"));
                return false;
            }

            // A fixed colour would ignore the theme: the icon draws in the text colour of its place, like a bundled
            // icon.
            if (local is "fill" or "stroke" && !_IsAllowedColour(value))
            {
                _Report(Rank.Colour, Invariant($"uses the colour {WebMessages.Clip(value)}; icons draw in currentColor"));
                return false;
            }

            return true;
        }

        /// <summary>Takes a text node: the text of a <c>title</c> is written escaped; other text outside white space is
        /// refused.</summary>
        /// <param name="value">The text.</param>
        private void _Text(string value)
        {
            if (_Open.TryPeek(out string? open) && string.Equals(open, "title", StringComparison.Ordinal))
            {
                if (_Rank == Rank.None)
                {
                    _AppendEscaped(_Inner, value);
                }

                return;
            }

            if (!string.IsNullOrWhiteSpace(value))
            {
                _Report(Rank.Other, Invariant($"holds text '{WebMessages.Clip(value.Trim())}', which an icon may not use"));
            }
        }

        /// <summary>Writes three parts while no problem was found.</summary>
        /// <param name="first">The first part.</param>
        /// <param name="second">The second part.</param>
        /// <param name="third">The third part.</param>
        private void _Write(string first, string second, string third)
        {
            if (_Rank == Rank.None)
            {
                _ = _Inner.Append(first).Append(second).Append(third);
            }
        }

        /// <summary>Keeps a problem when it ranks better than the one found so far (the first one of a rank
        /// stays).</summary>
        /// <param name="rank">Its rank.</param>
        /// <param name="reason">Its reason.</param>
        private void _Report(Rank rank, string reason)
        {
            if (_Rank == Rank.None || rank < _Rank)
            {
                _Rank = rank;
                Problem = reason;
            }
        }
    }

    #endregion

    #region Serialization

    /// <summary>Whether an element's namespace is none or the SVG namespace.</summary>
    /// <param name="namespaceUri">The namespace URI.</param>
    /// <returns><see langword="true"/> when allowed.</returns>
    private static bool _IsSvgNamespace(string namespaceUri) =>
        namespaceUri.Length == 0 || string.Equals(namespaceUri, _SvgNamespace, StringComparison.Ordinal);

    /// <summary>Whether a fill or stroke value draws in the text colour or not at all (CSS keywords ignore
    /// case).</summary>
    /// <param name="value">The value.</param>
    /// <returns><see langword="true"/> for <c>none</c> or <c>currentColor</c>.</returns>
    private static bool _IsAllowedColour(string value)
    {
        ReadOnlySpan<char> trimmed = value.AsSpan().Trim();
        return trimmed.Equals("none", StringComparison.OrdinalIgnoreCase) || trimmed.Equals("currentColor", StringComparison
            .OrdinalIgnoreCase);
    }

    /// <summary>Appends <c> name="value"</c> with the value escaped.</summary>
    /// <param name="output">The output.</param>
    /// <param name="name">An allow-listed attribute name.</param>
    /// <param name="value">The parsed (unescaped) value.</param>
    private static void _AppendAttribute(StringBuilder output, string name, string value)
    {
        _ = output.Append(' ').Append(name).Append("=\"");
        _AppendEscaped(output, value);
        _ = output.Append('"');
    }

    /// <summary>Appends a parsed text or attribute value escaped for HTML and XML: <c>&amp;</c>, <c>&lt;</c>,
    /// <c>&gt;</c>,
    /// <c>"</c>, and <c>'</c> become references.</summary>
    /// <param name="output">The output.</param>
    /// <param name="value">The value.</param>
    /// <remarks>Security: the reader expanded every reference, so a value can hold a quote or an angle bracket again;
    /// escaping on
    /// the way out keeps it a value. Rejected: writing the original text (its references would need a second parser to
    /// trust).</remarks>
    private static void _AppendEscaped(StringBuilder output, string value)
    {
        foreach (char c in value)
        {
            _ = c switch
            {
                '&' => output.Append("&amp;"),
                '<' => output.Append("&lt;"),
                '>' => output.Append("&gt;"),
                '"' => output.Append("&quot;"),
                '\'' => output.Append("&#39;"),
                _ => output.Append(c),
            };
        }
    }

    #endregion
}
