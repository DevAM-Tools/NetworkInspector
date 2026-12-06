// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Shared;

/// <summary>A bordered panel; on pages cards wrap (width from the page policy); the section is labelled by its
/// heading.</summary>
public partial class Card
{
    /// <summary>The next heading number of this process; ids only need to be unique per document.</summary>
    private static long _NextId;

    /// <summary>The heading id of this card.</summary>
    private readonly string _HeadingId = Invariant($"ni-card-{Interlocked.Increment(ref _NextId)}");

    /// <summary>The title, rendered as an h2 when set.</summary>
    [Parameter]
    public string? Title { get; set; }

    /// <summary>The content.</summary>
    [Parameter]
    public RenderFragment? ChildContent { get; set; }

    /// <summary>More attributes for the section (for example <c>data-test</c>).</summary>
    [Parameter(CaptureUnmatchedValues = true)]
    public IReadOnlyDictionary<string, object>? Extra { get; set; }
}
