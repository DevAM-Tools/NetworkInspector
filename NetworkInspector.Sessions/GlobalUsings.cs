// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

#region Formatting
global using static InvariantStringHelper.InvariantText;
#endregion

#region System
global using System;
global using System.Collections.Concurrent;
global using System.Collections.Generic;
global using System.Diagnostics;
global using System.Diagnostics.CodeAnalysis;
global using System.Globalization;
global using System.Numerics;
global using System.Runtime.CompilerServices;
global using System.Runtime.InteropServices;
global using System.Threading;
global using System.Threading.Tasks;
#endregion

#region NetworkInspector.Core
global using NetworkInspector.Core;
global using NetworkInspector.Core.Collections;
global using NetworkInspector.Core.Fields;
global using NetworkInspector.Core.Ids;
global using NetworkInspector.Core.Index;
global using NetworkInspector.Core.Infos;
global using NetworkInspector.Core.Interfaces;
global using NetworkInspector.Core.ValueCaches;
#endregion

#region NetworkInspector.Filter
global using NetworkInspector.Filter;
global using NetworkInspector.Filter.Errors;
// The namespace NetworkInspector.Filter shadows its own Filter type from inside
// NetworkInspector.Sessions, so the concrete filter needs an unambiguous alias.
global using PacketFilter = NetworkInspector.Filter.Filter;
#endregion

#region NetworkInspector.Jobs
// The session keeps its own job type names (JobContext, JobEndReason, JobId, JobInfo, JobStatus); the library's types
// that
// share a name are reached through these aliases only.
global using GenericJobContext = NetworkInspector.Jobs.JobContext;
global using GenericJobEndReason = NetworkInspector.Jobs.JobEndReason;
global using GenericJobFailure = NetworkInspector.Jobs.JobFailure;
global using GenericJobHandle = NetworkInspector.Jobs.JobHandle;
global using GenericJobManager = NetworkInspector.Jobs.JobManager;
global using GenericJobRequest = NetworkInspector.Jobs.JobRequest;
global using GenericJobSnapshot = NetworkInspector.Jobs.JobSnapshot;
global using GenericJobState = NetworkInspector.Jobs.JobState;
global using JobProgress = NetworkInspector.Jobs.JobProgress;
global using JobProgressSnapshot = NetworkInspector.Jobs.JobProgressSnapshot;
global using JobsLimits = NetworkInspector.Jobs.JobsLimits;
#endregion

#region NetworkInspector.Limits
global using NetworkInspector.Limits;
global using NetworkInspector.Settings;
#endregion

#region NetworkInspector.Sessions
global using NetworkInspector.Sessions.Ids;
global using NetworkInspector.Sessions.Jobs;
global using NetworkInspector.Sessions.Listeners;
global using NetworkInspector.Sessions.Sources;
global using NetworkInspector.Sessions.ValueCaches;
#endregion

#region NetworkInspector.Sources
global using NetworkInspector.Sources.Cached;
global using NetworkInspector.Sources.Collections;
#endregion
