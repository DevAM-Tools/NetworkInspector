// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

#region System
global using System;
global using System.Buffers;
global using System.Buffers.Binary;
global using System.Collections.Generic;
global using System.Collections.Immutable;
global using System.Globalization;
global using System.IO;
global using System.Linq;
global using System.Reflection;
global using System.Runtime.CompilerServices;
global using System.Threading;
global using System.Threading.Tasks;
#endregion

#region Microsoft.CodeAnalysis
global using Microsoft.CodeAnalysis;
global using Microsoft.CodeAnalysis.CSharp;
global using Microsoft.CodeAnalysis.Emit;
#endregion

#region Third-party
global using static InvariantStringHelper.InvariantText;
#endregion

#region Test Framework
global using TUnit.Assertions;
global using TUnit.Assertions.Extensions;
global using TUnit.Core;
#endregion

#region NetworkInspector.FrameBuilder
global using NetworkInspector.FrameBuilder;
global using NetworkInspector.FrameBuilder.Constants;
global using NetworkInspector.FrameBuilder.Core;
global using NetworkInspector.FrameBuilder.Headers;
global using FB = NetworkInspector.FrameBuilder;
#endregion

#region NetworkInspector.Testing.Tshark
global using NetworkInspector.Testing.Tshark;
#endregion

#region NetworkInspector.Values
global using NetworkInspector.Values;
#endregion
