namespace CSharpV.Cawd.Analyzer.Test;

using System;
using System.Collections.Generic;
using System.IO;
using CSharpV.Cawd.Interface;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

[TestFixture]
internal sealed class ProjectReaderTests
{
    [Test]
    public void TestRead()
    {
        CSharpCompilation Compilation = CreateCompilation();
        Dictionary<string, string> Table = TestOptions.CreateTable();
        Table["build_property.csharpv_compiler_pipe_count"] = "8";
        Table["build_property.csharpv_compiler_thread_count"] = "4";
        Table["build_property.csharpv_compiler_timeout"] = "180";

        bool IsRead = ProjectReader.TryRead(Compilation, TestOptions.Create(Table, @"C:\Project\Other.txt", Sample.TriggerPath), out ProjectInput? Input);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(IsRead, Is.True);
        Assert.That(Input?.Key, Is.EqualTo(Sample.Key));
        Assert.That(Input?.TriggerPath, Is.EqualTo(Sample.TriggerPath));
        Assert.That(Input?.Compilation, Is.SameAs(Compilation));
        Assert.That(Input?.Settings, Is.EqualTo(new CompilerSettings { CompilerPath = Sample.CompilerPath, PipeCount = 8, ThreadCount = 4, InactivityTimeout = 180 }));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("invalid")]
    public void TestDefaultOptions(string? value)
    {
        Dictionary<string, string> Table = TestOptions.CreateTable();
        _ = Table.Remove("build_property.csharpv_compiler_pipe_count");

        if (value is not null)
        {
            Table["build_property.csharpv_compiler_pipe_count"] = value;
            Table["build_property.csharpv_compiler_thread_count"] = value;
            Table["build_property.csharpv_compiler_timeout"] = value;
        }

        _ = ProjectReader.TryRead(CreateCompilation(), TestOptions.Create(Table, Sample.TriggerPath), out ProjectInput? Input);

        Assert.That(Input?.Settings, Is.EqualTo(new CompilerSettings { CompilerPath = Sample.CompilerPath, PipeCount = Constants.DefaultPipeCount, ThreadCount = 0, InactivityTimeout = 0 }));
    }

    [TestCase(0, Constants.DefaultPipeCount)]
    [TestCase(1, 1)]
    [TestCase(Constants.MaxPipeCount, Constants.MaxPipeCount)]
    [TestCase(Constants.MaxPipeCount + 1, Constants.DefaultPipeCount)]
    public void TestEffectivePipeCount(int pipeCount, int expected)
    {
        CompilerSettings Settings = CompilerSettings.Empty with { PipeCount = pipeCount };

        Assert.That(Settings.EffectivePipeCount, Is.EqualTo(expected));
    }

    [TestCase("CawdCompilerPath")]
    [TestCase("MSBuildProjectFullPath")]
    [TestCase("IntermediateOutputPath")]
    public void TestMissingProperty(string name)
    {
        Dictionary<string, string> AbsentTable = TestOptions.CreateTable();
        Dictionary<string, string> EmptyTable = TestOptions.CreateTable();
        _ = AbsentTable.Remove($"build_property.{name}");
        EmptyTable[$"build_property.{name}"] = string.Empty;

        bool IsReadIfAbsent = ProjectReader.TryRead(CreateCompilation(), TestOptions.Create(AbsentTable, Sample.TriggerPath), out ProjectInput? AbsentInput);
        bool IsReadIfEmpty = ProjectReader.TryRead(CreateCompilation(), TestOptions.Create(EmptyTable, Sample.TriggerPath), out ProjectInput? EmptyInput);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(IsReadIfAbsent, Is.False);
        Assert.That(AbsentInput, Is.Null);
        Assert.That(IsReadIfEmpty, Is.False);
        Assert.That(EmptyInput, Is.Null);
    }

    [Test]
    public void TestNoTriggerFile()
    {
        bool IsRead = ProjectReader.TryRead(CreateCompilation(), TestOptions.Create(TestOptions.CreateTable(), @"C:\Project\other.trigger"), out _);

        Assert.That(IsRead, Is.False);
    }

    [Test]
    public void TestCompilationReference()
    {
        CSharpCompilation Compilation = CreateCompilation().AddReferences(CreateCompilation().WithAssemblyName("Referenced").ToMetadataReference());

        bool IsRead = ProjectReader.TryRead(Compilation, TestOptions.CreateDefault(), out _);

        Assert.That(IsRead, Is.False);
    }

    [TestCase(null)]
    [TestCase("")]
    public void TestReferenceWithNoPath(string? path)
    {
        byte[] Image = File.ReadAllBytes(typeof(object).Assembly.Location);
        CSharpCompilation Compilation = CreateCompilation().AddReferences(MetadataReference.CreateFromImage(Image, filePath: path));

        bool IsRead = ProjectReader.TryRead(Compilation, TestOptions.CreateDefault(), out _);

        Assert.That(IsRead, Is.False);
    }

    private static CSharpCompilation CreateCompilation()
        => Sample.CreateCompilation(Sample.ParseTree(Sample.SourceText));
}
