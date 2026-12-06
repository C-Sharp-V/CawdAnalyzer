namespace CSharpV.Cawd.Analyzer;

using System;
using System.Threading;
using CSharpV.Cawd.Interface;

/// <content>
/// Contains the life cycle, executed by the worker thread.
/// </content>
internal sealed partial class AnalyzerSession
{
    // The failures of the pipe are handled in each state: any other exception is unexpected.
    private void Run()
    {
        try
        {
            SessionState NextState;

            do
            {
                ProjectInput Input = WaitForInactivity();
                NextState = Verify(Input);
                EndVerification(NextState);
            }
            while (NextState != SessionState.Stop);
        }
        catch (Exception)
        {
            EndVerification(SessionState.Stop);
        }
    }

    private ProjectInput WaitForInactivity()
    {
        lock (Lock)
        {
            while (true)
            {
                TimeSpan Remaining = host.InactivityTimeout - ActivityWatch.Elapsed;

                // In the Idle state, the last input has been released.
                if (LastInput is null)
                {
                    _ = Monitor.Wait(Lock);
                }

                // Stryker disable once Equality : > and >= differ only when the elapsed time equals the timeout to the tick, which no test can arrange.
                else if (Remaining > TimeSpan.Zero)
                {
                    _ = Monitor.Wait(Lock, Remaining);
                }
                else
                {
                    CurrentState = SessionState.Inactive;
                    StartActivityCount = ActivityCount;
                    return LastInput;
                }
            }
        }
    }

    // Activity during the verification is not lost: the code is verified again once the user is inactive.
    private void EndVerification(SessionState nextState)
    {
        lock (Lock)
        {
            if (nextState == SessionState.Stop)
            {
                CurrentState = SessionState.Stop;
                EntryTable.Clear();
                LastInput = null;
            }
            else if (ActivityCount > StartActivityCount)
            {
                CurrentState = SessionState.Active;
                ActivityWatch.Restart();
            }
            else
            {
                CurrentState = SessionState.Idle;
            }
        }
    }

    // Returns Idle or Stop. The pipe is closed before the state changes.
    private SessionState Verify(ProjectInput input)
    {
        byte[] Data = Serializer.SerializeCodeBase(CodeBaseFactory.Create(input));
        ReleaseCompilation(input);

        // The size is checked before the frame is created, since GetBufferBlockBytes throws for a frame larger than MaxFrameSize.
        if ((long)Constants.RequestHeaderSize + Data.Length > host.MaxFrameSize)
        {
            RemoveErrors(input.Key);
            return SessionState.Idle;
        }

        VerificationRequest Request = CreateRequest(input, Data);

        if (!host.IsCompilerRunning())
            host.StartCompiler(Request.Settings);

        EnterState(SessionState.LookingForPipe);
        using PipeConnection? Connection = FindPipe(Request.Settings.EffectivePipeCount);

        return Connection is not null
            ? Exchange(Connection, Request)
            : SessionState.Idle;
    }

    private static VerificationRequest CreateRequest(ProjectInput input, byte[] data)
    {
        long CompilationId = CompilationIdProvider.GetCompilationId(input.Key.ProjectPath, input.Key.IntermediateOutputPath, ClientName);
        byte[] Frame = DataExchange.GetBufferBlockBytes(BufferBlock.Default with { CompilationId = CompilationId, Data = data });

        return new VerificationRequest(input.Key, input.Settings, CompilationId, Frame, input.Compilation.SyntaxTrees);
    }

    // If there was activity since the verification started, the last input is a more recent one and is kept.
    private void ReleaseCompilation(ProjectInput input)
    {
        lock (Lock)
            if (ReferenceEquals(LastInput, input))
                LastInput = null;
    }

    private void RemoveErrors(ProjectKey key)
    {
        lock (Lock)
            EntryTable[key].Errors = [];
    }

    private void EnterState(SessionState state)
    {
        lock (Lock)
            CurrentState = state;
    }
}
