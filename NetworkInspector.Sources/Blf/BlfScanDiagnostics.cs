// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Blf;

/// <summary>Ordered diagnostic retained until its position in the capture is read.</summary>
internal readonly record struct BlfScanDiagnosticsMark(int FrameIndex, FrameReadErrorKind Kind, string Message);
