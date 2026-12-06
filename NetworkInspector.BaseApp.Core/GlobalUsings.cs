// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

#region System
global using System;
global using System.Buffers;
global using System.Buffers.Binary;
global using System.Buffers.Text;
global using System.Collections.Concurrent;
global using System.Collections.Frozen;
global using System.Collections.Generic;
global using System.ComponentModel;
global using System.Diagnostics;
global using System.Diagnostics.CodeAnalysis;
global using System.Globalization;
global using System.IO;
global using System.IO.Enumeration;
global using System.IO.Pipelines;
global using System.Linq;
global using System.Numerics;
global using System.Reflection;
global using System.Runtime.InteropServices;
global using System.Security.Cryptography;
global using System.Text;
global using System.Text.Json;
global using System.Text.Json.Nodes;
global using System.Text.Json.Schema;
global using System.Text.Json.Serialization;
global using System.Text.Json.Serialization.Metadata;
global using System.Threading;
global using System.Threading.Channels;
global using System.Threading.Tasks;
#endregion

#region Third-party
global using static InvariantStringHelper.InvariantText;
#endregion

#region NetworkInspector dependencies
global using NetworkInspector.Jobs;
global using NetworkInspector.Licensing;
global using NetworkInspector.Limits;
global using NetworkInspector.Limits.Utility;
global using NetworkInspector.Plugins.Abstractions;
global using NetworkInspector.Plugins.Loader;
global using NetworkInspector.Settings;
#endregion

#region NetworkInspector.BaseApp.Core
global using NetworkInspector.BaseApp.Core.Actions;
global using NetworkInspector.BaseApp.Core.Commands;
global using NetworkInspector.BaseApp.Core.Commands.Base;
global using NetworkInspector.BaseApp.Core.Files;
global using NetworkInspector.BaseApp.Core.Jobs;
global using NetworkInspector.BaseApp.Core.Licenses;
global using NetworkInspector.BaseApp.Core.Messages;
global using NetworkInspector.BaseApp.Core.PluginHosting;
global using NetworkInspector.BaseApp.Core.Rows;
global using NetworkInspector.BaseApp.Core.Status;
global using NetworkInspector.BaseApp.Core.Texts;
global using NetworkInspector.BaseApp.Core.Ui;
global using NetworkInspector.BaseApp.Core.UserSettings;
#endregion
