namespace CSharpV.Cawd.Analyzer;

using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Linq;
using CSharpV.Cawd.Interface;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

/// <summary>
/// Reads the information about a project that Roslyn gives to the calling analyzer.
/// </summary>
internal static class ProjectReader
{
    private const string TriggerFileName = "cawd.trigger";
    private const string PropertyPrefix = "build_property.";

    /// <summary>
    /// Reads the information about a project, if it can be verified.
    /// </summary>
    /// <param name="compilation">The compilation.</param>
    /// <param name="options">The options of the analyzer.</param>
    /// <param name="input">The information about the project when the method returns <see langword="true"/>; otherwise, <see langword="null"/>.</param>
    /// <returns><see langword="true"/> if the project can be verified; otherwise, <see langword="false"/>.</returns>
    public static bool TryRead(Compilation compilation, AnalyzerOptions options, [NotNullWhen(true)] out ProjectInput? input)
    {
        AnalyzerConfigOptions GlobalOptions = options.AnalyzerConfigOptionsProvider.GlobalOptions;
        string CompilerPath = ReadProperty(GlobalOptions, "CawdCompilerPath");
        string ProjectPath = ReadProperty(GlobalOptions, "MSBuildProjectFullPath");
        string IntermediateOutputPath = ReadProperty(GlobalOptions, "IntermediateOutputPath");
        string TriggerPath = options.AdditionalFiles.Select(p => p.Path).FirstOrDefault(IsTriggerPath) ?? string.Empty;

        input = null;

        if (compilation is not CSharpCompilation VerifiedCompilation ||
            CompilerPath.Length == 0 ||
            ProjectPath.Length == 0 ||
            IntermediateOutputPath.Length == 0 ||
            TriggerPath.Length == 0 ||
            !compilation.References.All(IsAssemblyWithPath))
        {
            return false;
        }

        ProjectKey Key = new() { ProjectPath = ProjectPath, IntermediateOutputPath = IntermediateOutputPath };

        CompilerSettings Settings = new()
        {
            CompilerPath = CompilerPath,
            PipeCount = ReadInteger(GlobalOptions, "csharpv_compiler_pipe_count", Constants.DefaultPipeCount),
            ThreadCount = ReadInteger(GlobalOptions, "csharpv_compiler_thread_count", defaultValue: 0),
            InactivityTimeout = ReadInteger(GlobalOptions, "csharpv_compiler_timeout", defaultValue: 0),
        };

        input = new ProjectInput(Key, Settings, TriggerPath, VerifiedCompilation);
        return true;
    }

    private static bool IsTriggerPath(string path)
        => string.Equals(Path.GetFileName(path), TriggerFileName, StringComparison.Ordinal);

    private static bool IsAssemblyWithPath(MetadataReference reference)
        => reference is PortableExecutableReference { FilePath.Length: > 0 };

    private static string ReadProperty(AnalyzerConfigOptions options, string name)
        => options.TryGetValue($"{PropertyPrefix}{name}", out string? Value) ? Value : string.Empty;

    private static int ReadInteger(AnalyzerConfigOptions options, string name, int defaultValue)
        => int.TryParse(ReadProperty(options, name), NumberStyles.Integer, CultureInfo.InvariantCulture, out int Value) ? Value : defaultValue;
}
