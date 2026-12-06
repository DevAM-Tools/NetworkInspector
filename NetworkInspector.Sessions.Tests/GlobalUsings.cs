// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

#region Formatting
global using static InvariantStringHelper.InvariantText;
#endregion

#region System
global using System;
global using System.Buffers.Binary;
global using System.Collections.Generic;
global using System.Diagnostics;
global using System.IO;
global using System.Globalization;
global using System.Linq;
global using System.Reflection;
global using System.Diagnostics.CodeAnalysis;
global using System.Runtime.CompilerServices;
global using System.Threading;
global using System.Threading.Tasks;
#endregion

#region NetworkInspector.Core
global using NetworkInspector.Core;
global using NetworkInspector.Core.Ids;
global using NetworkInspector.Core.Index;
global using NetworkInspector.Core.Infos;
global using NetworkInspector.Core.Interfaces;
global using NetworkInspector.Core.Fields;
global using NetworkInspector.Core.Protocols;
global using NetworkInspector.Limits;
global using NetworkInspector.Settings;
global using NetworkInspector.Core.ValueCaches;
global using NetworkInspector.Values;
#endregion

#region NetworkInspector.Filter
global using NetworkInspector.Filter;
global using NetworkInspector.Filter.Errors;
// The namespace NetworkInspector.Filter shadows its own Filter type inside NetworkInspector.*.
global using PacketFilter = NetworkInspector.Filter.Filter;
#endregion

#region NetworkInspector.Sources
global using NetworkInspector.Sources.Cached;
global using NetworkInspector.Sources.Pcapng;
#endregion

#region NetworkInspector.Sessions
global using NetworkInspector.Sessions;
global using NetworkInspector.Sessions.Ids;
global using NetworkInspector.Sessions.Jobs;
global using NetworkInspector.Sessions.Listeners;
global using NetworkInspector.Sessions.Sources;
global using NetworkInspector.Sessions.ValueCaches;
#endregion

#region NetworkInspector.Protocols
global using NetworkInspector.Protocols;
#endregion

#region Test Framework
global using NetworkInspector.Sessions.Tests.Helpers;
global using TUnit.Assertions;
global using TUnit.Assertions.Extensions;
global using TUnit.Core;
#endregion

#region NetworkInspector.Exporters
global using DuckDB.NET.Data;
global using NetworkInspector.Exporters;
global using NetworkInspector.Exporters.Csv;
global using NetworkInspector.Exporters.DuckDb;
#endregion

#region Test run (temporary folders, test parameters)
global using NetworkInspector.Testing.TestRun;
#endregion
