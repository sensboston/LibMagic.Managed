using BenchmarkDotNet.Running;

var results = BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args).ToArray();
return results.Length > 0 && results.All(s => !s.HasCriticalValidationErrors && s.Reports.Length > 0 &&
    s.Reports.All(r => r.Success && r.ResultStatistics is not null)) ? 0 : 1;
