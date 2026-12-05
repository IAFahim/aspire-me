using BenchmarkDotNet.Running;

BenchmarkSwitcher.FromAssembly(typeof(Telesales.Bench.SumsBench).Assembly).Run(args);
