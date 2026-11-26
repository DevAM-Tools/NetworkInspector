<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Time

## Timestamp text

RFC 3339 § 5.6 writes a UTC instant as `2023-11-14T22:13:20.000000000Z`. The letters `T` and `Z` may also be lower case (§ 5.6
note). **In code:** `Timestamp.TryParse` reads both cases; `Timestamp.TryFormat` writes upper case with nine fraction digits.

## Nanoseconds and ticks

A .NET `TimeSpan` counts ticks of 100 ns, so a duration in a `TimeSpan` loses the nanoseconds below 100. **In code:**
`Timestamp.SubtractNanos` returns the exact difference; `Timestamp.Subtract` returns the `TimeSpan` and cuts toward zero.
