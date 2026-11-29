namespace CSharpV.Cawd.Analyzer;

using System;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using CSharpV.Cawd.Interface;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;

/// <summary>
/// Creates the code base to verify from a compilation.
/// </summary>
internal static class CodeBaseFactory
{
    /// <summary>
    /// Creates the code base of a single project.
    /// </summary>
    /// <param name="input">The project.</param>
    /// <returns>The code base.</returns>
    public static CodeBase Create(ProjectInput input)
    {
        CSharpCompilation Compilation = input.Compilation;

        ProjectData Project = new()
        {
            ProjectFilePath = input.Key.ProjectPath,
            AssemblyName = Compilation.AssemblyName ?? string.Empty,
            SourceFiles = [.. Compilation.SyntaxTrees.Select(ToSourceFile)],
            MetadataReferences = [.. Compilation.References.OfType<PortableExecutableReference>().Select(ToMetadataReference)],
            ProjectReferences = [],
            ParseOptions = ToParseOptions(Compilation),
            CompilationOptions = ToCompilationOptions(Compilation.Options),
        };

        return new CodeBase
        {
            TriggerFilePath = input.TriggerPath,
            Projects = [Project],
            SymbolIds = [],
        };
    }

    // The CAWD compiler reads a saved file from disk, and checks that its content has not changed.
    private static SourceFile ToSourceFile(SyntaxTree tree)
    {
        string Text = tree.GetText().ToString();
        byte[] Checksum = SourceFile.ComputeChecksum(Text);
        bool IsSaved = TryReadText(tree.FilePath, out string? SavedText) && SourceFile.ComputeChecksum(SavedText).SequenceEqual(Checksum);

        return new SourceFile
        {
            FilePath = tree.FilePath,
            Text = IsSaved ? null : Text,
            Checksum = Checksum,
        };
    }

    // The file is decoded as the CAWD engine decodes it: from a stream, with no encoding given, so that both obtain the same text.
    private static bool TryReadText(string filePath, [NotNullWhen(true)] out string? text)
    {
        text = null;

        try
        {
            if (!Path.IsPathRooted(filePath) || !File.Exists(filePath))
                return false;

            using FileStream Stream = new(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            text = SourceText.From(Stream).ToString();
            return true;
        }
        catch (Exception args) when (args is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }

    private static MetadataReferenceData ToMetadataReference(PortableExecutableReference reference)
        => new()
        {
            FilePath = reference.FilePath ?? string.Empty,
            Aliases = reference.Properties.Aliases,
            EmbedInteropTypes = reference.Properties.EmbedInteropTypes,
        };

    // The parse options are the same for all syntax trees.
    private static ParseOptionsData ToParseOptions(CSharpCompilation compilation)
    {
        CSharpParseOptions Options = compilation.SyntaxTrees.Select(p => p.Options).OfType<CSharpParseOptions>().FirstOrDefault() ?? CSharpParseOptions.Default;

        return new ParseOptionsData
        {
            LanguageVersion = Options.LanguageVersion,
            PreprocessorSymbols = [.. Options.PreprocessorSymbolNames],
            DocumentationMode = Options.DocumentationMode,
            Features = Options.Features.ToImmutableDictionary(),
        };
    }

    private static CompilationOptionsData ToCompilationOptions(CSharpCompilationOptions options)
        => new()
        {
            OutputKind = options.OutputKind,
            NullableContextOptions = options.NullableContextOptions,
            AllowUnsafe = options.AllowUnsafe,
            CheckOverflow = options.CheckOverflow,
            Platform = options.Platform,
            GeneralDiagnosticOption = options.GeneralDiagnosticOption,
            SpecificDiagnosticOptions = options.SpecificDiagnosticOptions,
        };
}
