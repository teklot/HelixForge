using System;
using BenchmarkDotNet.Running;

namespace HelixForge.Benchmark;

class Program
{
    static int Main(string[] args)
    {
        if (args.Length == 1 && string.Equals(args[0], "--budget", StringComparison.OrdinalIgnoreCase))
            return BudgetCheck.Run();

        if (args.Length == 1 &&
            (string.Equals(args[0], "--help", StringComparison.OrdinalIgnoreCase) ||
             string.Equals(args[0], "-h", StringComparison.OrdinalIgnoreCase)))
        {
            Console.WriteLine("HelixForge.Benchmark");
            Console.WriteLine("  (no arguments)  Run BenchmarkDotNet suite");
            Console.WriteLine("  --budget        Assert allocation and time budgets (CI-friendly)");
            Console.WriteLine("  --help, -h      Show this help");
            return 0;
        }

        BenchmarkRunner.Run<SimulationEngineBenchmark>();
        return 0;
    }
}
