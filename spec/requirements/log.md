# Log

The log file keeps what happened beyond the in-memory message list. Diagnostic logging of the .NET logging framework is
optional and goes to the same file.

### Log

- **REQ-LOG-FILE** — The system shall write every message to a log file below the settings folder: one UTC line per first
    arrival and per power-of-two count, never blocking the emitter, rotated by size and file-count limits, from several
    processes without mixed lines; lost lines shall be counted and reported once.
  - **Done when:** Two processes of the sample emit 10,000 messages each; every line of the log files is whole, the files
    rotate at the size limit, and no emitter call took longer than 1 ms.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/Messages/LogFile.cs`](../../NetworkInspector.BaseApp.Core/Messages/LogFile.cs) `LogFile.Write`
- **REQ-LOG-SWITCH** — The system shall let the user turn the log file off and choose the level of diagnostic logging
    (off, Error, Warning, Information, Debug; default Warning) in Settings, effective at once.
  - **Done when:** The user sets diagnostic logging to Debug; a request to the REST surface writes a Debug line from
    ASP.NET Core to the log file; the user turns the log file off and no further line appears.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Hosting/WebSessionParts.cs`](../../NetworkInspector.BaseApp/Hosting/WebSessionParts.cs) `WebSessionParts`, [`NetworkInspector.BaseApp.Core/CoreBuilder.cs`](../../NetworkInspector.BaseApp.Core/CoreBuilder.cs) `CoreBuilder.BuildAsync`
- **REQ-LOG-DIAGNOSTIC** — The system shall route the .NET logging framework of the web package, the application, and
    plugins into the log file at the chosen level, with category names, without secrets.
  - **Done when:** The sample logs `Counter changed to 3` through an `ILogger<SampleCounter>` at Information with the
    level set to Information, and the line with category `SampleCounter` is in the log file.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Logging/BaseLoggerProvider.cs`](../../NetworkInspector.BaseApp/Logging/BaseLoggerProvider.cs) `BaseLoggerProvider`, [`NetworkInspector.BaseApp/Logging/SecretRedactor.cs`](../../NetworkInspector.BaseApp/Logging/SecretRedactor.cs) `SecretRedactor.Redact`
