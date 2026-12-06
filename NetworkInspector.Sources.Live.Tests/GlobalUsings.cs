// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

#region System
global using System;
global using System.Buffers;
global using System.Buffers.Binary;
global using System.Collections.Concurrent;
global using System.Collections.Generic;
global using System.Diagnostics.CodeAnalysis;
global using System.IO;
global using System.Reflection;
global using System.Runtime.InteropServices;
global using System.Text;
global using System.Threading;
global using System.Threading.Tasks;
#endregion

#region Third-party
global using static InvariantStringHelper.InvariantText;
global using TUnit.Assertions;
global using TUnit.Assertions.Extensions;
global using TUnit.Core;
#endregion

#region NetworkInspector
global using NetworkInspector.Core;
global using NetworkInspector.Core.Errors;
global using NetworkInspector.Core.Ids;
global using NetworkInspector.Core.Infos;
global using NetworkInspector.Core.Interfaces;
global using NetworkInspector.Core.Limits;
global using NetworkInspector.Exporters;
global using NetworkInspector.Exporters.Pcapng;
global using NetworkInspector.Limits;
global using NetworkInspector.Protocols;
global using NetworkInspector.Sessions;
global using NetworkInspector.Sessions.Listeners;
global using NetworkInspector.Settings;
global using NetworkInspector.Sources.Cached;
global using NetworkInspector.Sources.Live;
global using NetworkInspector.Sources.Live.Discovery;
global using NetworkInspector.Sources.Live.Native;
global using NetworkInspector.Sources.Live.Tests.Helpers;
global using NetworkInspector.Sources.Pcapng;
global using NetworkInspector.Sources.Pcapng.Format;
global using NetworkInspector.Testing.TestRun;
global using NetworkInspector.Values;
#endregion
