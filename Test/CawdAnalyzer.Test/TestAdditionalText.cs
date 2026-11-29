namespace CSharpV.Cawd.Analyzer.Test;

using System;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

// The analyzer must never read the content of the trigger file.
internal sealed class TestAdditionalText(string path) : AdditionalText
{
    #region Properties
    public override string Path => path;
    #endregion

    public override SourceText? GetText(CancellationToken cancellationToken = default)
        => throw new NotSupportedException();
}
