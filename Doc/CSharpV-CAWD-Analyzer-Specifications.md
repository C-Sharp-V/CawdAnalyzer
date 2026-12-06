# Contract Analysis With Dafny - Analyzer - Specifications

This is the specification document for the analyzer library that is part of the Contract Analysis With Dafny (CAWD) toolchain.

## Summary

This section is informative only. It provides some context.

The CAWD analyzer is a library that other analyzers can use to send code to the CAWD compiler. The code is verified and the library presents the result of the verification to the calling analyzer.

The CAWD builder is an application that performs the same operation but as a compilation step.

The CAWD builder and the CAWD analyzer use named pipes, connecting to the CAWD compiler, to send data and get results.

## Architecture

The CAWD analyzer is implemented as a .NET assembly targeting .NET Standard 2.0, allowing the assembly to be loaded by components that cannot reference a .NET 10 assembly, such as a Roslyn analyzer or source generator.

It uses the CAWD interface library for operations with the CAWD compiler: starting it, obtaining the compilation ID, getting the names of the pipes, serializing the code base, and creating and reading the frames and notifications exchanged through a pipe. The analyzer library opens the pipe itself, with `NamedPipeClientStream` (see the [Opening a Pipe](#opening-a-pipe) section).

Where the CAWD builder parses the command line of the C# compiler that MSBuild writes, the CAWD analyzer gets the input of the interface from Roslyn (see [Starting a Verification](#starting-a-verification)).

The analyzer passes the values of `build_property.MSBuildProjectFullPath` and `build_property.IntermediateOutputPath` unchanged to `GetCompilationId`. Unlike the `.targets` file of the verification package, which removes the trailing directory separator of the intermediate output path before it gives the path to the builder, the analyzer keeps it: the client name, also part of the compilation ID, already makes the IDs of the builder and the analyzer different for the same compilation.

The client name is `analyzer-` followed by a GUID, created once for each loaded instance of the library and kept in a static field. Two instances, such as those of two IDEs, therefore have different compilation IDs for the same project, and their requests don't replace each other in the CAWD compiler. In a given instance, the compilation ID of a project is always the same, so a new request replaces an older one.

If `build_property.CawdCompilerPath` is absent or empty, the project doesn't reference the verification package, or the platform is not supported. In this case, the analyzer silently does no verification and reports nothing. The same applies if:
+ `build_property.MSBuildProjectFullPath` or `build_property.IntermediateOutputPath` is absent or empty.
+ There is no trigger file (see [Trigger File](#trigger-file)).
+ One of the references of the `Compilation` is another compilation (`CompilationReference`), or an assembly with no file path. The builder gets every reference as an assembly from MSBuild, but Roslyn doesn't give the path of the assembly of a referenced compilation. This excludes few projects that the builder can verify: in this version, the builder reports the use of a type with no source as an unsupported feature, unless the contract catalog or the CAWD framework knows it.

## Versioning

This is version 1.1 of the specification.

Version 1.1 uses version 1.1 of the CAWD interface, which removes the limit on the size of frames (see the [CAWD interface Frames section][cawd-interface-frames-spec]). The request is no longer limited to `PipeSize`, but to `MaxFrameSize` (see [Starting a Verification](#starting-a-verification)). It is sent in blocks in the new SendingRequest state (see [Sending the Request](#sending-the-request)), and the result, which is never truncated, is received in parts in the new ReceivingResult state (see [Receiving the Result](#receiving-the-result)).

Future versions of the specification must update the version number as follows:
+ If features are added, only the minor version number is incremented.
+ If existing features are modified or removed, the major version number is incremented, and the minor version number is reset to zero.

## Public API

All public types are declared in the `CSharpV.Cawd.Analyzer` namespace. Their members can be called from any thread, concurrently, and never wait for a verification. The only exceptions they throw are for invalid arguments: if anything else fails, there are no results. The state of the library is not public.

### CawdAnalyzer

This static class is the entry point of the library. It has one method:

`CawdCompilation OpenCawdAnalyzer(Compilation compilation, AnalyzerOptions options)`

The calling analyzer calls this method from the action registered with `RegisterCompilationStartAction`, with the `Compilation` and `Options` of the context. The `AnalyzerConfigOptionsProvider` and the additional files are obtained from `options`. A call to the analyzer, in the rest of this document, is a call to this method.

The method checks whether the project can be verified (see [Architecture](#architecture)). If it can, the method checks whether there is activity, and creates the worker thread if it doesn't exist (see [Verification Life Cycle](#verification-life-cycle)). If the state is Stop, the method doesn't check for activity and doesn't create the worker thread, and the returned object has no results. If the project cannot be verified, including if `compilation` is not a C# compilation, the method does nothing else and the returned object has no results. The method never returns `null`.

If `compilation` or `options` is `null`, the method throws `ArgumentNullException`.

### CawdCompilation

This class represents a compilation for which the analyzer was called. It has one method:

`ImmutableArray<VerificationError> GetVerificationResults(SyntaxTree syntaxTree)`

The calling analyzer calls this method from the action registered with `RegisterSemanticModelAction`, with the syntax tree of the semantic model, and reports the errors that are returned. A per-file action is needed so that the diagnostics are refreshed during background analysis in the IDE, and it can only report diagnostics located in its own file.

The method returns the stored errors of the project whose location is in `syntaxTree`, after matching their locations (see [Matching Locations](#matching-locations)). It returns an empty array if there are none, or if `syntaxTree` doesn't belong to the compilation.

If `syntaxTree` is `null`, the method throws `ArgumentNullException`.

### VerificationError

`VerificationError` is a record that describes one error, with the following members:

| Property Name | Type | Comment |
| ------------- | ---- | ------- |
| `Id` | `string` | The identifier of the diagnostic in the verification result, such as `CAWD9001`. |
| `Severity` | `DiagnosticSeverity` | The severity of the diagnostic in the verification result, `Error` or `Warning`. |
| `Message` | `string` | The message of the diagnostic, followed by the messages of its related locations (see [Reporting](#reporting)). |
| `Location` | `Location` | The location in the syntax tree given to `GetVerificationResults`. |
| `AdditionalLocations` | `ImmutableArray<Location>` | The related locations that could be matched, in syntax trees of the compilation. |

## Verification Life Cycle

This document assumes the IDE is Visual Studio 2026.

In this document, a project is identified by its project path and its intermediate output path, as in the compilation ID. A project file with several target frameworks therefore counts as several projects. When the user edits their source, there is activity for each of them, and only the last one for which the analyzer is called is verified (see [Limitations](#limitations)).

A loaded instance of the CAWD analyzer library runs its verifications sequentially: at most one verification is running at any given time, whatever the number of projects that use this instance. The library keeps the last project for which there was activity, and when the inactivity timeout expires, this project is the one verified.

This is not a limit on the verifications that the CAWD compiler runs. The CAWD builder can run its own verification separately, and the user can also run other verifications from the command line, or in other IDE instances. Likewise, two analyzers that each load their own copy of the library, for example because they come from different packages, verify independently, possibly the same project at the same time. The CAWD compiler supports concurrent verifications, and the compilation ID, different for each instance of the library, keeps their results apart.

The trigger file of a project is shared by the instances that verify this project, and one instance can overwrite the summary written for another. For this reason, the analyzer doesn't use the content of the trigger file, in particular the compilation ID in the summary: whenever it is called for a project, for any reason, it presents the stored errors of this project.

The library maintains a single worker thread that checks for inactivity. Every activity of the user, as defined below, resets a timer, and a trigger happens when the user has been inactive for some time. Note that if the user wants on-demand verification they typically start compiling, therefore the only concern of this library is verification in the background.

The library cannot observe the user, only the calls to the analyzer. In this document, the user is active, or there is activity, when the analyzer is called for a project and the source text of this project is different from the source text in the previous call for the same project, or there was no previous call. Other changes, such as a change of the references, are not activity (see [Limitations](#limitations)). To compare them, the library keeps the file path and the content hash (`SourceText.GetContentHash`) of each syntax tree, not the text. Unlike a checksum, the content hash doesn't depend on the encoding of the file. Other calls are not activity, for example when the user opens a file, when the user edits another project that this project references, or when the content of the trigger file has changed. In particular, since the CAWD compiler writes the trigger file at the end of each verification, counting the resulting call as activity would start verifications in an endless loop.

The worker thread is a background thread, created at the first call to the analyzer for a project that can be verified. It ends only when the process ends, or when the state is Stop. A failure to open, read or write the pipe is handled as specified for each state. Any other exception thrown in the worker thread is unexpected, and the state becomes Stop.

The library keeps the `Compilation` of the last project for which there was activity, and releases it when the request is prepared. It then keeps only the syntax trees that were sent, which are used to match the locations of errors (see [Matching Locations](#matching-locations)). When a project is closed, the analyzer is no longer called for it, and its errors are no longer presented.

The initial values of the timeouts are as follows. The implementation can change them after some tests to find the right delays.

| Timeout | Initial value |
| ------- | ------------- |
| Inactivity (Active) | 15 seconds |
| LookingForPipe | 30 seconds. The CAWD compiler must have time to start, and after this timeout nothing is tried again until there is activity. |
| Cancellation (SendingRequest and WaitingForReceived) | 10 seconds |
| WaitingForVerification | 10 times the value of `BusyInterval`, see below. |
| ReceivingResult | The value of `TransferTimeout`, see below. |

In this document, an error is a diagnostic of the verification result with the `Error` or `Warning` severity, and a location in the C# source (see [Reporting](#reporting)). When a verification ends with the `Verified`, `VerificationErrors` or `Unsupported` status, all previous errors of the verified project are removed; the errors of other projects are kept. With the `Unsupported` status, the new errors are the unsupported features. The errors of the project are also removed, and there are no new errors, if the code base is too large to be verified (see [Starting a Verification](#starting-a-verification)): no verification can refresh these errors until the user changes the code. The locations of new errors are matched with existing text (see [Matching Locations](#matching-locations)). If the code has changed at the location since verification started, the error is not reported. If the error is reported, and later the text is modified, the error is removed, in the states specified below.

This can be represented as a state machine, with the following states:
+ Idle
+ Active
+ Inactive
+ LookingForPipe
+ SendingRequest
+ WaitingForReceived
+ WaitingForVerification
+ ReceivingResult
+ GotResult
+ Stop

Idle: stay Idle with no timeout until there is activity (typically, the user edits the code), then go to Active. The call to the analyzer that detects the activity changes the state itself, rather than the worker thread, so that errors in text that is changing are removed from that call on.

Active: stay Active until the inactivity timeout expires, then go to Inactive. The timeout restarts whenever there is activity.

Inactive: start a verification (see [Starting a Verification](#starting-a-verification)) then go to LookingForPipe, or to Idle if the request is too large.

LookingForPipe: stay LookingForPipe until a pipe is found, or a timeout occurs. If a pipe is found, go to SendingRequest. If a timeout occurs, release the prepared data then go to Idle.

SendingRequest: send the frame of the request through the pipe, in blocks (see [Sending the Request](#sending-the-request)). Stay SendingRequest until the whole frame is written, or a cancellation occurs (see [Cancellation](#cancellation)). If the frame is written, go to WaitingForReceived. If a cancellation occurs, or writing fails, for example because the pipe is closed by the compiler, release the prepared data then go to Idle.

WaitingForReceived: stay WaitingForReceived until a notification is sent from the CAWD compiler (see below), or a cancellation occurs (see below). If the notification is `Received` or `Busy` go to WaitingForVerification. If the notification is something else go to Stop, if a cancellation occurs go to Idle. If the pipe is closed by the compiler, or reading it fails, go to Idle.

WaitingForVerification: stay WaitingForVerification until a notification other than `Busy` is sent from the CAWD compiler, or a timeout occurs. The timeout is 10 times the value of `BusyInterval` (from the CAWD interface), counted from entering WaitingForVerification and restarted at each `Busy` notification. If the notification is `Ready` go to ReceivingResult, if it is neither `Busy` nor `Ready` go to Stop, and if a timeout occurs go to Idle. If the pipe is closed by the compiler, or reading it fails, go to Idle.

ReceivingResult: read the frame of the result, in as many parts as needed (see [Receiving the Result](#receiving-the-result)). Stay ReceivingResult until the frame is complete, or a timeout occurs. The timeout is the value of `TransferTimeout` (from the CAWD interface), counted from the `Ready` notification and restarted at each part received. If the frame is complete, go to GotResult. If a timeout occurs, if the length of the frame is invalid, or if the pipe is closed by the compiler or reading it fails, discard the result and go to Idle.

GotResult: convert the frame to a result (see [Receiving the Result](#receiving-the-result)), check whether the `Status` of the result is `Verified`, `VerificationErrors` or `Unsupported` and the result matches the current project. In this case, keep and store errors for text that didn't change. Otherwise discard the result. Then disconnect the pipe and go to Idle.

Stop: remove all errors, of all projects. The analyzer never leaves this state, and does no verification until it is loaded again. In this version, the user is not informed.

When the analyzer would go to Idle from Inactive, LookingForPipe, SendingRequest, WaitingForReceived, WaitingForVerification, ReceivingResult or GotResult, it goes to Active instead if there was activity since the verification started, that is, since it entered Inactive. The inactivity timeout restarts when entering Active. Activity during a verification therefore doesn't interrupt it, except for a cancellation (see [Cancellation](#cancellation)), and doesn't start another one, but the code is verified again once the user is inactive.

The worker thread reads the notifications and the result from the pipe on its own, without waiting for the analyzer to be called. The pipe is disconnected only after the errors are stored: the CAWD compiler waits for the disconnection before it writes the trigger file, so that the errors are available when the change of the trigger file causes the analyzer to be called.

Whenever the analyzer goes to Idle, Active or Stop with a pipe opened, it closes the pipe.

The compiler notifies the analyzer for activity:
+ `Received` when the compiler acknowledges having received the code, and is starting the verification.
+ `Rejected` if the compiler doesn't support the version of the interface used by the analyzer.
+ `Busy` while doing verification (this notification is sent regularly).
+ `Ready` when no longer busy.

During the Active, LookingForPipe, SendingRequest, WaitingForReceived, WaitingForVerification and ReceivingResult states, errors in text that is changing are removed. In every state, an error whose span is outside of the current text is not reported, since Roslyn throws an exception when the location of a diagnostic is not valid.

The starting state is Active: the worker thread is created by the first call to the analyzer, which is activity. Verification therefore begins after the inactivity timeout, even if the user doesn't edit anything.

## Cancellation

Cancellations from Roslyn have no effect on the verification: the CAWD analyzer doesn't start anything that could be interrupted by the user. However, there is one case where cancellation occurs:
+ The current state is SendingRequest or WaitingForReceived.
+ The user has been active since entering SendingRequest.
+ A timeout, counted from entering SendingRequest, occurs.

As long as the user is not active, there is no timeout: SendingRequest waits until the frame is written, and WaitingForReceived waits until a notification is received.

SendingRequest and WaitingForReceived are counted as a single wait, since they last long for the same reason: the CAWD compiler doesn't read the data of a request, and doesn't send `Received`, until one of its compilation threads grabs the request (see [Sending the Request](#sending-the-request)).

Normally, this wait doesn't last long. If it does, the CAWD compiler is busy with other requests, and since the user is active, the verification requested will be obsolete anyway: cancelling it frees the compiler for other requests.

## Detailed Design

### Starting a Verification

The CAWD analyzer collects the input for the interface library from information provided by Roslyn:

+ It builds the code base from the `Compilation` that the calling analyzer receives (syntax trees with their current text, including unsaved edits and generated code, metadata references, parse and compilation options).
+ It reads the MSBuild properties that the builder receives on its command line (`CawdCompilerPath`, `MSBuildProjectFullPath`, `IntermediateOutputPath`, `csharpv_compiler_pipe_count`, `csharpv_compiler_thread_count` and `csharpv_compiler_timeout`) from the `build_property.*` keys of the global options of `AnalyzerConfigOptionsProvider`, since the `.props` file of the verification package makes them visible to Roslyn with `CompilerVisibleProperty` (see the [C#V Verification specification][verification-spec]).
+ It gets the value for the `TriggerFilePath` member from the path of the trigger file (see [Trigger File](#trigger-file)).

If a property read from the `build_property.*` keys is absent or has an invalid value, see [Architecture](#architecture) and [Opening a Pipe](#opening-a-pipe).

It then makes the following calls to the CAWD interface:
+ `GetCompilationId`, to obtain the compilation ID from the project path, the intermediate output path and the client name.
+ `SerializeCodeBase`, to serialize the code base, described below.
+ `GetBufferBlockBytes`, to obtain the bytes to send from the default `BufferBlock` value, with `CompilationId` set to the compilation ID and `Data` set to the serialized code base.
+ `IsCompilerRunning`, to check whether the compiler is running.
+ `StartCompiler`, if `IsCompilerRunning` returned `false`, with the path of the compiler and its options (see [Opening a Pipe](#opening-a-pipe)).

The bytes to send form the complete frame of the request. Its length, `RequestHeaderSize` plus the length of the serialized code base, can exceed `PipeSize`. If it exceeds `MaxFrameSize`, `GetBufferBlockBytes` cannot create the frame: the analyzer checks the length before calling this method, and the verification is not started. The errors of the project are removed, nothing is reported, and the state becomes Idle or Active, as specified in [Verification Life Cycle](#verification-life-cycle).

The code base is filled as the builder does (see the [CAWD builder Code Base section][cawd-builder-code-base-spec]), with the following differences:
+ `TriggerFilePath` is set as specified above.
+ `ProjectFilePath` is the value of `build_property.MSBuildProjectFullPath`.
+ `AssemblyName` is the `AssemblyName` of the `Compilation`.
+ `SourceFiles` contains the syntax trees of the `Compilation`, in the same order. For each syntax tree:
  * `FilePath` is the `FilePath` of the syntax tree.
  * `Checksum` is computed with `SourceFile.ComputeChecksum` from the text of the syntax tree (`SourceText.ToString()`).
  * `Text` is `null` if `FilePath` is the full path of an existing file, and the checksum of the text of this file is equal to `Checksum`. The file is read with `SourceText.From`, from a stream and with no encoding given, as the CAWD engine reads it. Otherwise, including if the file cannot be read, `Text` is the text of the syntax tree.
+ `MetadataReferences` is filled from the metadata references of the `Compilation`, in the same order, and their properties. All of them are assemblies with a file path (see [Architecture](#architecture)).
+ `ParseOptions` is filled from the parse options of the syntax trees, which are the same for all of them.
+ `CompilationOptions` is filled from the options of the `Compilation`.

### Trigger File

The trigger file is an `AdditionalFiles` item. It is added by a target, declared by a `.props` file in the package of the calling analyzer, such as the C#V analyzer, as follows:

```xml
<Target Name="CawdAddTriggerFile"
        BeforeTargets="CoreCompile"
        Condition="'$(DesignTimeBuild)' == 'true' and '$(BuildingInsideVisualStudio)' == 'true' and '$(CawdBackgroundVerify)' != 'false'">
    <ItemGroup>
        <AdditionalFiles Include="$([System.IO.Path]::Combine('$(MSBuildProjectDirectory)', '$(IntermediateOutputPath)', 'cawd.trigger'))" Visible="false" />
    </ItemGroup>
</Target>
```

The trigger file is the additional file whose name, without the directory, is `cawd.trigger`. Since it is in the intermediate output directory, there is one for each configuration, platform and target framework. The analyzer uses its path only, and never reads its content.

If there is no trigger file, the analyzer does no verification. The condition of the target is used as follows:
+ Roslyn has no supported way to tell whether an analyzer is called by the IDE or by the C# compiler during a build. An IDE such as Visual Studio sets `DesignTimeBuild` to `true` when it loads the project, but not when it builds it. During a build there is therefore no trigger file, and the analyzer does no verification.
+ `DesignTimeBuild` alone doesn't identify the IDE: tools that load projects with `MSBuildWorkspace`, such as `dotnet format`, also set it to `true`, and run analyzers. Visual Studio also sets `BuildingInsideVisualStudio` to `true`, for design-time builds as well as for builds, and `dotnet format` doesn't set it. Both properties are therefore necessary: the first one excludes builds, the second one excludes such tools. An IDE that doesn't set `BuildingInsideVisualStudio` does no verification in the background. The condition doesn't use environment variables set by Visual Studio, such as `VSAPPIDDIR`, since a tool started from a terminal of Visual Studio inherits them.
+ The user can disable the verification in the background by setting the `CawdBackgroundVerify` property to `false` in the project. It is enabled by default.
+ Additional files are inputs of the C# compiler for MSBuild. Without the condition, each verification in the background would cause the next build to compile the project again.

The item is added by a target, rather than declared directly in the project, because of the up-to-date check of Visual Studio. This check uses the additional files of the project as Visual Studio evaluates it, with `DesignTimeBuild` set to `true`, whatever the condition. If the item was declared directly, the project would never be up to date when the trigger file doesn't exist, or is newer than the outputs of the project. An item added by a target is not part of the evaluation, and Visual Studio still gives it to Roslyn.

The trigger file doesn't have to exist when the project is loaded: the analyzer is called when the CAWD compiler creates it, and each time it is written.

### Opening a Pipe

The analyzer uses the same default values as the builder for the options of the compiler (see the [CAWD builder Command Line Arguments section][cawd-builder-arguments-spec]):
+ If `csharpv_compiler_pipe_count` is absent, empty, or is not an integer, the number of pipes is `DefaultPipeCount`.
+ If `csharpv_compiler_thread_count` or `csharpv_compiler_timeout` is absent, empty, or is not an integer, its value is `0`, so that the corresponding option is not given to the compiler.

Unlike the builder, the analyzer doesn't report an error if a value is empty or is not an integer. Integers are parsed with the invariant culture, and are passed unchanged to `StartCompiler`.

To look for a pipe, if the number of pipes is less than 1 or greater than `MaxPipeCount`, the analyzer uses `DefaultPipeCount` instead, as the builder and the compiler do. The CAWD compiler might be already running with a different number of pipes. In that case, either some pipes will never be available, or the analyzer will never test them. This limitation is by design.

The analyzer tries to open each pipe in sequence, from index 0, calling the `GetPipeName` method of the CAWD interface to get the name of the n-th pipe. Each pipe is opened with `PipeDirection.InOut` and the `PipeOptions.Asynchronous` option, with no wait: a pipe that doesn't exist, or whose single instance is connected to another client, can't be opened. If no pipe could be opened, the analyzer waits for a short delay, such as 100 milliseconds, and tries again from index 0, until the LookingForPipe timeout.

Unlike the builder, the analyzer doesn't use the `PipeOptions.CurrentUserOnly` option, which is not available in .NET Standard 2.0. The CAWD compiler creates its pipes with this option, so only clients of the same user can connect to them. The analyzer itself doesn't check that the compiler is run by the same user.

Unlike the builder, the analyzer doesn't distinguish a compiler that is not running from a compiler whose pipes are all used by other clients: in both cases the timeout applies.

### Sending the Request

In the SendingRequest state, the analyzer writes the frame of the request to the pipe in blocks of at most `PipeSize` bytes, in order. Each block is written asynchronously, and while the write is pending the analyzer checks for a cancellation at the same interval as when it reads a notification (see [Cancellation](#cancellation)).

A block is written as soon as it fits in the buffer of the pipe. The CAWD compiler reads only the header of the request until one of its compilation threads grabs the request (see the [CAWD compiler Client Side section][cawd-compiler-client-side-spec]). A request that fits within `PipeSize` is therefore written at once, and the writes of a larger request are not complete until a compilation thread reads it. Apart from a cancellation, there is no time limit, as in the CAWD builder.

A CAWD compiler that uses version 1.0 of the CAWD interface drops a request larger than `PipeSize` as invalid, and closes the pipe without sending `Rejected` (see the [CAWD interface Frames section][cawd-interface-frames-spec]). Writing then fails, or the pipe is closed in WaitingForReceived, and the analyzer goes to Idle rather than Stop: smaller requests can still be verified.

### Receiving the Result

In the ReceivingResult state, the analyzer reads the frame of the verification result from the pipe (see the [CAWD interface Frames section][cawd-interface-frames-spec]): first the `FrameHeaderSize` bytes of the length, decoded with `TryGetFrameLength` with `isRequest` set to `false`, then the `N` bytes of the content.

The frame can be larger than `PipeSize`, and arrive in several parts. The analyzer reads the parts as they arrive. It grows its buffer as the bytes arrive, starting with at most `PipeSize` bytes and doubling its size each time it is full, without exceeding the size of the frame, rather than allocating the whole frame before reading, so that a corrupted length doesn't cause a large allocation.

Each read, of the length or of the content, waits for at most `TransferTimeout` seconds, counted from the `Ready` notification for the first read, and from the previous part for the others. The CAWD compiler sends the `Ready` notification together with the beginning of the frame, and gives up if the analyzer doesn't read the rest for `TransferTimeout` seconds: if no byte arrives in that time, the compiler was interrupted.

In the GotResult state, the analyzer converts the complete frame with `ToVerificationResult`.

The result is discarded if:
+ The pipe is closed before the frame is complete, reading it fails, or no byte arrives for `TransferTimeout` seconds.
+ `TryGetFrameLength` returns `false`, or `ToVerificationResult` throws `InvalidDataException`.
+ The result doesn't match the current project. It matches if its `CompilationId` is the compilation ID that was sent, and the verified project is still the last project for which there was activity.
+ The `Status` is neither `Verified`, `VerificationErrors` nor `Unsupported`. This includes a value that the analyzer doesn't know, such as a value added by a later minor version of the CAWD interface.

When a result is discarded, the errors already stored are kept. Otherwise, the errors of the result replace those of the project, even if there are none. In all cases, the analyzer then disconnects the pipe and goes to Idle or Active, as specified in [Verification Life Cycle](#verification-life-cycle).

### Matching Locations

An error is stored with the syntax tree that was sent for its file. To match its location with the current text, the analyzer gets the changes between this syntax tree and the current syntax tree with the same `FilePath`, by calling the `SyntaxTree.GetChanges` method of the current syntax tree:
+ If there is no such syntax tree, the error is not reported.
+ If a change intersects the span of the error (`TextSpan.IntersectsWith`), the text has changed and the error is not reported.
+ Otherwise the text has not changed, and the span is shifted by the changes that precede it.

In the states where errors in text that is changing are removed (see [Verification Life Cycle](#verification-life-cycle)), an error that is not reported is also removed, so that it is not reported again if the user undoes the change.

Only the location of the error is matched: a change at one of its related locations doesn't remove the error.

### Reporting

The library doesn't create instances of `Diagnostic`. An analyzer must declare the identifiers of its diagnostics in advance, so the calling analyzer reports every error with an identifier of its own (`CSV3000` for the C#V analyzer), with the `Id` and the `Message` of the error in the message of the diagnostic. The severity is that of the diagnostic of the calling analyzer, whether the `Severity` of the error is `Error` or `Warning`.

The diagnostics of the verification result are handled as follows:
+ Diagnostics with the `Info` or `Hidden` severity are ignored, as in the builder.
+ Diagnostics with the `Error` or `Warning` severity are errors, whatever the status, `Verified`, `VerificationErrors` or `Unsupported`.
+ Diagnostics whose `Location` has an empty `FilePath`, or a `FilePath` that is not that of a syntax tree, are ignored in this version: per-file actions can't report a diagnostic with no location, and compilation-end actions don't run during normal background analysis.

For each related location of an error, ` Related: {RelatedMessage}` is appended to the message, in order, where `{RelatedMessage}` is the `Message` of the related location. Unlike the builder, the analyzer doesn't include the position in the message. If the related location can be matched, as specified in [Matching Locations](#matching-locations), it is also one of the additional locations. Otherwise, for example because the text has changed, it is not, but its message is kept.

The library makes no distinction between generated code and other code. Informative: whether errors located in generated code are shown to the user depends on the calling analyzer, with `ConfigureGeneratedCodeAnalysis`. With `GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics`, they are reported, as in the builder.

`UnverifiedSymbols`, `TrustedAssemblies` and `IsTruncated` are ignored in this version. The CAWD compiler truncates the result only for a client that uses version 1.0 of the CAWD interface (see the [CAWD interface GetVerificationResultBytes section][cawd-interface-get-verification-result-bytes-spec]), and the analyzer always receives the complete result.

## Limitations

This section lists limitations of this version that are expected to be removed in a future version.

### Changes Other Than the Source Text

There is activity only if the source text of a project has changed (see [Verification Life Cycle](#verification-life-cycle)). Other changes can modify the result of a verification, but don't start one. They include:
+ A change of the references, such as a new version of a package, whose contracts may be different.
+ A change of the parse or compilation options, such as the language version, the preprocessor symbols, or the default context of integer arithmetic.

Until the user edits the source of the project, the errors presented are those of the previous verification.

### Several Projects

Only the last project for which there was activity is verified (see [Verification Life Cycle](#verification-life-cycle)). If there is activity for several projects before a verification starts, the others are not verified until there is activity for them again. Activity includes the first call to the analyzer for a project, even if the user doesn't edit it. In particular:
+ When a solution is loaded, if the analyzer is called for several projects before a verification starts, only the last of them is verified.
+ In a project file with several target frameworks, which counts as several projects, only the last one for which the analyzer is called is verified.
+ If there is activity for another project while a project is being verified, for example because the user opens one of its files for the first time, the result of the verification is discarded (see [Receiving the Result](#receiving-the-result)), and the project is not verified again until there is activity for it.

The errors already stored for a project that is not verified are kept, unless their text changes.

[verification-spec]: https://github.com/C-Sharp-V/Verification/blob/master/Doc/CSharpV-Verification-Specifications.md
[cawd-builder-arguments-spec]: https://github.com/C-Sharp-V/CawdBuilder/blob/master/Doc/CSharpV-CAWD-Builder-Specifications.md#command-line-arguments
[cawd-interface-frames-spec]: https://github.com/C-Sharp-V/CawdInterface/blob/master/Doc/CSharpV-CAWD-Interface-Specifications.md#frames
[cawd-interface-get-verification-result-bytes-spec]: https://github.com/C-Sharp-V/CawdInterface/blob/master/Doc/CSharpV-CAWD-Interface-Specifications.md#getverificationresultbytes
[cawd-compiler-client-side-spec]: https://github.com/C-Sharp-V/CawdCompiler/blob/master/Doc/CSharpV-CAWD-Compiler-Specifications.md#client-side
[cawd-builder-code-base-spec]: https://github.com/C-Sharp-V/CawdBuilder/blob/master/Doc/CSharpV-CAWD-Builder-Specifications.md#code-base
