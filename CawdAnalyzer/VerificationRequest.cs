namespace CSharpV.Cawd.Analyzer;

using System.Collections.Immutable;
using System.Diagnostics;
using Microsoft.CodeAnalysis;

/// <summary>
/// Represents a request prepared for the CAWD compiler.
/// </summary>
/// <param name="Key">The identification of the project.</param>
/// <param name="Settings">The path and options of the compiler.</param>
/// <param name="CompilationId">The compilation ID.</param>
/// <param name="Frame">The complete frame to send.</param>
/// <param name="Trees">The syntax trees sent in the request.</param>
[DebuggerDisplay("{Key.ProjectPath,nq}")]
internal sealed record VerificationRequest(ProjectKey Key, CompilerSettings Settings, long CompilationId, byte[] Frame, ImmutableArray<SyntaxTree> Trees);
