// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

#region System
global using System;
global using System.Collections.Generic;
global using System.Diagnostics.CodeAnalysis;
global using System.Globalization;
global using System.IO;
global using System.Linq;
global using System.Reflection;
global using System.Runtime.CompilerServices;
global using System.Security.Cryptography;
global using System.Text;
global using System.Threading;
global using System.Threading.Tasks;
#endregion

#region NetworkInspector.Licensing
global using NetworkInspector.Licensing;
global using NetworkInspector.Licensing.Build;
global using NetworkInspector.Licensing.Tests.Helpers;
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

#region Test run (temporary folders, test parameters)
global using NetworkInspector.Testing.TestRun;
#endregion
