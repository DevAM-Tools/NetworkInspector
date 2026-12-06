// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace LicenseVariant;

/// <summary>A plugin of kind sample with one asset license.</summary>
[PluginEntry("test.licensevariant", "License Variant Plugin", "Differs between variants only in an asset license.")]
public sealed class LicenseVariantPlugin : ISamplePlugin
{
    /// <inheritdoc/>
    public void Configure(SamplePluginBuilder builder) => ArgumentNullException.ThrowIfNull(builder);
}
