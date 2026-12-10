// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

// Every test module shares the usable processors across the active module slots (TestRunBudget.ModuleParallelLimit), so
// concurrent modules never oversubscribe the machine with hundreds of test threads.
[assembly: global::TUnit.Core.ParallelLimiter<global::NetworkInspector.Testing.TestRun.ModuleTestLimit>]
