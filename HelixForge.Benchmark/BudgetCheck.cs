using System;
using System.Diagnostics;

namespace HelixForge.Benchmark;

/// <summary>
/// Fast, CI-friendly budget assertions for the performance contract.
/// Allocation budgets are exact; time ceilings are deliberately generous so CI
/// jitter does not cause spurious failures while gross regressions still fail.
/// </summary>
internal static class BudgetCheck
{
    private const int WarmupSteps = 200;
    private const int MeasuredSteps = 1000;
    private const long ZeroAllocationBudgetBytes = 0;
    private const double MaxMillisecondsPer1000Steps = 500.0;

    public static int Run()
    {
        var benchmark = new SimulationEngineBenchmark();
        benchmark.Setup();

        Console.WriteLine("HelixForge benchmark budget check");
        Console.WriteLine();

        bool passed = true;
        passed &= CheckAllocations("Step (no telemetry)", () => benchmark.Step(), ZeroAllocationBudgetBytes);
        passed &= CheckAllocations("StepMultiRate", () => benchmark.StepMultiRate(), ZeroAllocationBudgetBytes);
        passed &= CheckAllocations("StepWithTelemetry", () => benchmark.StepWithTelemetry(), ZeroAllocationBudgetBytes);
        passed &= CheckTime("Run1000Steps", () => benchmark.Run1000Steps());
        passed &= CheckTime("Run1000StepsMultiRate", () => benchmark.Run1000StepsMultiRate());

        Console.WriteLine();
        Console.WriteLine(passed ? "PASS: all benchmark budgets met." : "FAIL: one or more benchmark budgets exceeded.");
        return passed ? 0 : 1;
    }

    private static bool CheckAllocations(string name, Action action, long maxBytesPerStep)
    {
        for (int i = 0; i < WarmupSteps; i++)
            action();

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < MeasuredSteps; i++)
            action();
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        long perStep = allocated / MeasuredSteps;

        bool ok = perStep <= maxBytesPerStep;
        Console.WriteLine($"  {name,-24} {perStep,6} B/step  (budget <= {maxBytesPerStep} B/step)  {(ok ? "PASS" : "FAIL")}");
        return ok;
    }

    private static bool CheckTime(string name, Action action)
    {
        for (int i = 0; i < 5; i++)
            action();

        var stopwatch = Stopwatch.StartNew();
        action();
        stopwatch.Stop();
        double ms = stopwatch.Elapsed.TotalMilliseconds;

        bool ok = ms < MaxMillisecondsPer1000Steps;
        Console.WriteLine($"  {name,-24} {ms,8:F2} ms     (budget <  {MaxMillisecondsPer1000Steps:F0} ms)      {(ok ? "PASS" : "FAIL")}");
        return ok;
    }
}
