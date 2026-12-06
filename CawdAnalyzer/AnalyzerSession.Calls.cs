namespace CSharpV.Cawd.Analyzer;

using System;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;

/// <content>
/// Contains the operations called by the calling analyzer.
/// </content>
internal sealed partial class AnalyzerSession
{
    /// <summary>
    /// Records a call for a project, and checks whether there is activity.
    /// </summary>
    /// <param name="input">The project.</param>
    /// <returns><see langword="true"/> if the call is recorded; <see langword="false"/> if the state is <see cref="SessionState.Stop"/>.</returns>
    public bool TryRecordCall(ProjectInput input)
    {
        string Fingerprint = GetFingerprint(input.Compilation);

        lock (Lock)
        {
            if (CurrentState == SessionState.Stop)
                return false;

            if (!EntryTable.TryGetValue(input.Key, out ProjectEntry? Entry))
            {
                Entry = new ProjectEntry();
                EntryTable.Add(input.Key, Entry);
            }

            if (!string.Equals(Entry.Fingerprint, Fingerprint, StringComparison.Ordinal))
            {
                Entry.Fingerprint = Fingerprint;
                RecordActivity(input, Entry);
            }

            StartWorkerThread();
            return true;
        }
    }

    /// <summary>
    /// Gets the errors of a project located in a syntax tree.
    /// </summary>
    /// <param name="key">The identification of the project.</param>
    /// <param name="compilation">The compilation with the current text.</param>
    /// <param name="syntaxTree">The syntax tree.</param>
    /// <returns>The errors.</returns>
    public ImmutableArray<VerificationError> GetErrors(ProjectKey key, Compilation compilation, SyntaxTree syntaxTree)
    {
        ImmutableArray<VerificationError>.Builder Builder = ImmutableArray.CreateBuilder<VerificationError>();

        foreach (StoredError Error in GetStoredErrors(key))
        {
            if (string.Equals(Error.Location.Tree.FilePath, syntaxTree.FilePath, StringComparison.Ordinal) &&
                LocationMatcher.TryMatch(Error.Location, syntaxTree, out Location MatchedLocation))
            {
                Builder.Add(new VerificationError
                {
                    Id = Error.Id,
                    Severity = Error.Severity,
                    Message = Error.Message,
                    Location = MatchedLocation,
                    AdditionalLocations = GetAdditionalLocations(Error, compilation),
                });
            }
        }

        return Builder.ToImmutable();
    }

    private static ImmutableArray<Location> GetAdditionalLocations(StoredError error, Compilation compilation)
    {
        ImmutableArray<Location>.Builder Builder = ImmutableArray.CreateBuilder<Location>();

        foreach (StoredLocation Related in error.RelatedLocations)
            if (LocationMatcher.TryMatch(Related, compilation, out Location MatchedLocation))
                Builder.Add(MatchedLocation);

        return Builder.ToImmutable();
    }

    private static string GetFingerprint(Compilation compilation)
        => string.Join("\n", compilation.SyntaxTrees.Select(p => $"{p.FilePath}|{Convert.ToBase64String([.. p.GetText().GetContentHash()])}"));

    private ImmutableArray<StoredError> GetStoredErrors(ProjectKey key)
    {
        lock (Lock)
            return EntryTable.TryGetValue(key, out ProjectEntry? Entry) ? Entry.Errors : [];
    }

    // The state changes here rather than in the worker thread, so that errors in text that is changing are removed from this call on.
    private void RecordActivity(ProjectInput input, ProjectEntry entry)
    {
        LastInput = input;
        LastKey = input.Key;
        ActivityCount++;
        ActivityWatch.Restart();

        if (CurrentState == SessionState.Idle)
            CurrentState = SessionState.Active;

        if (CurrentState is SessionState.Active or SessionState.LookingForPipe or SessionState.SendingRequest or SessionState.WaitingForReceived or SessionState.WaitingForVerification or SessionState.ReceivingResult)
            entry.Errors = RemoveChanged(entry.Errors, input.Compilation);

        Monitor.PulseAll(Lock);
    }

    private static ImmutableArray<StoredError> RemoveChanged(ImmutableArray<StoredError> errors, Compilation compilation)
        => errors.RemoveAll(p => !LocationMatcher.TryMatch(p.Location, compilation, out _));

    private void StartWorkerThread()
    {
        if (WorkerThread is null)
        {
            WorkerThread = new Thread(Run) { IsBackground = true, Name = "CAWD analyzer" };
            WorkerThread.Start();
        }
    }
}
