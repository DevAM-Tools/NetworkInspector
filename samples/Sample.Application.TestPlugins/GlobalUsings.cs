// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

#region System
global using System;
global using System.Collections.Concurrent;
global using System.Collections.Generic;
global using System.Diagnostics;
global using System.Linq;
global using System.IO;
global using System.Text.Json;
global using System.Threading;
global using System.Threading.Tasks;
global using static InvariantStringHelper.InvariantText;
#endregion

#region NetworkInspector
global using NetworkInspector.BaseApp;
global using NetworkInspector.BaseApp.Core;
global using NetworkInspector.BaseApp.Core.Commands;
global using NetworkInspector.BaseApp.Core.Commands.Base;
global using NetworkInspector.BaseApp.Core.Messages;
global using NetworkInspector.BaseApp.Core.Ui;
global using NetworkInspector.BaseApp.Core.UserSettings;
global using NetworkInspector.BaseApp.Core.Texts;
global using NetworkInspector.BaseApp.Core.Actions;
global using NetworkInspector.BaseApp.Components.Shared;
global using NetworkInspector.BaseApp.Components.Shell;
global using Microsoft.AspNetCore.Components;
global using NetworkInspector.Jobs;
global using NetworkInspector.Plugins.Abstractions;
global using Sample.Application.Contract;
#endregion
global using NetworkInspector.BaseApp.Widgets;
