using System;
using System.Diagnostics;
using System.Globalization;

namespace RecordSift.Benchmarks
{
    internal static class Program
    {
        private static int Main(string[] args)
        {
            try
            {
                if (args.Length != 5)
                    throw new ArgumentException("Expected mode, format, records, invalid percent, iterations.");
                var mode = args[0];
                var format = args[1];
                var count = int.Parse(args[2], CultureInfo.InvariantCulture);
                var percent = int.Parse(args[3], CultureInfo.InvariantCulture);
                var iterations = int.Parse(args[4], CultureInfo.InvariantCulture);
                if (count < 1 || count > 99999 || percent < 0 || percent > 100 ||
                    iterations < 1 || iterations > 20)
                    throw new ArgumentOutOfRangeException(nameof(args));
                var full = mode == "import" || mode == "cancel-read" || mode == "cancel-record";
                var component = mode == "pipeline" || mode == "validate" || mode == "mapping" ||
                    mode == "rules" || mode == "duplicates" || mode == "diagnostics" ||
                    mode == "json" || mode == "csv-report";
                if ((!full && !component) || (full && format != "csv" && format != "xlsx") ||
                    (component && format != "none"))
                    throw new ArgumentException("Invalid benchmark mode or format.");

                var run = new BenchmarkRun(mode, format, new BenchmarkDataset(count, percent, mode, format));
                run.Verify(run.Execute());
                for (var i = 1; i <= iterations; i++)
                {
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                    GC.Collect();
                    var before = GC.GetAllocatedBytesForCurrentThread();
                    var start = Stopwatch.GetTimestamp();
                    var result = run.Execute();
                    var end = Stopwatch.GetTimestamp();
                    var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
                    var elapsed = (end - start) * 1000.0 / Stopwatch.Frequency;
                    var latency = run.CancellationTimestamp == 0 ? 0 :
                        (end - run.CancellationTimestamp) * 1000.0 / Stopwatch.Frequency;
                    long peak;
                    using (var process = Process.GetCurrentProcess())
                        peak = process.PeakWorkingSet64;
                    run.Verify(result);
                    GC.KeepAlive(result);
                    Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
                        "{0}\t{1:R}\t{2}\t{3}\t{4:R}\t{5}\t{6}", i, elapsed, allocated,
                        peak, latency, Environment.Is64BitProcess ? "x64" : "x86", Environment.Version));
                }
                return 0;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine(error);
                return 1;
            }
        }
    }
}
