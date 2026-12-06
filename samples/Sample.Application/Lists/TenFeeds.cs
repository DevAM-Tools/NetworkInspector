// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace Sample.Application.Lists;

/// <summary>The ten growing lists of the Ten lists page: ten feeds, each with its own store and writer.</summary>
/// <remarks>Singleton; thread-safe (each feed is). One rate applies to all ten.</remarks>
public sealed class TenFeeds : IDisposable
{
    /// <summary>Creates the ten feeds.</summary>
    /// <param name="composition">The composition (the message sink of the sources).</param>
    public TenFeeds(CoreComposition composition)
    {
        ArgumentNullException.ThrowIfNull(composition);
        Feeds = [.. Enumerable.Range(0, 10).Select(_ => new GrowingFeed(composition))];
    }

    /// <summary>The feeds.</summary>
    public IReadOnlyList<GrowingFeed> Feeds { get; }

    /// <summary>The rate of every feed.</summary>
    public long Rate => Feeds[0].Rate;

    /// <summary>Sets the rate of every feed.</summary>
    /// <param name="rowsPerSecond">0 to 10,000,000.</param>
    public void SetRate(long rowsPerSecond)
    {
        foreach (GrowingFeed feed in Feeds)
        {
            feed.SetRate(rowsPerSecond);
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        foreach (GrowingFeed feed in Feeds)
        {
            feed.Dispose();
        }
    }
}
