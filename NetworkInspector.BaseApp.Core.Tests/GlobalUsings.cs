// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

#region System
global using System;
global using System.Collections.Frozen;
global using System.Runtime.CompilerServices;
global using System.Collections.Generic;
global using System.Diagnostics;
global using System.Globalization;
global using System.IO;
global using System.Linq;
global using System.Text;
global using System.Text.Json;
global using System.Text.RegularExpressions;
global using System.Text.Json.Serialization;
global using System.Threading;
global using System.Threading.Tasks;
#endregion

#region NetworkInspector
global using NetworkInspector.BaseApp.Core;
global using NetworkInspector.BaseApp.Core.Actions;
global using NetworkInspector.BaseApp.Core.Commands;
global using NetworkInspector.BaseApp.Core.Commands.Base;
global using NetworkInspector.BaseApp.Core.Jobs;
global using NetworkInspector.BaseApp.Core.Licenses;
global using NetworkInspector.BaseApp.Core.Status;
global using NetworkInspector.BaseApp.Core.Messages;
global using NetworkInspector.BaseApp.Core.PluginHosting;
global using NetworkInspector.BaseApp.Core.Rows;
global using NetworkInspector.BaseApp.Core.Tests.Helpers;
global using NetworkInspector.BaseApp.Core.Tests.TestKind;
global using NetworkInspector.BaseApp.Core.Tests.TestPlugins;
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

#region Test Framework
global using TUnit.Assertions;
global using TUnit.Assertions.Enums;
global using TUnit.Assertions.Extensions;
global using TUnit.Core;
#endregion

#region Formatting
global using static InvariantStringHelper.InvariantText;
#endregion
global using NetworkInspector.BaseApp.Core.Files;

#region Test run (temporary folders, test parameters)
global using NetworkInspector.Testing.TestRun;
#endregion
