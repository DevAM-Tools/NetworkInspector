// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

#region System
global using System;
global using System.Buffers;
global using System.Collections.Generic;
global using System.Diagnostics;
global using System.Diagnostics.CodeAnalysis;
global using System.Globalization;
global using System.IO;
global using System.Net;
global using System.Net.NetworkInformation;
global using System.Runtime.CompilerServices;
global using System.Runtime.InteropServices;
global using System.Text;
global using System.Threading;
#endregion

#region Third-party
global using static InvariantStringHelper.InvariantText;
#endregion

#region NetworkInspector.Core
global using NetworkInspector.Core;
global using NetworkInspector.Core.Concurrency;
global using NetworkInspector.Core.Errors;
global using NetworkInspector.Core.Ids;
global using NetworkInspector.Core.Infos;
global using NetworkInspector.Core.Interfaces;
global using NetworkInspector.Core.Limits;
global using NetworkInspector.Limits;
global using NetworkInspector.Limits.Utility;
global using NetworkInspector.Values;
#endregion

#region NetworkInspector.Sources (link-compiled internal helpers)
global using NetworkInspector.Sources;
global using NetworkInspector.Sources.Pcapng.Format;
#endregion

#region NetworkInspector.Sources.Live
global using NetworkInspector.Sources.Live.Discovery;
global using NetworkInspector.Sources.Live.Native;
#endregion
