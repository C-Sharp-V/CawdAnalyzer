namespace CSharpV.Cawd.Analyzer.Test;

using System;
using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

internal sealed class TestConfigOptionsProvider(Dictionary<string, string>? propertyTable) : AnalyzerConfigOptionsProvider
{
    #region Properties
    // The provider fails if it has no table.
    public override AnalyzerConfigOptions GlobalOptions => propertyTable is not null ? new TestConfigOptions(propertyTable) : throw new NotSupportedException();
    #endregion

    public override AnalyzerConfigOptions GetOptions(SyntaxTree tree)
        => GlobalOptions;

    public override AnalyzerConfigOptions GetOptions(AdditionalText textFile)
        => GlobalOptions;
}
