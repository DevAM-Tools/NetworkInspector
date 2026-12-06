// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

#region System
global using System;
global using System.Collections.Generic;
global using System.Diagnostics.CodeAnalysis;
global using System.Globalization;
global using System.IO;
global using System.Security.Cryptography;
global using System.Text;
global using System.Text.Json;
global using System.Text.Json.Serialization;
global using System.Threading;
global using System.Threading.Tasks;
#endregion

#region Microsoft
global using Microsoft.Extensions.DependencyInjection;
global using Microsoft.Extensions.DependencyInjection.Extensions;
global using Microsoft.Extensions.Logging;
#endregion

#region Third-party
global using Avalonia;
global using Avalonia.Controls;
global using Avalonia.Controls.ApplicationLifetimes;
global using Avalonia.Controls.Templates;
global using Avalonia.Input.Platform;
global using Avalonia.Media;
global using Avalonia.Platform;
global using Avalonia.Threading;
global using static InvariantStringHelper.InvariantText;
#endregion

#region NetworkInspector.BaseApp
global using NetworkInspector.BaseApp;
global using NetworkInspector.BaseApp.Core;
global using NetworkInspector.BaseApp.Core.UserSettings;
global using NetworkInspector.BaseApp.Hosting;
global using NetworkInspector.Limits;
#endregion
