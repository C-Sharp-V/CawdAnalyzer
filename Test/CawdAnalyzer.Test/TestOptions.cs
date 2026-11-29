namespace CSharpV.Cawd.Analyzer.Test;

using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

internal static class TestOptions
{
    public static Dictionary<string, string> CreateTable(string projectPath = Sample.ProjectPath)
        => new()
        {
            ["build_property.CawdCompilerPath"] = Sample.CompilerPath,
            ["build_property.MSBuildProjectFullPath"] = projectPath,
            ["build_property.IntermediateOutputPath"] = Sample.IntermediateOutputPath,
            ["build_property.csharpv_compiler_pipe_count"] = "1",
        };

    public static AnalyzerOptions Create(Dictionary<string, string>? propertyTable, params IEnumerable<string> additionalPaths)
        => new([.. additionalPaths.Select(p => (AdditionalText)new TestAdditionalText(p))], new TestConfigOptionsProvider(propertyTable));

    public static AnalyzerOptions CreateDefault(string projectPath = Sample.ProjectPath)
        => Create(CreateTable(projectPath), Sample.TriggerPath);
}
