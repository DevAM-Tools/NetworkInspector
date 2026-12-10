// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

#region System
global using System;
global using System.Collections.Generic;
global using System.Diagnostics;
global using System.Diagnostics.CodeAnalysis;
global using System.Globalization;
global using System.IO;
global using System.Linq;
global using System.Net;
global using System.Net.Http;
global using System.Text;
global using System.Text.Json;
global using System.Text.RegularExpressions;
global using System.Reflection;
global using System.Runtime.InteropServices;
global using System.Runtime.InteropServices.Marshalling;
global using System.Threading;
global using System.Threading.Channels;
global using System.Threading.Tasks;
#endregion

#region Microsoft
global using Microsoft.Extensions.DependencyInjection;
#endregion

#region Test Framework
global using Microsoft.Playwright;
global using TUnit.Assertions;
global using TUnit.Assertions.Enums;
global using TUnit.Assertions.Extensions;
global using TUnit.Core;
global using TUnit.Core.Enums;
global using TUnit.Playwright;
#endregion

#region Project
global using NetworkInspector.BaseApp.Core.Commands.Base;
global using NetworkInspector.BaseApp.Core.Files;
global using NetworkInspector.BaseApp.Core.Texts;
global using NetworkInspector.BaseApp.Core.Ui;
global using NetworkInspector.BaseApp.Tests.Helpers;
global using NetworkInspector.BaseApp.UiTest.Desktop;
global using NetworkInspector.BaseApp.UiTest.Infrastructure;
global using NetworkInspector.BaseApp.UiTest.Settings;
global using NetworkInspector.Testing.TestRun;
#endregion

#region Formatting
global using static InvariantStringHelper.InvariantText;
#endregion
