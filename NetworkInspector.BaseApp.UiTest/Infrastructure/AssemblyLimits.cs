// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

// Every journey hosts an application and drives a browser context: the journeys share the host budget of the machine
// (TestRunBudget.HostLimit), so a full run keeps processors and memory for the person. Process tests carry
// ProcessTestLimit.
[assembly: ParallelLimiter<NetworkInspector.Testing.TestRun.HostTestLimit>]
