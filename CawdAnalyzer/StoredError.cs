namespace CSharpV.Cawd.Analyzer;

using System.Collections.Immutable;
using System.Diagnostics;
using Microsoft.CodeAnalysis;

/// <summary>
/// Represents an error of a verification result, with its locations in the syntax trees that were sent.
/// </summary>
/// <param name="Id">The identifier of the diagnostic.</param>
/// <param name="Severity">The severity of the diagnostic.</param>
/// <param name="Message">The message of the diagnostic and of its related locations.</param>
/// <param name="Location">The location of the diagnostic.</param>
/// <param name="RelatedLocations">The related locations that are in a syntax tree.</param>
[DebuggerDisplay("{Id,nq}: {Message,nq}")]
internal sealed record StoredError(string Id, DiagnosticSeverity Severity, string Message, StoredLocation Location, ImmutableArray<StoredLocation> RelatedLocations);
