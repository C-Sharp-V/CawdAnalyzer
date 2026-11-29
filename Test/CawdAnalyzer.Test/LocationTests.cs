namespace CSharpV.Cawd.Analyzer.Test;

using System;
using System.Collections.Immutable;
using System.Linq;
using CSharpV.Cawd.Interface;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;
using NUnit.Framework;

[TestFixture]
internal sealed class LocationTests
{
    private const string Word = "Second";

    [TestCase("public int First;", "public int First;\n    public int Inserted;")]
    [TestCase("    public int First;\n\n", "")]
    [TestCase("First", "Renamed")]
    [TestCase("public class", "// Comment.\npublic class")]
    [TestCase("}\n", "}\n\npublic class Added;\n")]
    public void TestTextNotChanged(string oldText, string newText)
    {
        bool IsMatched = TryMatch(Sample.SourceText.Replace(oldText, newText, StringComparison.Ordinal), out Location MatchedLocation);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(IsMatched, Is.True);
        Assert.That(Sample.GetText(MatchedLocation), Is.EqualTo(Word));
    }

    [TestCase(Word, "Renamed")]
    [TestCase(Word, "SecondRenamed")]
    [TestCase("public int Second;", "")]
    [TestCase(Sample.SourceText, "")]
    public void TestTextChanged(string oldText, string newText)
    {
        bool IsMatched = TryMatch(Sample.SourceText.Replace(oldText, newText, StringComparison.Ordinal), out Location MatchedLocation);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(IsMatched, Is.False);
        Assert.That(MatchedLocation, Is.EqualTo(Location.None));
    }

    // A change that touches the location, on either side, changes its text. The offsets are those of the change, from the start of the location.
    [TestCase(-2, 1, true)]
    [TestCase(-1, 1, false)]
    [TestCase(0, 0, false)]
    [TestCase(6, 0, false)]
    [TestCase(6, 1, false)]
    [TestCase(7, 1, true)]
    public void TestAdjacentChange(int offset, int length, bool expected)
    {
        SyntaxTree Tree = Sample.ParseTree(Sample.SourceText);
        StoredLocation Stored = CreateStored(Tree);
        TestSyntaxTree Current = new(Tree, new TextChange(new TextSpan(Stored.Span.Start + offset, length), new string('x', length)));

        bool IsMatched = LocationMatcher.TryMatch(Stored, Current, out Location MatchedLocation);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(IsMatched, Is.EqualTo(expected));
        Assert.That(MatchedLocation.SourceSpan, Is.EqualTo(expected ? Stored.Span : default));
    }

    [Test]
    public void TestMatchInCompilation()
    {
        SyntaxTree Tree = Sample.ParseTree(Sample.SourceText);
        StoredLocation Stored = CreateStored(Tree);

        bool IsMatched = LocationMatcher.TryMatch(Stored, Sample.CreateCompilation(Sample.ParseTree(Sample.OtherSourceText, Sample.OtherSourcePath), Tree), out Location MatchedLocation);
        bool IsMatchedIfRemoved = LocationMatcher.TryMatch(Stored, Sample.CreateCompilation(), out Location RemovedLocation);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(IsMatched, Is.True);
        Assert.That(Sample.GetText(MatchedLocation), Is.EqualTo(Word));
        Assert.That(IsMatchedIfRemoved, Is.False);
        Assert.That(RemovedLocation, Is.EqualTo(Location.None));
    }

    [Test]
    public void TestSpanOutOfText()
    {
        SyntaxTree Tree = Sample.ParseTree(Sample.SourceText);

        bool IsMatched = LocationMatcher.TryMatch(new StoredLocation(Tree, new TextSpan(Sample.SourceText.Length, 1)), Tree, out _);

        Assert.That(IsMatched, Is.False);
    }

    // The default value of a change has no text, and changes nothing.
    [Test]
    public void TestChangeWithNoText()
    {
        SyntaxTree Tree = Sample.ParseTree(Sample.SourceText);
        TestSyntaxTree Current = new(Tree, default(TextChange));

        bool IsMatched = LocationMatcher.TryMatch(CreateStored(Tree), Current, out Location MatchedLocation);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(IsMatched, Is.True);
        Assert.That(Sample.GetText(MatchedLocation), Is.EqualTo(Word));
    }

    // A location can end at the end of the text.
    [Test]
    public void TestLocationAtEndOfText()
    {
        SyntaxTree Tree = Sample.ParseTree(Sample.SourceText);
        TextSpan Span = new(Sample.SourceText.Length - 1, 1);
        VerificationDiagnostic Diagnostic = Sample.CreateDiagnostic(SourceSpan.Empty with { FilePath = Sample.SourcePath, Span = Span });

        ImmutableArray<StoredError> Errors = CreateErrors(Diagnostic);
        bool IsMatched = LocationMatcher.TryMatch(new StoredLocation(Tree, Span), Tree, out Location MatchedLocation);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Errors, Has.Length.EqualTo(1));
        Assert.That(IsMatched, Is.True);
        Assert.That(MatchedLocation.SourceSpan, Is.EqualTo(Span));
    }

    [Test]
    public void TestErrors()
    {
        const string RelatedMessage = "This is the postcondition.";
        const string UnlocatedMessage = "This is unknown.";

        SourceSpan Span = Sample.CreateSpan(Sample.SourceText, Word);
        SourceSpan RelatedSpan = Sample.CreateSpan(Sample.SourceText, "First");

        VerificationDiagnostic Diagnostic = Sample.CreateDiagnostic(Span) with
        {
            RelatedLocations =
            [
                new RelatedLocation { Message = RelatedMessage, Location = RelatedSpan },
                new RelatedLocation { Message = UnlocatedMessage },
            ],
        };

        StoredError Error = CreateErrors(Diagnostic).Single();

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Error.Id, Is.EqualTo(Sample.ErrorId));
        Assert.That(Error.Severity, Is.EqualTo(DiagnosticSeverity.Error));
        Assert.That(Error.Message, Is.EqualTo($"{Sample.ErrorMessage} Related: {RelatedMessage} Related: {UnlocatedMessage}"));
        Assert.That(Error.Location.Span, Is.EqualTo(Span.Span));
        Assert.That(Error.RelatedLocations.Select(p => p.Span), Is.EqualTo([RelatedSpan.Span]));
    }

    [TestCase(DiagnosticSeverity.Error, 1)]
    [TestCase(DiagnosticSeverity.Warning, 1)]
    [TestCase(DiagnosticSeverity.Info, 0)]
    [TestCase(DiagnosticSeverity.Hidden, 0)]
    public void TestSeverity(DiagnosticSeverity severity, int expectedCount)
    {
        VerificationDiagnostic Diagnostic = Sample.CreateDiagnostic(Sample.CreateSpan(Sample.SourceText, Word)) with { Severity = severity };

        Assert.That(CreateErrors(Diagnostic), Has.Length.EqualTo(expectedCount));
    }

    [TestCase("", 0)]
    [TestCase(@"C:\Unknown.cs", 0)]
    [TestCase(Sample.SourcePath, 1000)]
    public void TestIgnoredLocation(string path, int start)
    {
        VerificationDiagnostic Diagnostic = Sample.CreateDiagnostic(SourceSpan.Empty with { FilePath = path, Span = new TextSpan(start, 1) });

        Assert.That(CreateErrors(Diagnostic), Is.Empty);
    }

    private static ImmutableArray<StoredError> CreateErrors(VerificationDiagnostic diagnostic)
        => ErrorFactory.Create(Sample.CreateResult(diagnostic), [Sample.ParseTree(string.Empty, string.Empty), Sample.ParseTree(Sample.SourceText)]);

    private static StoredLocation CreateStored(SyntaxTree tree)
        => new(tree, Sample.CreateSpan(Sample.SourceText, Word).Span);

    private static bool TryMatch(string newText, out Location location)
        => LocationMatcher.TryMatch(CreateStored(Sample.ParseTree(Sample.SourceText)), Sample.ParseTree(newText), out location);
}
