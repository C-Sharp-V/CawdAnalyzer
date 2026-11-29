namespace CSharpV.Cawd.Analyzer;

using System.Diagnostics;
using Microsoft.CodeAnalysis.CSharp;

/// <summary>
/// Represents a project that can be verified, as given by Roslyn in a call to the analyzer.
/// </summary>
/// <param name="Key">The identification of the project.</param>
/// <param name="Settings">The path and options of the compiler.</param>
/// <param name="TriggerPath">The path of the trigger file.</param>
/// <param name="Compilation">The compilation.</param>
[DebuggerDisplay("{Key.ProjectPath,nq}")]
internal sealed record ProjectInput(ProjectKey Key, CompilerSettings Settings, string TriggerPath, CSharpCompilation Compilation);
