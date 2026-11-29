namespace CSharpV.Cawd.Analyzer.Test;

using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

internal sealed class TestConfigOptions(Dictionary<string, string> propertyTable) : AnalyzerConfigOptions
{
    public override bool TryGetValue(string key, [NotNullWhen(true)] out string? value)
        => propertyTable.TryGetValue(key, out value);
}
