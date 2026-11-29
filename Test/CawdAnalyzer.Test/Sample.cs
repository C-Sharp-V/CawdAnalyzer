namespace CSharpV.Cawd.Analyzer.Test;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using CSharpV.Cawd.Interface;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;

internal static class Sample
{
    public const string CompilerPath = @"C:\Compiler\CawdCompiler.exe";
    public const string ProjectPath = @"C:\Project\Test.csproj";
    public const string OtherProjectPath = @"C:\Other\Other.csproj";
    public const string IntermediateOutputPath = @"obj\x64\Debug\net10.0\";
    public const string TriggerPath = @"C:\Project\obj\x64\Debug\net10.0\cawd.trigger";
    public const string AssemblyName = "Test";
    public const string SourcePath = @"C:\Project\Missing\Class1.cs";
    public const string OtherSourcePath = @"C:\Project\Missing\Class2.cs";
    public const string SourceText = "namespace Test;\n\npublic class Class1\n{\n    public int First;\n\n    public int Second;\n}\n";
    public const string OtherSourceText = "namespace Test;\n\npublic class Class2\n{\n    public int Third;\n}\n";
    public const string ErrorId = "CAWD9001";
    public const string ErrorMessage = "A postcondition might not hold.";

    public static TimeSpan WaitTimeout { get; } = TimeSpan.FromSeconds(10);

    public static ProjectKey Key { get; } = new() { ProjectPath = ProjectPath, IntermediateOutputPath = IntermediateOutputPath };

    public static T CreateNull<T>()
        where T : class
        => null!;

    public static SyntaxTree ParseTree(string text, string path = SourcePath)
        => CSharpSyntaxTree.ParseText(text, path: path);

    public static CSharpCompilation CreateCompilation(params IEnumerable<SyntaxTree> trees)
        => CSharpCompilation.Create(AssemblyName, trees, [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)], new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

    public static SourceSpan CreateSpan(string text, string word, string path = SourcePath)
        => SourceSpan.Empty with { FilePath = path, Span = new TextSpan(text.IndexOf(word, StringComparison.Ordinal), word.Length) };

    public static VerificationDiagnostic CreateDiagnostic(SourceSpan span)
        => VerificationDiagnostic.Empty with { Id = ErrorId, Severity = DiagnosticSeverity.Error, Message = ErrorMessage, Location = span };

    public static VerificationResult CreateResult(params IEnumerable<VerificationDiagnostic> diagnostics)
        => VerificationResult.Empty with { Status = VerificationStatus.VerificationErrors, Diagnostics = [.. diagnostics] };

    public static string GetText(Location location)
        => location.SourceTree is SyntaxTree Tree ? Tree.GetText().ToString(location.SourceSpan) : string.Empty;

    public static ImmutableArray<string> GetTexts(IEnumerable<VerificationError> errors)
        => [.. errors.Select(p => GetText(p.Location))];

    public static string GetHash(SyntaxTree tree)
        => Convert.ToBase64String([.. tree.GetText().GetContentHash()]);

    public static string CreateText(int commentLength)
        => $"// {new string('x', commentLength)}";

    // The length of the frame of the request that verifies a text.
    public static int GetFrameLength(string text)
    {
        ProjectInput Input = new(Key, CompilerSettings.Empty, TriggerPath, CreateCompilation(ParseTree(text)));
        byte[] Data = Serializer.SerializeCodeBase(CodeBaseFactory.Create(Input));

        return DataExchange.GetBufferBlockBytes(BufferBlock.Default with { Data = Data }).Length;
    }

    public static bool WaitFor(Func<bool> condition)
        => SpinWait.SpinUntil(condition, WaitTimeout);
}
