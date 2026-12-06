// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

// Many tests of this project host an application in process or start the sample as a process: the project shares the
// host budget of
// the machine (TestRunBudget.HostLimit), so a full run keeps processors and memory for the person.
[assembly: ParallelLimiter<NetworkInspector.Testing.TestRun.HostTestLimit>]
