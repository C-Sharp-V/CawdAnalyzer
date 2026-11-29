namespace CSharpV.Cawd.Analyzer.Test;

using System;
using System.IO;
using System.Linq;
using CSharpV.Cawd.Interface;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

[TestFixture]
internal sealed class CodeBaseFactoryTests
{
    [Test]
    public void TestProjectData()
    {
        CSharpCompilation Compilation = Sample.CreateCompilation(Sample.ParseTree(Sample.SourceText), Sample.ParseTree(Sample.OtherSourceText, Sample.OtherSourcePath));

        CodeBase Result = Create(Compilation);
        ProjectData Project = Result.Projects.Single();

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.TriggerFilePath, Is.EqualTo(Sample.TriggerPath));
        Assert.That(Result.SymbolIds, Is.Empty);
        Assert.That(Project.ProjectFilePath, Is.EqualTo(Sample.ProjectPath));
        Assert.That(Project.AssemblyName, Is.EqualTo(Sample.AssemblyName));
        Assert.That(Project.ProjectReferences, Is.Empty);
        Assert.That(Project.SourceFiles.Select(p => p.FilePath), Is.EqualTo([Sample.SourcePath, Sample.OtherSourcePath]));
        Assert.That(Project.SourceFiles.Select(p => p.Text), Is.EqualTo([Sample.SourceText, Sample.OtherSourceText]));
        Assert.That(Project.SourceFiles[0].Checksum, Is.EqualTo(SourceFile.ComputeChecksum(Sample.SourceText)));
        Assert.That(Project.MetadataReferences.Single().FilePath, Is.EqualTo(typeof(object).Assembly.Location));
    }

    [Test]
    public void TestOptions()
    {
        const string Symbol = "SYMBOL";

        CSharpParseOptions ParseOptions = new(LanguageVersion.CSharp12, DocumentationMode.Diagnose, preprocessorSymbols: [Symbol]);
        CSharpCompilationOptions CompilationOptions = new(OutputKind.ConsoleApplication, allowUnsafe: true, checkOverflow: true, platform: Platform.X64, nullableContextOptions: NullableContextOptions.Enable);
        CSharpCompilation Compilation = CSharpCompilation.Create(null, [CSharpSyntaxTree.ParseText(Sample.SourceText, ParseOptions)], options: CompilationOptions);

        ProjectData Project = Create(Compilation).Projects.Single();

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Project.AssemblyName, Is.Empty);
        Assert.That(Project.ParseOptions.LanguageVersion, Is.EqualTo(LanguageVersion.CSharp12));
        Assert.That(Project.ParseOptions.DocumentationMode, Is.EqualTo(DocumentationMode.Diagnose));
        Assert.That(Project.ParseOptions.PreprocessorSymbols, Is.EqualTo([Symbol]));
        Assert.That(Project.CompilationOptions.OutputKind, Is.EqualTo(OutputKind.ConsoleApplication));
        Assert.That(Project.CompilationOptions.AllowUnsafe, Is.True);
        Assert.That(Project.CompilationOptions.CheckOverflow, Is.True);
        Assert.That(Project.CompilationOptions.Platform, Is.EqualTo(Platform.X64));
        Assert.That(Project.CompilationOptions.NullableContextOptions, Is.EqualTo(NullableContextOptions.Enable));
    }

    [Test]
    public void TestNoSource()
    {
        ProjectData Project = Create(Sample.CreateCompilation()).Projects.Single();

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Project.SourceFiles, Is.Empty);
        Assert.That(Project.ParseOptions.LanguageVersion, Is.EqualTo(CSharpParseOptions.Default.LanguageVersion));
    }

    [Test]
    public void TestReferenceWithNoPath()
    {
        byte[] Image = File.ReadAllBytes(typeof(object).Assembly.Location);
        CSharpCompilation Compilation = CSharpCompilation.Create(Sample.AssemblyName, references: [MetadataReference.CreateFromImage(Image)]);

        ProjectData Project = Create(Compilation).Projects.Single();

        Assert.That(Project.MetadataReferences.Single().FilePath, Is.Empty);
    }

    [Test]
    public void TestSavedFile()
    {
        string FilePath = CreateFile(Sample.SourceText);

        try
        {
            SourceFile Saved = Create(Sample.CreateCompilation(Sample.ParseTree(Sample.SourceText, FilePath))).Projects[0].SourceFiles.Single();
            SourceFile Edited = Create(Sample.CreateCompilation(Sample.ParseTree(Sample.OtherSourceText, FilePath))).Projects[0].SourceFiles.Single();

            using IDisposable Scope = Assert.EnterMultipleScope();
            Assert.That(Saved.Text, Is.Null);
            Assert.That(Saved.Checksum, Is.EqualTo(SourceFile.ComputeChecksum(Sample.SourceText)));
            Assert.That(Edited.Text, Is.EqualTo(Sample.OtherSourceText));
            Assert.That(Edited.Checksum, Is.EqualTo(SourceFile.ComputeChecksum(Sample.OtherSourceText)));
        }
        finally
        {
            File.Delete(FilePath);
        }
    }

    [Test]
    public void TestLockedFile()
    {
        string FilePath = CreateFile(Sample.SourceText);

        try
        {
            using FileStream Lock = new(FilePath, FileMode.Open, FileAccess.Read, FileShare.None);
            SourceFile Locked = Create(Sample.CreateCompilation(Sample.ParseTree(Sample.SourceText, FilePath))).Projects[0].SourceFiles.Single();

            Assert.That(Locked.Text, Is.EqualTo(Sample.SourceText));
        }
        finally
        {
            File.Delete(FilePath);
        }
    }

    // A file that another application has opened for writing, such as an editor, can be read.
    [Test]
    public void TestSharedFile()
    {
        string FilePath = CreateFile(Sample.SourceText);

        try
        {
            using FileStream Writer = new(FilePath, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete);
            SourceFile Shared = Create(Sample.CreateCompilation(Sample.ParseTree(Sample.SourceText, FilePath))).Projects[0].SourceFiles.Single();

            Assert.That(Shared.Text, Is.Null);
        }
        finally
        {
            File.Delete(FilePath);
        }
    }

    // A relative path is not the path of a file, even if a file with this path exists in the current directory.
    [Test]
    public void TestExistingRelativePath()
    {
        string RelativePath = $"CawdAnalyzer.Test-{Guid.NewGuid():N}.cs";
        File.WriteAllText(RelativePath, Sample.SourceText);

        try
        {
            SourceFile Result = Create(Sample.CreateCompilation(Sample.ParseTree(Sample.SourceText, RelativePath))).Projects[0].SourceFiles.Single();

            Assert.That(Result.Text, Is.EqualTo(Sample.SourceText));
        }
        finally
        {
            File.Delete(RelativePath);
        }
    }

    [TestCase("")]
    [TestCase("Class1.cs")]
    public void TestPathNotRooted(string path)
    {
        SourceFile Result = Create(Sample.CreateCompilation(Sample.ParseTree(Sample.SourceText, path))).Projects[0].SourceFiles.Single();

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.FilePath, Is.EqualTo(path));
        Assert.That(Result.Text, Is.EqualTo(Sample.SourceText));
    }

    private static string CreateFile(string text)
    {
        string FilePath = Path.Combine(Path.GetTempPath(), $"CawdAnalyzer.Test-{Guid.NewGuid():N}.cs");
        File.WriteAllText(FilePath, text);
        return FilePath;
    }

    private static CodeBase Create(CSharpCompilation compilation)
        => CodeBaseFactory.Create(new ProjectInput(Sample.Key, CompilerSettings.Empty, Sample.TriggerPath, compilation));
}
