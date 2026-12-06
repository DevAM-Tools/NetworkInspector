// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

#region System
global using System;
global using System.Buffers;
global using System.Buffers.Text;
global using System.Collections.Concurrent;
global using System.Collections.Frozen;
global using System.Collections.Generic;
global using System.Collections.Immutable;
global using System.Diagnostics;
global using System.Diagnostics.CodeAnalysis;
global using System.Globalization;
global using System.IO;
global using System.Linq;
global using System.Net;
global using System.Net.Http;
global using System.Net.Http.Headers;
global using System.Net.Sockets;
global using System.Reflection;
global using System.Runtime.CompilerServices;
global using System.Runtime.InteropServices;
global using System.Runtime.Loader;
global using System.Security.AccessControl;
global using System.Security.Cryptography;
global using System.Security.Principal;
global using System.Text;
global using System.Text.Json;
global using System.Text.Json.Nodes;
global using System.Text.Json.Schema;
global using System.Text.Json.Serialization;
global using System.Threading;
global using System.Threading.Tasks;
#endregion

#region Microsoft
global using Microsoft.AspNetCore.Builder;
global using Microsoft.AspNetCore.Components;
global using Microsoft.AspNetCore.Components.Rendering;
global using Microsoft.AspNetCore.Components.Server;
global using Microsoft.AspNetCore.Components.Server.Circuits;
global using Microsoft.AspNetCore.Components.Web;
global using Microsoft.AspNetCore.Connections;
global using Microsoft.AspNetCore.Connections.Features;
global using Microsoft.AspNetCore.Hosting;
global using Microsoft.AspNetCore.Hosting.Server.Features;
global using Microsoft.AspNetCore.Http;
global using Microsoft.AspNetCore.Http.Features;
global using Microsoft.AspNetCore.Routing;
global using Microsoft.Extensions.DependencyInjection;
global using Microsoft.Extensions.FileProviders;
global using Microsoft.Extensions.Hosting;
global using Microsoft.Extensions.Logging;
global using Microsoft.Extensions.Options;
global using Microsoft.Extensions.Primitives;
global using Microsoft.JSInterop;
#endregion

#region Third-party
global using static InvariantStringHelper.InvariantText;
global using ModelContextProtocol;
global using ModelContextProtocol.AspNetCore;
global using ModelContextProtocol.Protocol;
global using ModelContextProtocol.Server;
#endregion

#region NetworkInspector
global using NetworkInspector.BaseApp.Core;
global using NetworkInspector.BaseApp.Core.Actions;
global using NetworkInspector.BaseApp.Core.Commands;
global using NetworkInspector.BaseApp.Core.Commands.Base;
global using NetworkInspector.BaseApp.Core.Files;
global using NetworkInspector.BaseApp.Core.Licenses;
global using NetworkInspector.BaseApp.Core.Messages;
global using NetworkInspector.BaseApp.Core.PluginHosting;
global using NetworkInspector.BaseApp.Core.Rows;
global using NetworkInspector.BaseApp.Core.Status;
global using NetworkInspector.BaseApp.Core.Texts;
global using NetworkInspector.BaseApp.Core.Ui;
global using NetworkInspector.BaseApp.Core.UserSettings;
global using NetworkInspector.Jobs;
global using NetworkInspector.Licensing;
global using NetworkInspector.Limits;
global using NetworkInspector.Limits.Utility;
global using NetworkInspector.Plugins.Abstractions;
global using NetworkInspector.Plugins.Loader;
global using NetworkInspector.Settings;
#endregion

#region NetworkInspector.BaseApp
global using NetworkInspector.BaseApp.Access;
global using NetworkInspector.BaseApp.Agents;
global using NetworkInspector.BaseApp.Agents.Mcp;
global using NetworkInspector.BaseApp.Agents.Rest;
global using NetworkInspector.BaseApp.Clipboard;
global using NetworkInspector.BaseApp.Components;
global using NetworkInspector.BaseApp.Components.Pages;
global using NetworkInspector.BaseApp.Components.Pages.Lists;
global using NetworkInspector.BaseApp.Components.Pages.Settings;
global using NetworkInspector.BaseApp.Components.Popups;
global using NetworkInspector.BaseApp.Components.Shared;
global using NetworkInspector.BaseApp.Components.Shell;
global using NetworkInspector.BaseApp.Dashboard;
global using NetworkInspector.BaseApp.Hosting;
global using NetworkInspector.BaseApp.Lists;
global using NetworkInspector.BaseApp.Logging;
global using NetworkInspector.BaseApp.Styling;
global using NetworkInspector.BaseApp.Widgets;

// The declared tool of a top row wins over ModelContextProtocol.Protocol.Tool (both namespaces are imported); the MCP
// code names
// its tool type in full.
global using Tool = NetworkInspector.BaseApp.Components.Shared.Tool;
#endregion
