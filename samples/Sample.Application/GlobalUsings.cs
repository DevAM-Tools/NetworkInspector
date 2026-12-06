// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

#region System
global using System;
global using System.Collections.Generic;
global using System.Collections.Immutable;
global using System.Linq;
global using System.Diagnostics;
global using System.Globalization;
global using System.IO;
global using System.Threading;
global using System.Threading.Tasks;
global using static InvariantStringHelper.InvariantText;
#endregion

#region Microsoft
global using Microsoft.AspNetCore.Components;
global using Microsoft.Extensions.DependencyInjection;
global using Microsoft.Extensions.Hosting;
global using Microsoft.Extensions.Logging;
global using Microsoft.JSInterop;
#endregion

#region NetworkInspector
global using NetworkInspector.BaseApp;
global using NetworkInspector.BaseApp.Core;
global using NetworkInspector.BaseApp.Core.Actions;
global using NetworkInspector.BaseApp.Core.Commands;
global using NetworkInspector.BaseApp.Core.Commands.Base;
global using NetworkInspector.BaseApp.Core.Texts;
global using NetworkInspector.BaseApp.Core.Ui;
global using NetworkInspector.BaseApp.Core.UserSettings;
global using NetworkInspector.BaseApp.Core.Status;
global using NetworkInspector.BaseApp.Components.Shared;
global using NetworkInspector.BaseApp.Components.Shell;
global using NetworkInspector.Jobs;
global using NetworkInspector.Settings;
global using Sample.Application.Contract;
global using Sample.Application.Pages;
global using Sample.Application.Pages.Demo;
global using Sample.Application.Shell;
global using Sample.Application.Popups;
global using Sample.Application.Lists;
global using NetworkInspector.BaseApp.Core.Rows;
global using NetworkInspector.BaseApp.Core.Messages;
global using NetworkInspector.BaseApp.Lists;
global using System.Text;
global using NetworkInspector.BaseApp.Core.Files;
global using System.Text.Json;
#endregion
global using Sample.Application.Widgets;
global using NetworkInspector.BaseApp.Widgets;
global using System.Text.Json.Nodes;
global using NetworkInspector.BaseApp.Desktop;
