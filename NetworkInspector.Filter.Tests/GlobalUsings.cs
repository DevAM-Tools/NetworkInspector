// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

#region System
global using System;
global using System.Collections.Generic;
global using System.Globalization;
global using System.IO;
global using System.Linq;
global using System.Text;
global using System.Threading;
global using System.Threading.Tasks;
global using static InvariantStringHelper.InvariantText;
#endregion

#region NetworkInspector
global using NetworkInspector.Core;
global using NetworkInspector.Core.Fields;
global using NetworkInspector.Core.Ids;
global using NetworkInspector.Core.Index;
global using NetworkInspector.Core.Infos;
global using NetworkInspector.Core.Interfaces;
global using NetworkInspector.Core.Protocols;
global using NetworkInspector.Core.Settings;
global using NetworkInspector.Limits;
global using NetworkInspector.Limits.Utility;
global using NetworkInspector.Settings;
global using NetworkInspector.Filter;
global using NetworkInspector.Filter.Analysis;
global using NetworkInspector.Filter.Ast;
global using NetworkInspector.Filter.Completion;
global using NetworkInspector.Filter.Errors;
global using NetworkInspector.Filter.Eval;
global using NetworkInspector.Filter.Jit;
global using NetworkInspector.Filter.Lexer;
global using NetworkInspector.Filter.Parser;
global using NetworkInspector.Filter.Stateful;
global using NetworkInspector.Filter.Tests.Helpers;
global using NetworkInspector.Protocols;
global using NetworkInspector.Values;
#endregion

#region Test Framework
global using TUnit.Assertions;
global using TUnit.Assertions.Extensions;
global using TUnit.Core;
#endregion

#region Test run (temporary folders, test parameters)
global using NetworkInspector.Testing.TestRun;
#endregion
