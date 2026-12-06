// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

#region System
global using System;
global using System.Collections.Generic;
global using System.IO;
global using System.Linq;
global using System.Threading;
global using System.Threading.Tasks;
global using static InvariantStringHelper.InvariantText;
#endregion

#region Microsoft
global using Microsoft.Extensions.DependencyInjection;
global using Microsoft.Extensions.Logging;
#endregion

#region Avalonia
global using Avalonia;
global using Avalonia.Controls;
global using Avalonia.Headless;
global using Avalonia.Input.Platform;
global using Avalonia.Threading;
#endregion

#region TUnit
global using TUnit.Assertions;
global using TUnit.Assertions.Extensions;
global using TUnit.Core;
#endregion

#region NetworkInspector.BaseApp
global using NetworkInspector.BaseApp;
global using NetworkInspector.BaseApp.Core;
global using NetworkInspector.BaseApp.Hosting;
global using NetworkInspector.BaseApp.Desktop;
global using NetworkInspector.BaseApp.Desktop.Tests.Helpers;
global using NetworkInspector.Testing.TestRun;
#endregion
